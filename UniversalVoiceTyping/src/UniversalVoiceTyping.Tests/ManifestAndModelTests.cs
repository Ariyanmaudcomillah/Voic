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
        public void Manifest_ContainsBanglaOnly_AndValidBanglaModels()
        {
            var manager = new ModelManagerService(GetManifestPath());
            Assert.AreEqual(1, manager.SupportedLanguages.Count);
            CollectionAssert.AreEquivalent(
                new[] { "bn" },
                manager.SupportedLanguages.Select(l => l.Code).ToArray());

            Assert.AreEqual(4, manager.AvailableModels.Count);
            var recommended = manager.AvailableModels.FirstOrDefault(m => m.Id == "whisper-bengali-medium-q4");
            Assert.IsNotNull(recommended);
            Assert.IsTrue(recommended!.IsRecommended);
            Assert.IsFalse(manager.AvailableModels.Any(m => m.Id == "whisper-tiny" || m.Id == "whisper-base"));

            foreach (var model in manager.AvailableModels)
            {
                CollectionAssert.AreEquivalent(new[] { "bn" }, model.SupportedLanguageCodes.ToArray());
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
                    IsSharedMultilingual = false,
                    SupportedLanguageCodes = { "bn" }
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
                string filePath = Path.Combine(tempDir, "ggml-small.bin");
                File.WriteAllBytes(filePath, new byte[] { 1, 2, 3 });

                var entry = new ModelManifestEntry { Id = "whisper-small", FileName = "ggml-small.bin" };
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
