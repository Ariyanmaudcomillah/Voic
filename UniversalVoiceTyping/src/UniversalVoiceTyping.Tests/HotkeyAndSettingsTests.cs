using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UniversalVoiceTyping.App.Models;
using UniversalVoiceTyping.App.Services;
using UniversalVoiceTyping.App.Settings;

namespace UniversalVoiceTyping.Tests
{
    [TestClass]
    public class HotkeyAndSettingsTests
    {
        [TestMethod]
        public void HotkeyValidation_RejectsMissingModifiersAndSystemCombos()
        {
            var noMod = new HotkeyBinding { Control = false, Alt = false, Shift = false, VirtualKey = 0x56 };
            Assert.IsFalse(GlobalHotkeyService.ValidateBinding(noMod, out _));

            var ctrlAltDel = new HotkeyBinding { Control = true, Alt = true, Shift = false, VirtualKey = 0x2E };
            Assert.IsFalse(GlobalHotkeyService.ValidateBinding(ctrlAltDel, out _));

            var altF4 = new HotkeyBinding { Control = false, Alt = true, Shift = false, VirtualKey = 0x73 };
            Assert.IsFalse(GlobalHotkeyService.ValidateBinding(altF4, out _));

            var valid = new HotkeyBinding { Control = true, Shift = true, Alt = false, VirtualKey = 0x56, KeyDisplay = "V" };
            Assert.IsTrue(GlobalHotkeyService.ValidateBinding(valid, out _));
            Assert.AreEqual("Ctrl + Shift + V", valid.DisplayText);
        }

        [TestMethod]
        public void SettingsService_RoundtripsAndRecoversFromCorruption()
        {
            string tempFile = Path.Combine(Path.GetTempPath(), "uvt_cfg_" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                var svc = new SettingsService(tempFile);
                var freshDefaults = svc.Load();
                Assert.IsFalse(freshDefaults.MinimizeToTray);
                Assert.IsFalse(freshDefaults.HasCompletedFirstLaunch);
                Assert.IsTrue(freshDefaults.AutoLiveDictation);
                Assert.AreEqual(3, freshDefaults.SilenceTimeoutSeconds);
                Assert.AreEqual(2, freshDefaults.SettingsSchemaVersion);
                Assert.AreEqual(BengaliOutputMode.Unicode, freshDefaults.BengaliOutputMode);
                if (Environment.ProcessorCount > 1)
                {
                    Assert.IsTrue(freshDefaults.InferenceThreads < Environment.ProcessorCount);
                }

                var s = new AppSettings
                {
                    HasCompletedFirstLaunch = true,
                    SelectedLanguageCode = "ar",
                    SelectedModelId = "whisper-base",
                    ShowFloatingWidget = false,
                    FloatingWidgetLeft = 420,
                    FloatingWidgetTop = 180
                };
                svc.Save(s);

                var loaded = svc.Load();
                Assert.IsTrue(loaded.HasCompletedFirstLaunch);
                Assert.AreEqual("ar", loaded.SelectedLanguageCode);
                Assert.AreEqual("whisper-base", loaded.SelectedModelId);
                Assert.IsFalse(loaded.ShowFloatingWidget);
                Assert.AreEqual(420, loaded.FloatingWidgetLeft);

                // Legacy v1 settings JSON (no SettingsSchemaVersion) migrates 6s -> 3s and clamps high CPU threads
                File.WriteAllText(tempFile, "{\"SelectedLanguageCode\":\"bn\",\"SilenceTimeoutSeconds\":6,\"InferenceThreads\":16}");
                var migrated = svc.Load();
                Assert.AreEqual(3, migrated.SilenceTimeoutSeconds);
                Assert.AreEqual(2, migrated.SettingsSchemaVersion);
                Assert.IsTrue(migrated.InferenceThreads <= AppSettings.GetSafeDefaultThreads());

                // Corrupt JSON and confirm safe fallback
                File.WriteAllText(tempFile, "{ invalid json !!!");
                var recovered = svc.Load();
                Assert.AreEqual("bn", recovered.SelectedLanguageCode);
                Assert.AreEqual("whisper-small", recovered.SelectedModelId);
                Assert.AreEqual(3, recovered.SilenceTimeoutSeconds);
            }
            finally
            {
                if (File.Exists(tempFile)) File.Delete(tempFile);
            }
        }
    }
}
