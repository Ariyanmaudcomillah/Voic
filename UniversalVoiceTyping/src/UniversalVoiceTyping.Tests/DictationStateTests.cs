using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UniversalVoiceTyping.App.LanguageManager;
using UniversalVoiceTyping.App.Models;
using UniversalVoiceTyping.App.Services;
using UniversalVoiceTyping.App.Settings;

namespace UniversalVoiceTyping.Tests
{
    [TestClass]
    public class DictationStateTests
    {
        [TestMethod]
        public void Coordinator_StaysModelNotReady_WhenModelMissing()
        {
            string manifestPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "models", "model-manifest.json");
            string emptyModelDir = Path.Combine(Path.GetTempPath(), "uvt_empty_models_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(emptyModelDir);

            try
            {
                using var engine = new VoiceTypingEngineService();
                var audio = new AudioCaptureService(engine);
                var modelMgr = new ModelManagerService(manifestPath);
                var insertion = new TextInsertionService();
                var settingsSvc = new SettingsService(Path.Combine(emptyModelDir, "settings.json"));
                var coordinator = new DictationCoordinator(engine, audio, modelMgr, insertion, settingsSvc);

                var settings = new AppSettings
                {
                    SelectedLanguageCode = "bn",
                    SelectedModelId = "whisper-small",
                    ModelStorageDirectory = emptyModelDir
                };

                bool ready = coordinator.RefreshModelReadiness(settings);
                Assert.IsFalse(ready);
                Assert.AreEqual(DictationState.ModelNotReady, coordinator.CurrentState);
            }
            finally
            {
                if (Directory.Exists(emptyModelDir)) Directory.Delete(emptyModelDir, true);
            }
        }

        [TestMethod]
        public void Coordinator_ReturnsCorrectLanguageDisplayLabels()
        {
            Assert.AreEqual("Bangla (বাংলা)", DictationCoordinator.GetLanguageLabel("bn"));
            Assert.AreEqual("Arabic (العربية)", DictationCoordinator.GetLanguageLabel("ar"));
            Assert.AreEqual("English", DictationCoordinator.GetLanguageLabel("en"));
            Assert.AreEqual("Urdu (اردو)", DictationCoordinator.GetLanguageLabel("ur"));
        }
    }
}
