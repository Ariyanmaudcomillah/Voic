using System;
using System.Threading.Tasks;
using UniversalVoiceTyping.App.LanguageManager;
using UniversalVoiceTyping.App.Models;
using UniversalVoiceTyping.App.Settings;

namespace UniversalVoiceTyping.App.Services
{
    public sealed class DictationCoordinator
    {
        private readonly VoiceTypingEngineService _engine;
        private readonly AudioCaptureService _audio;
        private readonly ModelManagerService _modelManager;
        private readonly TextInsertionService _textInsertion;
        private readonly SettingsService _settingsService;

        private DictationState _state = DictationState.ModelNotReady;
        private string _statusMessage = "Checking speech model...";
        private string _lastRecognizedText = string.Empty;
        private bool _isBusy;

        public event Action<DictationState, string>? StateChanged;
        public event Action<string>? LastRecognizedTextChanged;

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

            _audio.CaptureErrorOccurred += OnCaptureErrorOccurred;
        }

        public bool RefreshModelReadiness(AppSettings settings)
        {
            if (_state == DictationState.Listening || _state == DictationState.Processing)
            {
                return _engine.IsModelLoaded;
            }

            var model = _modelManager.GetModelById(settings.SelectedModelId);
            if (model == null)
            {
                SetState(DictationState.ModelNotReady, "No model selected. Open Language Manager to download a speech model.");
                return false;
            }

            var verification = _modelManager.InspectInstalledModel(settings.ModelStorageDirectory, model);
            if (!verification.IsValid)
            {
                SetState(DictationState.ModelNotReady, verification.Message);
                return false;
            }

            string path = _modelManager.GetModelFilePath(settings.ModelStorageDirectory, model);
            if (!_engine.LoadModel(path, out string err))
            {
                SetState(DictationState.Error, err);
                return false;
            }

            SetState(DictationState.Idle, $"{GetLanguageLabel(settings.SelectedLanguageCode)} is ready to use (Offline)");
            return true;
        }

        public void ToggleDictation(AppSettings settings)
        {
            if (_isBusy) return;

            if (_state == DictationState.Listening)
            {
                _ = StopAndTranscribeAsync(settings);
            }
            else
            {
                StartListening(settings);
            }
        }

        public void StartListening(AppSettings settings)
        {
            if (_isBusy || _state == DictationState.Listening) return;

            if (!RefreshModelReadiness(settings))
            {
                return;
            }

            if (!_audio.StartDictationCapture(settings.SelectedMicrophoneId, out string err))
            {
                SetState(DictationState.Error, err);
                return;
            }

            SetState(DictationState.Listening, $"Listening in {GetLanguageLabel(settings.SelectedLanguageCode)}... Click or press {settings.ToHotkeyBinding().DisplayText} to stop.");
        }

        public async Task StopAndTranscribeAsync(AppSettings settings)
        {
            if (_isBusy || _state != DictationState.Listening) return;

            _isBusy = true;
            SetState(DictationState.Processing, $"Recognizing {GetLanguageLabel(settings.SelectedLanguageCode)} offline...");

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

                if (string.IsNullOrWhiteSpace(result.text))
                {
                    SetState(DictationState.Idle, "No speech detected. Ready (Offline).");
                    return;
                }

                string textToType = settings.AppendTrailingSpace ? result.text + " " : result.text;
                _lastRecognizedText = result.text;
                LastRecognizedTextChanged?.Invoke(_lastRecognizedText);

                var insertOutcome = _textInsertion.InsertText(textToType, settings.InsertionMethod, settings.UnicodeKeystrokeDelayMs);
                if (!insertOutcome.Success)
                {
                    SetState(DictationState.Error, insertOutcome.ErrorMessage);
                    return;
                }

                SetState(DictationState.Idle, $"Inserted via {insertOutcome.MethodUsed}. Ready (Offline).");
            }
            catch (Exception ex)
            {
                SetState(DictationState.Error, $"Voice typing error: {ex.Message}");
            }
            finally
            {
                _isBusy = false;
            }
        }

        public void StopIfActive(AppSettings settings)
        {
            if (_state == DictationState.Listening)
            {
                _ = StopAndTranscribeAsync(settings);
            }
        }

        private void OnCaptureErrorOccurred(int errorCode, string message)
        {
            string displayMsg = string.IsNullOrWhiteSpace(message)
                ? $"Microphone error (code {errorCode})."
                : message;

            var dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher != null && !dispatcher.HasShutdownStarted)
            {
                dispatcher.BeginInvoke(new Action(() =>
                {
                    _engine.CancelCapture();
                    SetState(DictationState.Error, displayMsg);
                }));
            }
            else
            {
                SetState(DictationState.Error, displayMsg);
            }
        }

        private void SetState(DictationState state, string message)
        {
            _state = state;
            _statusMessage = message;
            StateChanged?.Invoke(state, message);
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
