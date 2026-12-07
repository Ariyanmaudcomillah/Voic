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
                    SelectedModelId = "whisper-bengali-medium-q4",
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
        public void Coordinator_ReturnsBanglaDisplayLabel()
        {
            Assert.AreEqual("বাংলা (Bangla)", DictationCoordinator.GetLanguageLabel("bn"));
            Assert.AreEqual("বাংলা (Bangla)", DictationCoordinator.GetLanguageLabel("ar"));
        }

        [TestMethod]
        public void SpeechTracker_StopsIn3Seconds_OnSteadyAmbientNoise()
        {
            var tracker = new SpeechActivityTracker();
            long t0 = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).Ticks;
            tracker.Reset(t0);

            // Simulate continuous low-level fan noise (0.015f) for 3.05 seconds
            for (int ms = 100; ms <= 2900; ms += 60)
            {
                long t = t0 + TimeSpan.FromMilliseconds(ms).Ticks;
                bool isSpeech = tracker.ProcessLevelSample(0.015f, t);
                Assert.IsFalse(isSpeech);
                var decision = tracker.EvaluateTick(t, 3, false, 240, 380, 1500, allowChunkFlushing: false);
                Assert.IsFalse(decision.ShouldStopSilence);
            }

            long tStop = t0 + TimeSpan.FromMilliseconds(3050).Ticks;
            var stopDecision = tracker.EvaluateTick(tStop, 3, false, 240, 380, 1500, allowChunkFlushing: false);
            Assert.IsTrue(stopDecision.ShouldStopSilence);
            Assert.IsFalse(tracker.HasSpeechInSession);
        }

        [TestMethod]
        public void SpeechTracker_PostSpeechModeHoldsAudio_AndStops3SecondsAfterSpeechEnds()
        {
            var tracker = new SpeechActivityTracker();
            long t0 = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).Ticks;
            tracker.Reset(t0);

            // Real speech for 1600ms -> in post-speech mode (allowChunkFlushing: false), keeps full audio intact without chunking
            for (int ms = 100; ms <= 1650; ms += 50)
            {
                long t = t0 + TimeSpan.FromMilliseconds(ms).Ticks;
                tracker.ProcessLevelSample(0.28f, t);
            }

            long tMid = t0 + TimeSpan.FromMilliseconds(1660).Ticks;
            var midDecision = tracker.EvaluateTick(tMid, 3, isChunkInFlight: false, 240, 380, 1500, allowChunkFlushing: false);
            Assert.IsFalse(midDecision.ShouldFlushChunk);
            Assert.IsFalse(midDecision.ShouldStopSilence);
            Assert.IsTrue(tracker.HasSpeechInSession);
            Assert.IsTrue(tracker.PeakLevelInSession >= 0.25f);

            // 3 seconds of silence after speech stops session cleanly
            long tSilence = t0 + TimeSpan.FromMilliseconds(4700).Ticks;
            var stopDecision = tracker.EvaluateTick(tSilence, 3, isChunkInFlight: false, 240, 380, 1500, allowChunkFlushing: false);
            Assert.IsTrue(stopDecision.ShouldStopSilence);
        }

        [TestMethod]
        public void CleanRecognizedText_FiltersSymbolsAndHallucinations_PreservesRealBanglaText()
        {
            Assert.AreEqual(string.Empty, DictationCoordinator.CleanRecognizedText("াঁাঁাঁাঁাঁ"));
            Assert.AreEqual(string.Empty, DictationCoordinator.CleanRecognizedText("... --- !!!"));
            Assert.AreEqual(string.Empty, DictationCoordinator.CleanRecognizedText("[BLANK_AUDIO]"));
            Assert.AreEqual(string.Empty, DictationCoordinator.CleanRecognizedText("Thank you."));

            Assert.AreEqual("আমি বাংলায় লিখছি", DictationCoordinator.CleanRecognizedText(" আমি বাংলায় লিখছি "));
            Assert.AreEqual("বাংলা ভয়েস টাইপিং", DictationCoordinator.CleanRecognizedText("বাংলা ভয়েস টাইপিং"));
        }

        [TestMethod]
        public void SettingsService_MigratesLegacyJsonToBanglaPostSpeechDefaults()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "uvt_settings_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                string settingsPath = Path.Combine(tempDir, "settings.json");
                File.WriteAllText(settingsPath, "{\"SelectedLanguageCode\":\"en\",\"SelectedModelId\":\"whisper-tiny\",\"SettingsSchemaVersion\":1}");

                var svc = new SettingsService(settingsPath);
                var loaded = svc.Load();

                Assert.AreEqual("bn", loaded.SelectedLanguageCode);
                Assert.AreEqual("whisper-bengali-medium-q4", loaded.SelectedModelId);
                Assert.IsFalse(loaded.AutoLiveDictation);
                Assert.AreEqual(TextInsertionMethod.ClipboardPastePreserve, loaded.InsertionMethod);
                Assert.AreEqual(3, loaded.SilenceTimeoutSeconds);
                Assert.AreEqual(4, loaded.SettingsSchemaVersion);
                Assert.IsTrue(loaded.UnicodeKeystrokeDelayMs >= 1);
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        [TestMethod]
        public void ModelManager_ResolvesInstalledFallbackModel_WhenPreferredIsMissing()
        {
            string manifestPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "models", "model-manifest.json");
            string tempModelDir = Path.Combine(Path.GetTempPath(), "uvt_models_fallback_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempModelDir);

            try
            {
                var modelMgr = new ModelManagerService(manifestPath);
                var smallModel = modelMgr.GetModelById("whisper-small")!;
                string smallPath = modelMgr.GetModelFilePath(tempModelDir, smallModel);

                // Create a sparse file matching ggml magic + ExpectedSizeBytes so InspectInstalledModel validates it
                using (var fs = new FileStream(smallPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    fs.Write(new byte[] { 0x6c, 0x6d, 0x67, 0x67 }, 0, 4); // 'ggml' magic
                    fs.SetLength(smallModel.ExpectedSizeBytes);
                }

                // Preferred is whisper-bengali-medium-q4 (missing), should auto-resolve to installed whisper-small
                var resolved = modelMgr.ResolveBestInstalledModel("whisper-bengali-medium-q4", "bn", tempModelDir);
                Assert.IsNotNull(resolved);
                Assert.AreEqual("whisper-small", resolved!.Id);
            }
            finally
            {
                if (Directory.Exists(tempModelDir)) Directory.Delete(tempModelDir, true);
            }
        }

        [TestMethod]
        public void SpeechTracker_AdaptsToSteadyAmbientHum_AndDetectsSoftSpeech()
        {
            var tracker = new SpeechActivityTracker();
            long t0 = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).Ticks;
            tracker.Reset(t0);

            // Steady 0.016f ambient fan hum over 3.05s still stops in 3s
            for (int ms = 100; ms <= 2900; ms += 60)
            {
                long t = t0 + TimeSpan.FromMilliseconds(ms).Ticks;
                tracker.ProcessLevelSample(0.016f, t);
            }
            Assert.IsFalse(tracker.HasSpeechInSession);
            Assert.AreEqual(1, tracker.GetRemainingSilenceWholeSeconds(t0 + TimeSpan.FromMilliseconds(2200).Ticks, 3));
            Assert.IsTrue(tracker.EvaluateTick(t0 + TimeSpan.FromMilliseconds(3050).Ticks, 3, false, 240, 380, 1500, allowChunkFlushing: false).ShouldStopSilence);

            // On a quiet mic (~0.008f), soft speech (~0.032f) within 3s is detected and keeps mic green
            tracker.Reset(t0);
            for (int ms = 60; ms <= 480; ms += 60)
            {
                tracker.ProcessLevelSample(0.008f, t0 + TimeSpan.FromMilliseconds(ms).Ticks);
            }
            Assert.IsFalse(tracker.ProcessLevelSample(0.032f, t0 + TimeSpan.FromMilliseconds(600).Ticks)); // 1st frame hysteresis
            Assert.IsTrue(tracker.ProcessLevelSample(0.032f, t0 + TimeSpan.FromMilliseconds(660).Ticks));  // 2nd frame confirms speech
            Assert.IsTrue(tracker.HasSpeechInSession);
            Assert.AreEqual(3, tracker.GetRemainingSilenceWholeSeconds(t0 + TimeSpan.FromMilliseconds(700).Ticks, 3));
        }
    }
}
