using System;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using UniversalVoiceTyping.App.LanguageManager;
using UniversalVoiceTyping.App.Models;
using UniversalVoiceTyping.App.Settings;

namespace UniversalVoiceTyping.App.Services
{
    public sealed class DictationCoordinator
    {
        private const double PhrasePauseMs = 240.0;
        private const double MaxChunkDurationMs = 1500.0;
        private const double MinChunkDurationForPauseFlushMs = 380.0;

        private static readonly Regex WhisperArtifactRegex = new Regex(
            @"\[(?:BLANK_AUDIO|SILENCE|MUSIC|APPLAUSE|NOISE|INAUDIBLE|LAUGHTER)\]|\((?:blank audio|silence|music|applause|inaudible)\)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RepeatedCharRunRegex = new Regex(@"([^\d\s])\1{3,}", RegexOptions.Compiled);
        private static readonly Regex CombiningMarksOnlyRegex = new Regex(@"^[\u0981-\u0983\u09BC-\u09CD\u09D7\p{Mn}\p{Mc}\p{P}\s]+$", RegexOptions.Compiled);
        private static readonly Regex HasLetterOrDigitRegex = new Regex(@"[\p{L}\p{N}]", RegexOptions.Compiled);

        private readonly VoiceTypingEngineService _engine;
        private readonly AudioCaptureService _audio;
        private readonly ModelManagerService _modelManager;
        private readonly TextInsertionService _textInsertion;
        private readonly SettingsService _settingsService;
        private readonly SemaphoreSlim _transcribeGate = new SemaphoreSlim(1, 1);
        private readonly SpeechActivityTracker _speechTracker = new SpeechActivityTracker();

        private DictationState _state = DictationState.ModelNotReady;
        private string _statusMessage = "Checking speech model...";
        private string _lastRecognizedText = string.Empty;
        private volatile bool _isBusy;
        private volatile bool _isListeningActive;

        private CancellationTokenSource? _liveSessionCts;
        private Task? _inFlightChunkTask;

        public event Action<DictationState, string>? StateChanged;
        public event Action<string>? LastRecognizedTextChanged;
        public event Action<string>? InAppPadTextProduced;

        public DictationState CurrentState => _state;
        public string StatusMessage => _statusMessage;
        public string LastRecognizedText => _lastRecognizedText;

        public DictationCoordinator(
            VoiceTypingEngineService engine,
            AudioCaptureService audio,
            ModelManagerService modelManager,
            TextInsertionService textInsertion,
            SettingsService settingsService)
        {
            _engine = engine;
            _audio = audio;
            _modelManager = modelManager;
            _textInsertion = textInsertion;
            _settingsService = settingsService;

            _audio.InputLevelChanged += OnInputLevelChanged;
            _audio.CaptureErrorOccurred += OnCaptureErrorOccurred;
        }

        private void OnInputLevelChanged(float rms)
        {
            if (!_isListeningActive)
            {
                return;
            }

            _speechTracker.ProcessLevelSample(rms, DateTime.UtcNow.Ticks);
        }

        private static bool SupportsLanguage(ModelManifestEntry model, string languageCode)
        {
            return model.SupportedLanguageCodes.Exists(c =>
                string.Equals(c, languageCode, StringComparison.OrdinalIgnoreCase));
        }

        private ModelManifestEntry? ResolveModelForSettings(AppSettings settings)
        {
            settings.SelectedLanguageCode = "bn";
            var resolved = _modelManager.ResolveBestInstalledModel(
                settings.SelectedModelId,
                "bn",
                settings.ModelStorageDirectory,
                excludeWeakForBangla: false);

            if (resolved != null)
            {
                if (!string.Equals(settings.SelectedModelId, resolved.Id, StringComparison.OrdinalIgnoreCase))
                {
                    settings.SelectedModelId = resolved.Id;
                    try { _settingsService.Save(settings); } catch { }
                }
                return resolved;
            }

            return _modelManager.GetModelById(settings.SelectedModelId);
        }

        public bool RefreshModelReadiness(AppSettings settings)
        {
            if (_state == DictationState.Listening || _state == DictationState.Processing)
            {
                return _engine.IsModelLoaded;
            }

            settings.SelectedLanguageCode = "bn";
            var model = ResolveModelForSettings(settings);
            if (model == null)
            {
                SetState(DictationState.ModelNotReady, "কোনো বাংলা মডেল নেই। প্রথমে Bangla Models থেকে Bangla Pro Q4 ডাউনলোড করুন।");
                return false;
            }

            if (!SupportsLanguage(model, "bn"))
            {
                SetState(DictationState.ModelNotReady, $"{model.FileName} বাংলা সমর্থন করে না। Bangla Pro Q4 বা Medium Q5 ডাউনলোড করুন।");
                return false;
            }

            var verification = _modelManager.InspectInstalledModel(settings.ModelStorageDirectory, model, verifyFullChecksum: false);
            if (!verification.IsValid)
            {
                SetState(DictationState.ModelNotReady, verification.Message);
                return false;
            }

            string path = _modelManager.GetModelFilePath(settings.ModelStorageDirectory, model);
            if (!(_engine.IsModelPathInUse(path) && _engine.IsModelLoaded))
            {
                if (!_engine.LoadModel(path, out string err))
                {
                    SetState(DictationState.Error, err);
                    return false;
                }
            }

            string formatSuffix = GetFormatLabel(settings);
            SetState(DictationState.Idle, $"বাংলা{formatSuffix} প্রস্তুত ({model.FileName}) — কথা বলার পর লেখা উঠবে");
            return true;
        }

        public async Task<bool> RefreshModelReadinessAsync(AppSettings settings)
        {
            if (_state == DictationState.Listening || _state == DictationState.Processing)
            {
                return _engine.IsModelLoaded;
            }

            settings.SelectedLanguageCode = "bn";
            var resolvedInBg = await Task.Run(() =>
            {
                var model = ResolveModelForSettings(settings);
                if (model == null)
                {
                    return (model: (ModelManifestEntry?)null, ok: false, isError: false, message: "কোনো বাংলা মডেল নেই। প্রথমে Bangla Models থেকে Bangla Pro Q4 ডাউনলোড করুন।");
                }

                if (!SupportsLanguage(model, "bn"))
                {
                    return (model: model, ok: false, isError: false, message: $"{model.FileName} বাংলা সমর্থন করে না। Bangla Pro Q4 বা Medium Q5 ডাউনলোড করুন।");
                }

                var verification = _modelManager.InspectInstalledModel(settings.ModelStorageDirectory, model, verifyFullChecksum: false);
                if (!verification.IsValid)
                {
                    return (model: model, ok: false, isError: false, message: verification.Message);
                }

                string path = _modelManager.GetModelFilePath(settings.ModelStorageDirectory, model);
                if (!(_engine.IsModelPathInUse(path) && _engine.IsModelLoaded))
                {
                    if (!_engine.LoadModel(path, out string err))
                    {
                        return (model: model, ok: false, isError: true, message: err);
                    }
                }

                return (model: model, ok: true, isError: false, message: string.Empty);
            }).ConfigureAwait(false);

            DispatchUi(() =>
            {
                if (_state == DictationState.Listening)
                {
                    return;
                }
                if (!resolvedInBg.ok)
                {
                    SetState(resolvedInBg.isError ? DictationState.Error : DictationState.ModelNotReady, resolvedInBg.message);
                }
                else if (resolvedInBg.model != null)
                {
                    string formatSuffix = GetFormatLabel(settings);
                    SetState(DictationState.Idle, $"বাংলা{formatSuffix} প্রস্তুত ({resolvedInBg.model.FileName}) — কথা বলার পর লেখা উঠবে");
                }
            });

            return resolvedInBg.ok;
        }

        public void ToggleDictation(AppSettings settings)
        {
            if (_isBusy) return;

            if (_state == DictationState.Listening)
            {
                _ = StopAndTranscribeAsync(settings, autoStoppedSilence: false);
            }
            else
            {
                _ = StartListeningAsync(settings);
            }
        }

        public void StartListening(AppSettings settings)
        {
            _ = StartListeningAsync(settings);
        }

        public async Task StartListeningAsync(AppSettings settings)
        {
            if (_isBusy || _state == DictationState.Listening) return;

            settings.SelectedLanguageCode = "bn";
            var model = ResolveModelForSettings(settings);
            if (model == null)
            {
                SetState(DictationState.ModelNotReady, "কোনো বাংলা মডেল নেই। প্রথমে Bangla Models থেকে Bangla Pro Q4 ডাউনলোড করুন।");
                return;
            }

            if (!SupportsLanguage(model, "bn"))
            {
                SetState(
                    DictationState.ModelNotReady,
                    $"{model.FileName} বাংলা সমর্থন করে না। Bangla Pro Q4 বা Medium Q5 ডাউনলোড করুন।");
                return;
            }

            string path = _modelManager.GetModelFilePath(settings.ModelStorageDirectory, model);
            bool alreadyLoaded = _engine.IsModelPathInUse(path) && _engine.IsModelLoaded;
            if (!alreadyLoaded)
            {
                _isBusy = true;
                SetState(DictationState.Processing, "বাংলা অফলাইন মডেল লোড হচ্ছে...");
                bool loaded = await Task.Run(() =>
                {
                    var verification = _modelManager.InspectInstalledModel(settings.ModelStorageDirectory, model, verifyFullChecksum: false);
                    if (!verification.IsValid)
                    {
                        DispatchUi(() => SetState(DictationState.ModelNotReady, verification.Message));
                        return false;
                    }
                    if (!_engine.LoadModel(path, out string err))
                    {
                        DispatchUi(() => SetState(DictationState.Error, err));
                        return false;
                    }
                    return true;
                }).ConfigureAwait(true);
                _isBusy = false;
                if (!loaded)
                {
                    return;
                }
            }

            CancelLiveMonitor();
            _inFlightChunkTask = null;

            if (!_audio.StartDictationCapture(settings.SelectedMicrophoneId, out string err))
            {
                SetState(DictationState.Error, err);
                return;
            }

            long now = DateTime.UtcNow.Ticks;
            _speechTracker.Reset(now);
            _isListeningActive = true;

            string formatSuffix = GetFormatLabel(settings);
            int timeoutSec = Math.Max(2, Math.Min(10, settings.SilenceTimeoutSeconds));
            string listenHint = settings.AutoLiveDictation
                ? $"লাইভ শুনছি (বাংলা{formatSuffix}) • {timeoutSec}s চুপ থাকলে বন্ধ হবে"
                : $"বাংলায় বলুন{formatSuffix} • কথা শেষে চাপুন (বা {timeoutSec}s থামুন)";

            SetState(DictationState.Listening, listenHint);

            _liveSessionCts = new CancellationTokenSource();
            _ = RunSessionMonitorLoopAsync(settings, _liveSessionCts.Token);
        }

        private async Task RunSessionMonitorLoopAsync(AppSettings settings, CancellationToken ct)
        {
            int timeoutSec = Math.Max(2, Math.Min(10, settings.SilenceTimeoutSeconds));
            int lastShownSeconds = timeoutSec;
            bool lastHadSpeech = false;
            bool allowChunks = settings.AutoLiveDictation;

            try
            {
                while (!ct.IsCancellationRequested && _isListeningActive)
                {
                    await Task.Delay(60, ct).ConfigureAwait(false);
                    if (ct.IsCancellationRequested || !_isListeningActive)
                    {
                        break;
                    }

                    long now = DateTime.UtcNow.Ticks;
                    bool isChunkInFlight = _inFlightChunkTask != null && !_inFlightChunkTask.IsCompleted;

                    var decision = _speechTracker.EvaluateTick(
                        now,
                        timeoutSec,
                        isChunkInFlight,
                        PhrasePauseMs,
                        MinChunkDurationForPauseFlushMs,
                        MaxChunkDurationMs,
                        allowChunkFlushing: allowChunks);

                    if (decision.ShouldStopSilence)
                    {
                        var disp = Application.Current?.Dispatcher;
                        if (disp != null && !disp.HasShutdownStarted)
                        {
                            _ = disp.BeginInvoke(new Action(() =>
                            {
                                if (_state == DictationState.Listening && !_isBusy)
                                {
                                    _ = StopAndTranscribeAsync(settings, autoStoppedSilence: true);
                                }
                            }));
                        }
                        break;
                    }

                    if (allowChunks && decision.ShouldFlushChunk)
                    {
                        _speechTracker.MarkChunkDispatched(now);
                        _inFlightChunkTask = Task.Run(() => ProcessLiveChunkAsync(settings, ct), ct);
                    }

                    int remSec = _speechTracker.GetRemainingSilenceWholeSeconds(now, timeoutSec);
                    bool hasSpeech = _speechTracker.HasSpeechInSession;
                    if (remSec != lastShownSeconds || hasSpeech != lastHadSpeech)
                    {
                        lastShownSeconds = remSec;
                        lastHadSpeech = hasSpeech;
                        string countdownText = !hasSpeech
                            ? $"এখন বাংলায় বলুন • {remSec}s চুপ থাকলে বন্ধ"
                            : (remSec >= timeoutSec
                                ? $"শুনছি (বাংলা{GetFormatLabel(settings)}) • শেষ হলে মাইক চাপুন বা থামুন"
                                : $"থামছেন... {remSec}s পরে বাংলা লেখা উঠবে");

                        DispatchUi(() =>
                        {
                            if (_isListeningActive && _state == DictationState.Listening)
                            {
                                SetState(DictationState.Listening, countdownText);
                            }
                        });
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Expected when user stops manually or app closes
            }
            catch (Exception ex)
            {
                var disp = Application.Current?.Dispatcher;
                if (disp != null && !disp.HasShutdownStarted)
                {
                    _ = disp.BeginInvoke(new Action(() =>
                    {
                        _isListeningActive = false;
                        _engine.CancelCapture();
                        SetState(DictationState.Error, $"ভয়েস মনিটর ত্রুটি: {ex.Message}");
                    }));
                }
            }
        }

        private async Task ProcessLiveChunkAsync(AppSettings settings, CancellationToken ct)
        {
            try
            {
                await _transcribeGate.WaitAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            try
            {
                if (ct.IsCancellationRequested || !_isListeningActive)
                {
                    return;
                }

                int threads = settings.InferenceThreads;
                bool beam = settings.UseBeamSearch;

                bool ok = _engine.TakeChunkAndTranscribe("bn", threads, beam, out string text, out string err);
                if (!ok)
                {
                    DispatchUi(() =>
                    {
                        if (_isListeningActive)
                        {
                            SetState(DictationState.Listening, err);
                        }
                    });
                    return;
                }

                string cleaned = CleanRecognizedText(text);
                if (string.IsNullOrEmpty(cleaned))
                {
                    return;
                }

                InsertRecognizedPhrase(cleaned, settings, keepListeningState: true);
            }
            catch (OperationCanceledException)
            {
                // Expected on stop/cancel
            }
            finally
            {
                _transcribeGate.Release();
            }
        }

        public async Task StopAndTranscribeAsync(AppSettings settings, bool autoStoppedSilence = false)
        {
            if (_isBusy || _state != DictationState.Listening) return;

            bool hadSpeechBeforeStop = _speechTracker.HasSpeechInSession;
            float peakLevel = _speechTracker.PeakLevelInSession;
            _isBusy = true;
            _isListeningActive = false;
            CancelLiveMonitor();

            // On automatic silence stop with essentially dead air, skip Whisper cleanly.
            // On manual stop, ALWAYS transcribe whatever was recorded so quiet mics are never discarded.
            if (autoStoppedSilence && !hadSpeechBeforeStop && peakLevel < 0.015f)
            {
                SetState(DictationState.Processing, "কোনো শব্দ শোনা যায়নি, মাইক্রোফোন বন্ধ হচ্ছে...");
                await Task.Run(() => _engine.CancelCapture()).ConfigureAwait(true);
                _isBusy = false;
                SetState(
                    DictationState.Idle,
                    "মাইক্রোফোনে কোনো কথা শোনা যায়নি — আবার মাইকে চাপ দিয়ে কথা বলুন বা Settings-এ Mic পরীক্ষা করুন।");
                return;
            }

            SetState(DictationState.Processing, "কথা থেকে বাংলা লেখা তৈরি হচ্ছে...");

            await _transcribeGate.WaitAsync().ConfigureAwait(true);
            try
            {
                int threads = settings.InferenceThreads;
                bool beam = settings.UseBeamSearch;

                var result = await Task.Run(() =>
                {
                    bool ok = _engine.StopCaptureAndTranscribe("bn", threads, beam, out string text, out string err);
                    return (ok, text, err);
                }).ConfigureAwait(true);

                if (!result.ok)
                {
                    SetState(DictationState.Error, result.err);
                    return;
                }

                string cleaned = CleanRecognizedText(result.text);
                if (string.IsNullOrEmpty(cleaned))
                {
                    SetState(
                        DictationState.Idle,
                        "কথা স্পষ্ট বোঝা যায়নি — মাইক্রোফোনের কাছে পরিষ্কারভাবে বাংলায় বলুন।");
                    return;
                }

                InsertRecognizedPhrase(cleaned, settings, keepListeningState: false);
            }
            catch (Exception ex)
            {
                SetState(DictationState.Error, $"বাংলা ভয়েস টাইপিং ত্রুটি: {ex.Message}");
            }
            finally
            {
                _transcribeGate.Release();
                _isBusy = false;
            }
        }

        private void InsertRecognizedPhrase(string cleanedUnicodeText, AppSettings settings, bool keepListeningState)
        {
            bool useBijoy = settings.BengaliOutputMode == BengaliOutputMode.BijoyAnsi;

            string formatted = useBijoy
                ? BengaliUnicodeToBijoyConverter.Convert(cleanedUnicodeText)
                : cleanedUnicodeText;

            string textToType = settings.AppendTrailingSpace ? formatted + " " : formatted;

            TextInsertionOutcome outcome;
            if (TextInsertionService.IsOwnProcessForegroundWindow())
            {
                outcome = new TextInsertionOutcome
                {
                    Success = true,
                    MethodUsed = useBijoy ? "Quick Bangla Pad (Bijoy)" : "Quick Bangla Pad"
                };

                DispatchUi(() =>
                {
                    _lastRecognizedText = cleanedUnicodeText;
                    LastRecognizedTextChanged?.Invoke(_lastRecognizedText);
                    InAppPadTextProduced?.Invoke(textToType);
                });
            }
            else
            {
                outcome = _textInsertion.InsertText(textToType, settings.InsertionMethod, settings.UnicodeKeystrokeDelayMs);
                DispatchUi(() =>
                {
                    _lastRecognizedText = cleanedUnicodeText;
                    LastRecognizedTextChanged?.Invoke(_lastRecognizedText);
                    // Always also keep a copy inside Quick Bangla Pad so text is never lost even if external app ignores paste/SendInput
                    InAppPadTextProduced?.Invoke(textToType);
                });
            }

            DispatchUi(() =>
            {
                if (!outcome.Success)
                {
                    string fallbackHint = outcome.ErrorMessage + " (লেখাটি অ্যাপের Quick Bangla Pad-এ সেভ করা হয়েছে — Copy করে নিন)";
                    if (keepListeningState && _isListeningActive)
                    {
                        SetState(DictationState.Listening, fallbackHint);
                    }
                    else
                    {
                        SetState(DictationState.Idle, fallbackHint);
                    }
                    return;
                }

                string modeNote = useBijoy ? "Bijoy" : "Unicode";
                if (keepListeningState && _isListeningActive)
                {
                    SetState(DictationState.Listening, $"লিখা হয়েছে ({modeNote}): {cleanedUnicodeText}");
                }
                else if (keepListeningState)
                {
                    SetState(DictationState.Processing, $"লিখা হয়েছে ({modeNote}): {cleanedUnicodeText}");
                }
                else
                {
                    SetState(DictationState.Idle, $"বাংলা লেখা সম্পন্ন ({modeNote})। আবার বলতে মাইকে চাপুন।");
                }
            });
        }

        public void StopIfActive(AppSettings settings)
        {
            if (_state == DictationState.Listening)
            {
                _ = StopAndTranscribeAsync(settings, autoStoppedSilence: false);
            }
        }

        public void AbortImmediately()
        {
            _isListeningActive = false;
            _isBusy = false;
            CancelLiveMonitor();
            _engine.CancelCapture();
        }

        public static string CleanRecognizedText(string? rawText)
        {
            if (string.IsNullOrWhiteSpace(rawText))
            {
                return string.Empty;
            }

            string cleaned = WhisperArtifactRegex.Replace(rawText, " ");
            cleaned = cleaned.Replace("\uFFFD", string.Empty);
            cleaned = RepeatedCharRunRegex.Replace(cleaned, string.Empty);
            cleaned = Regex.Replace(cleaned, @"\s{2,}", " ").Trim();

            if (string.IsNullOrWhiteSpace(cleaned) ||
                cleaned == "." || cleaned == ".." || cleaned == "..." || cleaned == "।" ||
                CombiningMarksOnlyRegex.IsMatch(cleaned) ||
                !HasLetterOrDigitRegex.IsMatch(cleaned))
            {
                return string.Empty;
            }

            string normalizedForHallucination = cleaned.TrimEnd('.', '!', '?', ',', '।', ' ').ToLowerInvariant();
            if (normalizedForHallucination == "thank you" ||
                normalizedForHallucination == "thanks for watching" ||
                normalizedForHallucination == "thank you for watching" ||
                normalizedForHallucination == "thanks" ||
                normalizedForHallucination == "you" ||
                normalizedForHallucination == "bye" ||
                normalizedForHallucination == "goodbye" ||
                normalizedForHallucination == "mbc" ||
                normalizedForHallucination == "amara.org" ||
                normalizedForHallucination == "subtitles by")
            {
                return string.Empty;
            }

            // Reject low-entropy repetitive garbage (>= 6 non-space chars using <= 2 unique symbols)
            string compact = Regex.Replace(cleaned, @"\s+", string.Empty);
            if (compact.Length >= 6)
            {
                char first = compact[0];
                char? second = null;
                bool onlyTwoDistinct = true;
                bool allDigits = true;
                foreach (char c in compact)
                {
                    if (!char.IsDigit(c)) allDigits = false;
                    if (c == first) continue;
                    if (second == null)
                    {
                        second = c;
                    }
                    else if (c != second.Value)
                    {
                        onlyTwoDistinct = false;
                        break;
                    }
                }
                if (!allDigits && onlyTwoDistinct)
                {
                    return string.Empty;
                }
            }

            return cleaned;
        }

        private void CancelLiveMonitor()
        {
            try
            {
                _liveSessionCts?.Cancel();
                _liveSessionCts?.Dispose();
            }
            catch
            {
                // Ignore disposal races
            }
            finally
            {
                _liveSessionCts = null;
            }
        }

        private void OnCaptureErrorOccurred(int errorCode, string message)
        {
            _isListeningActive = false;
            CancelLiveMonitor();

            string displayMsg = string.IsNullOrWhiteSpace(message)
                ? $"মাইক্রোফোন ত্রুটি (code {errorCode})."
                : message;

            DispatchUi(() =>
            {
                _engine.CancelCapture();
                SetState(DictationState.Error, displayMsg);
            });
        }

        private static void DispatchUi(Action action)
        {
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher != null && !dispatcher.HasShutdownStarted)
            {
                if (dispatcher.CheckAccess())
                {
                    action();
                }
                else
                {
                    dispatcher.BeginInvoke(action);
                }
            }
            else
            {
                action();
            }
        }

        private void SetState(DictationState state, string message)
        {
            _state = state;
            _statusMessage = message;
            StateChanged?.Invoke(state, message);
        }

        private static string GetFormatLabel(AppSettings settings)
        {
            return settings.BengaliOutputMode == BengaliOutputMode.BijoyAnsi
                ? " • Bijoy"
                : " • Unicode";
        }

        public static string GetLanguageLabel(string code)
        {
            return "বাংলা (Bangla)";
        }
    }
}
