using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UniversalVoiceTyping.App.LanguageManager;

namespace UniversalVoiceTyping.Tests
{
    [TestClass]
    public class ManifestAndModelTests
    {
        private static string GetManifestPath()
        {
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "models", "model-manifest.json");
        }

        [TestMethod]
        public void Manifest_ContainsExactlyFourLanguages_AndValidModels()
        {
            var manager = new ModelManagerService(GetManifestPath());
            Assert.AreEqual(4, manager.SupportedLanguages.Count);
            CollectionAssert.AreEquivalent(
                new[] { "bn", "ar", "en", "ur" },
                manager.SupportedLanguages.Select(l => l.Code).ToArray());

            Assert.IsTrue(manager.AvailableModels.Count >= 4);
            Assert.IsTrue(manager.AvailableModels.Any(m => m.IsSharedMultilingual));
            Assert.IsTrue(manager.AvailableModels.Any(m => m.Id == "whisper-bengali-medium-q4"));

            var allCodes = new[] { "bn", "ar", "en", "ur" };
            foreach (var model in manager.AvailableModels)
            {
                Assert.IsTrue(model.SupportedLanguageCodes.Count >= 1);
                Assert.IsTrue(model.SupportedLanguageCodes.All(c => allCodes.Contains(c)));
                if (model.IsSharedMultilingual)
                {
                    CollectionAssert.AreEquivalent(allCodes, model.SupportedLanguageCodes.ToArray());
                }
                Assert.IsTrue(model.ExpectedSizeBytes > 0);
                Assert.IsFalse(string.IsNullOrWhiteSpace(model.Sha256) && string.IsNullOrWhiteSpace(model.Sha1));
            }
        }

        [TestMethod]
        public void VerifyChecksum_DetectsCorruptedModelAndValidModel()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "uvt_test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                string sampleFile = Path.Combine(tempDir, "ggml-sample.bin");
                byte[] payload = new byte[] { 0x6c, 0x6d, 0x67, 0x67, 1, 2, 3, 4, 5, 6 }; // 'ggml' magic + data
                File.WriteAllBytes(sampleFile, payload);

                string expectedSha256;
                using (var sha = SHA256.Create())
                {
                    expectedSha256 = BitConverter.ToString(sha.ComputeHash(payload)).Replace("-", "").ToLowerInvariant();
                }

                var entry = new ModelManifestEntry
                {
                    Id = "test-model",
                    FileName = "ggml-sample.bin",
                    ExpectedSizeBytes = payload.Length,
                    Sha256 = expectedSha256,
                    IsSharedMultilingual = true,
                    SupportedLanguageCodes = { "bn", "ar", "en", "ur" }
                };

                var manager = new ModelManagerService(GetManifestPath());
                var fastResult = manager.InspectInstalledModel(tempDir, entry, verifyFullChecksum: false);
                Assert.IsTrue(fastResult.IsValid);
                Assert.AreEqual(ModelInstallStatus.ReadyOffline, fastResult.Status);

                var validResult = manager.InspectInstalledModel(tempDir, entry);
                Assert.IsTrue(validResult.IsValid);
                Assert.AreEqual(ModelInstallStatus.ReadyOffline, validResult.Status);

                // Corrupt one byte without changing length
                payload[payload.Length - 1] ^= 0xFF;
                File.WriteAllBytes(sampleFile, payload);

                var corruptResult = manager.InspectInstalledModel(tempDir, entry);
                Assert.IsFalse(corruptResult.IsValid);
                Assert.AreEqual(ModelInstallStatus.CorruptedOrChecksumMismatch, corruptResult.Status);
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        [TestMethod]
        public void TryDeleteModel_RefusesWhenModelIsInUse()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "uvt_del_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                string filePath = Path.Combine(tempDir, "ggml-base.bin");
                File.WriteAllBytes(filePath, new byte[] { 1, 2, 3 });

                var entry = new ModelManifestEntry { Id = "whisper-base", FileName = "ggml-base.bin" };
                var manager = new ModelManagerService(GetManifestPath());

                bool deleted = manager.TryDeleteModel(tempDir, entry, _ => true, out string msg);
                Assert.IsFalse(deleted);
                Assert.IsTrue(File.Exists(filePath));
                Assert.IsTrue(msg.Contains("actively loaded"));
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }
    }
}
