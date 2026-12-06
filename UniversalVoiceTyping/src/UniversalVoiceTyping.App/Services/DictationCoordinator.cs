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
            var resolved = _modelManager.ResolveBestInstalledModel(
                settings.SelectedModelId,
                settings.SelectedLanguageCode,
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

            var model = ResolveModelForSettings(settings);
            if (model == null)
            {
                SetState(DictationState.ModelNotReady, "No model selected. Open Language Manager to download a speech model.");
                return false;
            }

            if (!SupportsLanguage(model, settings.SelectedLanguageCode))
            {
                SetState(DictationState.ModelNotReady, $"{model.FileName} does not support {GetLanguageLabel(settings.SelectedLanguageCode)}. Activate Medium Q5, Small, or Large v3 Turbo Q5 in Language Manager.");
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
            string qualityHint = (string.Equals(settings.SelectedLanguageCode, "bn", StringComparison.OrdinalIgnoreCase) &&
                                  (model.Id == "whisper-tiny" || model.Id == "whisper-base"))
                ? " (Warning: Tiny/Base gives poor Bangla letters — use Bangla Pro Q4 or Medium Q5)"
                : string.Empty;
            SetState(DictationState.Idle, $"{GetLanguageLabel(settings.SelectedLanguageCode)}{formatSuffix} is ready ({model.FileName}){qualityHint}");
            return true;
        }

        public async Task<bool> RefreshModelReadinessAsync(AppSettings settings)
        {
            if (_state == DictationState.Listening || _state == DictationState.Processing)
            {
                return _engine.IsModelLoaded;
            }

            var resolvedInBg = await Task.Run(() =>
            {
                var model = ResolveModelForSettings(settings);
                if (model == null)
                {
                    return (model: (ModelManifestEntry?)null, ok: false, isError: false, message: "No model selected. Open Language Manager to download a speech model.");
                }

                if (!SupportsLanguage(model, settings.SelectedLanguageCode))
                {
                    return (model: model, ok: false, isError: false, message: $"{model.FileName} does not support {GetLanguageLabel(settings.SelectedLanguageCode)}. Activate Medium Q5, Small, or Large v3 Turbo Q5 in Language Manager.");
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
                    string qualityHint = (string.Equals(settings.SelectedLanguageCode, "bn", StringComparison.OrdinalIgnoreCase) &&
                                          (resolvedInBg.model.Id == "whisper-tiny" || resolvedInBg.model.Id == "whisper-base"))
                        ? " (Warning: Tiny/Base gives poor Bangla letters — use Bangla Pro Q4 or Medium Q5)"
                        : string.Empty;
                    SetState(DictationState.Idle, $"{GetLanguageLabel(settings.SelectedLanguageCode)}{formatSuffix} is ready ({resolvedInBg.model.FileName}){qualityHint}");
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

            var model = ResolveModelForSettings(settings);
            if (model == null)
            {
                SetState(DictationState.ModelNotReady, "No model selected. Open Language Manager to download a speech model.");
                return;
            }

            if (!SupportsLanguage(model, settings.SelectedLanguageCode))
            {
                SetState(
                    DictationState.ModelNotReady,
                    $"{model.FileName} does not support {GetLanguageLabel(settings.SelectedLanguageCode)}. Activate Medium Q5, Small, or Large v3 Turbo Q5 in Language Manager.");
                return;
            }

            string path = _modelManager.GetModelFilePath(settings.ModelStorageDirectory, model);
            bool alreadyLoaded = _engine.IsModelPathInUse(path) && _engine.IsModelLoaded;
            if (!alreadyLoaded)
            {
                _isBusy = true;
                SetState(DictationState.Processing, $"Loading {GetLanguageLabel(settings.SelectedLanguageCode)} offline model...");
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
            string liveHint = settings.AutoLiveDictation
                ? $"Listening Live ({GetLanguageLabel(settings.SelectedLanguageCode)}{formatSuffix})... Speak now — stops automatically after {settings.SilenceTimeoutSeconds}s silence."
                : $"Listening in {GetLanguageLabel(settings.SelectedLanguageCode)}{formatSuffix}... Click or press {settings.ToHotkeyBinding().DisplayText} to stop.";

            SetState(DictationState.Listening, liveHint);

            if (settings.AutoLiveDictation)
            {
                _liveSessionCts = new CancellationTokenSource();
                _ = RunLiveMonitorLoopAsync(settings, _liveSessionCts.Token);
            }
        }

        private async Task RunLiveMonitorLoopAsync(AppSettings settings, CancellationToken ct)
        {
            int timeoutSec = Math.Max(2, Math.Min(10, settings.SilenceTimeoutSeconds));
            int lastShownSeconds = timeoutSec;
            bool lastHadSpeech = false;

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
                        MaxChunkDurationMs);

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

                    if (decision.ShouldFlushChunk)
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
                            ? $"Speak now • Auto-stops in {remSec}s"
                            : (remSec >= timeoutSec
                                ? $"Listening Live ({GetLanguageLabel(settings.SelectedLanguageCode)}{GetFormatLabel(settings)})..."
                                : $"Paused • Auto-stops in {remSec}s");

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
                        SetState(DictationState.Error, $"Live voice loop error: {ex.Message}");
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

                string langCode = string.IsNullOrWhiteSpace(settings.SelectedLanguageCode) ? "en" : settings.SelectedLanguageCode;
                int threads = settings.InferenceThreads;
                bool beam = settings.UseBeamSearch;

                bool ok = _engine.TakeChunkAndTranscribe(langCode, threads, beam, out string text, out string err);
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
            _isBusy = true;
            _isListeningActive = false;
            CancelLiveMonitor();

            if (!hadSpeechBeforeStop)
            {
                SetState(DictationState.Processing, "Stopping microphone (no speech detected)...");
                await Task.Run(() => _engine.CancelCapture()).ConfigureAwait(true);
                _isBusy = false;
                SetState(
                    DictationState.Idle,
                    autoStoppedSilence
                        ? "No speech heard for 3 seconds — stopped automatically. Tap mic to speak."
                        : "No speech detected. Speak clearly and try again.");
                return;
            }

            SetState(DictationState.Processing, $"Finishing {GetLanguageLabel(settings.SelectedLanguageCode)} recognition...");

            await _transcribeGate.WaitAsync().ConfigureAwait(true);
            try
            {
                string langCode = string.IsNullOrWhiteSpace(settings.SelectedLanguageCode) ? "en" : settings.SelectedLanguageCode;
                int threads = settings.InferenceThreads;
                bool beam = settings.UseBeamSearch;

                var result = await Task.Run(() =>
                {
                    bool ok = _engine.StopCaptureAndTranscribe(langCode, threads, beam, out string text, out string err);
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
                    string idleMsg = autoStoppedSilence
                        ? "Stopped automatically after silence. Tap mic to speak again."
                        : "Finished speaking. Ready (Offline).";
                    SetState(DictationState.Idle, idleMsg);
                    return;
                }

                InsertRecognizedPhrase(cleaned, settings, keepListeningState: false);
            }
            catch (Exception ex)
            {
                SetState(DictationState.Error, $"Voice typing error: {ex.Message}");
            }
            finally
            {
                _transcribeGate.Release();
                _isBusy = false;
            }
        }

        private void InsertRecognizedPhrase(string cleanedUnicodeText, AppSettings settings, bool keepListeningState)
        {
            bool useBijoy = string.Equals(settings.SelectedLanguageCode, "bn", StringComparison.OrdinalIgnoreCase) &&
                            settings.BengaliOutputMode == BengaliOutputMode.BijoyAnsi;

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
                    MethodUsed = useBijoy ? "Quick Live Pad (Bijoy)" : "Quick Live Pad"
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
                });
            }

            DispatchUi(() =>
            {
                if (!outcome.Success)
                {
                    if (keepListeningState && _isListeningActive)
                    {
                        SetState(DictationState.Listening, outcome.ErrorMessage);
                    }
                    else
                    {
                        SetState(DictationState.Error, outcome.ErrorMessage);
                    }
                    return;
                }

                string modeNote = useBijoy ? "Bijoy" : outcome.MethodUsed;
                if (keepListeningState && _isListeningActive)
                {
                    SetState(DictationState.Listening, $"Typed ({modeNote}): {cleanedUnicodeText}");
                }
                else if (keepListeningState)
                {
                    SetState(DictationState.Processing, $"Typed ({modeNote}): {cleanedUnicodeText}");
                }
                else
                {
                    SetState(DictationState.Idle, $"Inserted via {modeNote}. Ready (Offline).");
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
                ? $"Microphone error (code {errorCode})."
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
            if (string.Equals(settings.SelectedLanguageCode, "bn", StringComparison.OrdinalIgnoreCase) &&
                settings.BengaliOutputMode == BengaliOutputMode.BijoyAnsi)
            {
                return " • Bijoy";
            }
            return string.Empty;
        }

        public static string GetLanguageLabel(string code)
        {
            switch (code)
            {
                case "bn": return "Bangla (বাংলা)";
                case "ar": return "Arabic (العربية)";
                case "ur": return "Urdu (اردو)";
                default: return "English";
            }
        }
    }
}
