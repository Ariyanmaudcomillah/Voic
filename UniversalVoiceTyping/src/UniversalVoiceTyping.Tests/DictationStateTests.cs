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

        [TestMethod]
        public void SpeechTracker_StopsIn3Seconds_OnSteadyAmbientNoise()
        {
            var tracker = new SpeechActivityTracker();
            long t0 = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).Ticks;
            tracker.Reset(t0);

            // Simulate continuous low-level fan noise (0.04f) for 3.05 seconds
            for (int ms = 100; ms <= 2900; ms += 60)
            {
                long t = t0 + TimeSpan.FromMilliseconds(ms).Ticks;
                bool isSpeech = tracker.ProcessLevelSample(0.04f, t);
                Assert.IsFalse(isSpeech);
                var decision = tracker.EvaluateTick(t, 3, false, 240, 380, 1500);
                Assert.IsFalse(decision.ShouldStopSilence);
            }

            long tStop = t0 + TimeSpan.FromMilliseconds(3050).Ticks;
            var stopDecision = tracker.EvaluateTick(tStop, 3, false, 240, 380, 1500);
            Assert.IsTrue(stopDecision.ShouldStopSilence);
            Assert.IsFalse(tracker.HasSpeechInSession);
        }

        [TestMethod]
        public void SpeechTracker_FlushesLiveChunk_AndStops3SecondsAfterSpeechEnds()
        {
            var tracker = new SpeechActivityTracker();
            long t0 = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).Ticks;
            tracker.Reset(t0);

            // Real speech for 1600ms -> should trigger live chunk flush without stopping
            for (int ms = 100; ms <= 1650; ms += 50)
            {
                long t = t0 + TimeSpan.FromMilliseconds(ms).Ticks;
                tracker.ProcessLevelSample(0.28f, t);
            }

            long tFlush = t0 + TimeSpan.FromMilliseconds(1660).Ticks;
            var flushDecision = tracker.EvaluateTick(tFlush, 3, isChunkInFlight: false, 240, 380, 1500);
            Assert.IsTrue(flushDecision.ShouldFlushChunk);
            Assert.IsFalse(flushDecision.ShouldStopSilence);
            Assert.IsTrue(tracker.HasSpeechInSession);
            tracker.MarkChunkDispatched(tFlush);

            // Even while background transcription is still running (isChunkInFlight=true),
            // 3 seconds of silence must trigger auto-stop promptly.
            long tSilence = t0 + TimeSpan.FromMilliseconds(4700).Ticks;
            var stopDecision = tracker.EvaluateTick(tSilence, 3, isChunkInFlight: true, 240, 380, 1500);
            Assert.IsTrue(stopDecision.ShouldStopSilence);
        }

        [TestMethod]
        public void CleanRecognizedText_FiltersSymbolsAndHallucinations_PreservesRealMultilingualText()
        {
            Assert.AreEqual(string.Empty, DictationCoordinator.CleanRecognizedText("াঁাঁাঁাঁাঁ"));
            Assert.AreEqual(string.Empty, DictationCoordinator.CleanRecognizedText("... --- !!!"));
            Assert.AreEqual(string.Empty, DictationCoordinator.CleanRecognizedText("[BLANK_AUDIO]"));
            Assert.AreEqual(string.Empty, DictationCoordinator.CleanRecognizedText("Thank you."));

            Assert.AreEqual("আমি বাংলায় লিখছি", DictationCoordinator.CleanRecognizedText(" আমি বাংলায় লিখছি "));
            Assert.AreEqual("مرحبا بكم", DictationCoordinator.CleanRecognizedText("مرحبا بكم"));
            Assert.AreEqual("Hello world 123", DictationCoordinator.CleanRecognizedText("Hello world 123"));
        }

        [TestMethod]
        public void SettingsService_MigratesLegacyJsonToLiveAutoDictationDefaults()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "uvt_settings_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                string settingsPath = Path.Combine(tempDir, "settings.json");
                File.WriteAllText(settingsPath, "{\"SelectedLanguageCode\":\"bn\",\"SettingsSchemaVersion\":1}");

                var svc = new SettingsService(settingsPath);
                var loaded = svc.Load();

                Assert.IsTrue(loaded.AutoLiveDictation);
                Assert.AreEqual(3, loaded.SilenceTimeoutSeconds);
                Assert.AreEqual(3, loaded.SettingsSchemaVersion);
                Assert.IsTrue(loaded.UnicodeKeystrokeDelayMs >= 1);
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }
    }
}
