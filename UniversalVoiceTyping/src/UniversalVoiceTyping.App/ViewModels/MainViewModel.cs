using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using UniversalVoiceTyping.App.LanguageManager;
using UniversalVoiceTyping.App.Models;
using UniversalVoiceTyping.App.Resources;
using UniversalVoiceTyping.App.Services;
using UniversalVoiceTyping.App.Settings;

namespace UniversalVoiceTyping.App.ViewModels
{
    public sealed class KeyChoiceItem
    {
        public int VirtualKey { get; set; }
        public string Label { get; set; } = string.Empty;
        public override string ToString() => Label;
    }

    public sealed class ModelTierViewModel : ObservableObject
    {
        private bool _isInstalled;
        private bool _isActive;
        private bool _isDownloading;
        private double _downloadProgress;
        private string _statusText = "Not installed";
        private string _progressStage = string.Empty;

        public ModelManifestEntry ManifestEntry { get; }

        public ModelTierViewModel(ModelManifestEntry entry)
        {
            ManifestEntry = entry;
        }

        public string Id => ManifestEntry.Id;
        public string Tier => ManifestEntry.Tier;
        public string FileName => ManifestEntry.FileName;
        public string License => ManifestEntry.License;
        public string SourceName => ManifestEntry.SourceName;
        public string SizeText => ModelManagerService.FormatBytes(ManifestEntry.ExpectedSizeBytes);
        public string MinimumRamText => $"{ManifestEntry.MinimumRamMb} MB+ RAM";
        public bool IsRecommended => ManifestEntry.IsRecommended;
        public string ScopeBadge => ManifestEntry.IsSharedMultilingual
            ? "4 Languages (bn, ar, en, ur)"
            : "Bangla Only (bn)";
        public string ChecksumShort => !string.IsNullOrWhiteSpace(ManifestEntry.Sha256)
            ? $"SHA-256: {ManifestEntry.Sha256.Substring(0, 12)}..."
            : $"SHA-1: {ManifestEntry.Sha1.Substring(0, 12)}...";

        public bool IsInstalled { get => _isInstalled; set => SetProperty(ref _isInstalled, value); }
        public bool IsActive { get => _isActive; set => SetProperty(ref _isActive, value); }
        public bool IsDownloading { get => _isDownloading; set => SetProperty(ref _isDownloading, value); }
        public double DownloadProgress { get => _downloadProgress; set => SetProperty(ref _downloadProgress, value); }
        public string StatusText { get => _statusText; set => SetProperty(ref _statusText, value); }
        public string ProgressStage { get => _progressStage; set => SetProperty(ref _progressStage, value); }
    }

    public sealed class LanguageItemViewModel : ObservableObject
    {
        private bool _isSelected;
        private bool _isOfflineReady;
        private string _statusSummary = string.Empty;
        private string _qualityNote = string.Empty;

        public string Code { get; set; } = string.Empty;
        public string NativeName { get; set; } = string.Empty;
        public string EnglishName { get; set; } = string.Empty;
        public string ScriptBadge { get; set; } = string.Empty;
        public bool IsRightToLeft { get; set; }
        public string SamplePhrase { get; set; } = string.Empty;
        public string StorageNote => "Shared Multilingual Model (1 download powers all 4 languages)";

        public bool IsSelected { get => _isSelected; set => SetProperty(ref _isSelected, value); }
        public bool IsOfflineReady { get => _isOfflineReady; set => SetProperty(ref _isOfflineReady, value); }
        public string StatusSummary { get => _statusSummary; set => SetProperty(ref _statusSummary, value); }
        public string QualityNote { get => _qualityNote; set => SetProperty(ref _qualityNote, value); }
    }

    public sealed class MainViewModel : ObservableObject
    {
        private readonly SettingsService _settingsService;
        private readonly ModelManagerService _modelManager;
        private readonly VoiceTypingEngineService _engine;
        private readonly AudioCaptureService _audio;
        private readonly DictationCoordinator _coordinator;
        private readonly GlobalHotkeyService _hotkeyService;
        private readonly StartupService _startupService;

        private AppSettings _settings;
        private string _activePage = "Home";
        private DictationState _dictationState = DictationState.ModelNotReady;
        private string _statusMessage = "Checking speech model...";
        private string _lastRecognizedText = string.Empty;
        private float _inputLevel;
        private bool _isMicTesting;
        private string _micStatusMessage = string.Empty;
        private string _hotkeyStatusMessage = string.Empty;
        private bool _hasHotkeyError;
        private string _languageManagerMessage = string.Empty;
        private string _practicePadText = string.Empty;
        private int _lastLevelTick;
        private float _lastEmittedLevel;
        private float _smoothedVisualLevel;
        private double _wavePhase;
        private readonly DispatcherTimer? _wavePulseTimer;
        private CancellationTokenSource? _downloadCts;

        public event Action? ReplayWelcomeRequested;
        public event Action<bool>? FloatingWidgetVisibilityChanged;
        public event Action<bool>? FloatingWidgetTopmostChanged;
        public event Action? TrayStateRefreshRequested;
        public event Action<float>? LiveAudioLevelForwarded;

        public ObservableCollection<LanguageItemViewModel> Languages { get; } = new ObservableCollection<LanguageItemViewModel>();
        public ObservableCollection<ModelTierViewModel> Models { get; } = new ObservableCollection<ModelTierViewModel>();
        public ObservableCollection<AudioInputDevice> Microphones { get; } = new ObservableCollection<AudioInputDevice>();
        public ObservableCollection<KeyChoiceItem> AvailableTriggerKeys { get; } = new ObservableCollection<KeyChoiceItem>();

        public RelayCommand NavigateCommand { get; }
        public RelayCommand ToggleDictationCommand { get; }
        public RelayCommand SelectLanguageCommand { get; }
        public RelayCommand ToggleBijoyModeCommand { get; }
        public RelayCommand SetBanglaUnicodeCommand { get; }
        public RelayCommand SetBanglaBijoyCommand { get; }
        public RelayCommand CopyPracticePadCommand { get; }
        public RelayCommand ClearPracticePadCommand { get; }
        public RelayCommand DownloadOrRetryModelCommand { get; }
        public RelayCommand CancelDownloadCommand { get; }
        public RelayCommand ActivateModelCommand { get; }
        public RelayCommand RemoveModelCommand { get; }
        public RelayCommand RefreshMicrophonesCommand { get; }
        public RelayCommand ToggleMicTestCommand { get; }
        public RelayCommand ApplyHotkeyCommand { get; }
        public RelayCommand ResetDefaultHotkeyCommand { get; }
        public RelayCommand BrowseModelFolderCommand { get; }
        public RelayCommand ReplayWelcomeCommand { get; }

        public MainViewModel(
            SettingsService settingsService,
            ModelManagerService modelManager,
            VoiceTypingEngineService engine,
            AudioCaptureService audio,
            DictationCoordinator coordinator,
            GlobalHotkeyService hotkeyService,
            StartupService startupService,
            AppSettings initialSettings)
        {
            _settingsService = settingsService;
            _modelManager = modelManager;
            _engine = engine;
            _audio = audio;
            _coordinator = coordinator;
            _hotkeyService = hotkeyService;
            _startupService = startupService;
            _settings = initialSettings;

            NavigateCommand = new RelayCommand(p => { if (p is string page) ActivePage = page; });
            ToggleDictationCommand = new RelayCommand(() => _coordinator.ToggleDictation(_settings));
            SelectLanguageCommand = new RelayCommand(p => { if (p is string code) SelectLanguage(code); });
            ToggleBijoyModeCommand = new RelayCommand(ToggleBijoyOutputMode);
            SetBanglaUnicodeCommand = new RelayCommand(() => IsBijoyMode = false);
            SetBanglaBijoyCommand = new RelayCommand(() => IsBijoyMode = true);
            CopyPracticePadCommand = new RelayCommand(CopyPracticePad);
            ClearPracticePadCommand = new RelayCommand(() => PracticePadText = string.Empty);
            DownloadOrRetryModelCommand = new RelayCommand(p => { if (p is ModelTierViewModel m) _ = DownloadModelAsync(m); });
            CancelDownloadCommand = new RelayCommand(() => _downloadCts?.Cancel());
            ActivateModelCommand = new RelayCommand(p => { if (p is ModelTierViewModel m) ActivateModel(m); });
            RemoveModelCommand = new RelayCommand(p => { if (p is ModelTierViewModel m) RemoveModel(m); });
            RefreshMicrophonesCommand = new RelayCommand(RefreshMicrophones);
            ToggleMicTestCommand = new RelayCommand(ToggleMicTest);
            ApplyHotkeyCommand = new RelayCommand(ApplyHotkey);
            ResetDefaultHotkeyCommand = new RelayCommand(ResetDefaultHotkey);
            BrowseModelFolderCommand = new RelayCommand(BrowseModelFolder);
            ReplayWelcomeCommand = new RelayCommand(() => ReplayWelcomeRequested?.Invoke());

            PopulateStaticData();

            if (Application.Current?.Dispatcher != null)
            {
                _wavePulseTimer = new DispatcherTimer(DispatcherPriority.Render, Application.Current.Dispatcher)
                {
                    Interval = TimeSpan.FromMilliseconds(55)
                };
                _wavePulseTimer.Tick += (_, _) => OnWavePulseTick();
            }

            _coordinator.StateChanged += (state, msg) =>
            {
                var disp = Application.Current?.Dispatcher;
                if (disp != null && !disp.HasShutdownStarted)
                {
                    disp.BeginInvoke(new Action(() =>
                    {
                        DictationState = state;
                        StatusMessage = msg;
                        if (state != DictationState.Listening)
                        {
                            _smoothedVisualLevel = 0f;
                            InputLevel = 0f;
                        }
                        UpdateWaveTimerState();
                        TrayStateRefreshRequested?.Invoke();
                    }));
                }
            };

            _coordinator.LastRecognizedTextChanged += text =>
            {
                var disp = Application.Current?.Dispatcher;
                if (disp != null && !disp.HasShutdownStarted)
                {
                    disp.BeginInvoke(new Action(() => LastRecognizedText = text));
                }
            };

            _coordinator.InAppPadTextProduced += text =>
            {
                var disp = Application.Current?.Dispatcher;
                if (disp != null && !disp.HasShutdownStarted)
                {
                    disp.BeginInvoke(new Action(() =>
                    {
                        if (!string.IsNullOrEmpty(text))
                        {
                            PracticePadText = (PracticePadText ?? string.Empty) + text;
                        }
                    }));
                }
            };

            _audio.InputLevelChanged += lvl =>
            {
                int tick = Environment.TickCount;
                bool isResetZero = lvl <= 0.001f && _lastEmittedLevel > 0.001f;
                if (!isResetZero && unchecked(tick - _lastLevelTick) < 45)
                {
                    return;
                }
                _lastLevelTick = tick;
                _lastEmittedLevel = lvl;

                float visualLevel = BoostVisualLevel(lvl);

                var disp = Application.Current?.Dispatcher;
                if (disp != null && !disp.HasShutdownStarted)
                {
                    disp.BeginInvoke(DispatcherPriority.Background, new Action(() =>
                    {
                        _smoothedVisualLevel = (visualLevel > _smoothedVisualLevel)
                            ? visualLevel
                            : (_smoothedVisualLevel * 0.65f + visualLevel * 0.35f);
                        InputLevel = _smoothedVisualLevel;
                        LiveAudioLevelForwarded?.Invoke(_smoothedVisualLevel);
                    }));
                }
            };

            _audio.MicTestStoppedAutomatically += () =>
            {
                var disp = Application.Current?.Dispatcher;
                if (disp != null && !disp.HasShutdownStarted)
                {
                    disp.BeginInvoke(new Action(() =>
                    {
                        IsMicTesting = false;
                        InputLevel = 0f;
                        MicStatusMessage = "Microphone test paused for voice typing.";
                    }));
                }
            };

            _audio.CaptureErrorOccurred += (_, msg) =>
            {
                var disp = Application.Current?.Dispatcher;
                if (disp != null && !disp.HasShutdownStarted)
                {
                    disp.BeginInvoke(new Action(() =>
                    {
                        if (IsMicTesting)
                        {
                            IsMicTesting = false;
                            InputLevel = 0f;
                        }
                        if (!string.IsNullOrWhiteSpace(msg))
                        {
                            MicStatusMessage = msg;
                        }
                    }));
                }
            };

            Microphones.Add(new AudioInputDevice { Id = string.Empty, Name = "System Default Microphone", IsDefault = true });
            RefreshModelListFast();
            _ = InitializeStartupAsync();
        }

        private async Task InitializeStartupAsync()
        {
            await RefreshMicrophonesAsync().ConfigureAwait(false);
            await _coordinator.RefreshModelReadinessAsync(_settings).ConfigureAwait(false);
            var disp = Application.Current?.Dispatcher;
            if (disp != null && !disp.HasShutdownStarted)
            {
                _ = disp.BeginInvoke(new Action(() =>
                {
                    OnPropertyChanged(nameof(OsEnvironmentSummary));
                    TrayStateRefreshRequested?.Invoke();
                }));
            }
        }

        private void PopulateStaticData()
        {
            foreach (var lang in _modelManager.SupportedLanguages)
            {
                Languages.Add(new LanguageItemViewModel
                {
                    Code = lang.Code,
                    NativeName = lang.NativeName,
                    EnglishName = lang.Code == "bn" ? "Bangla" : lang.EnglishName,
                    ScriptBadge = lang.Code.ToUpperInvariant(),
                    IsRightToLeft = string.Equals(lang.ScriptDirection, "rtl", StringComparison.OrdinalIgnoreCase),
                    SamplePhrase = lang.SamplePhrase
                });
            }

            foreach (var model in _modelManager.AvailableModels)
            {
                Models.Add(new ModelTierViewModel(model));
            }

            for (char c = 'A'; c <= 'Z'; c++)
            {
                AvailableTriggerKeys.Add(new KeyChoiceItem { VirtualKey = c, Label = c.ToString() });
            }
            for (int f = 1; f <= 12; f++)
            {
                AvailableTriggerKeys.Add(new KeyChoiceItem { VirtualKey = 0x70 + (f - 1), Label = $"F{f}" });
            }
            AvailableTriggerKeys.Add(new KeyChoiceItem { VirtualKey = 0x20, Label = "Space" });
        }

        public string ActivePage
        {
            get => _activePage;
            set => SetProperty(ref _activePage, value);
        }

        public DictationState DictationState
        {
            get => _dictationState;
            set
            {
                if (SetProperty(ref _dictationState, value))
                {
                    OnPropertyChanged(nameof(IsListening));
                    OnPropertyChanged(nameof(IsProcessing));
                    OnPropertyChanged(nameof(HasMicError));
                    OnPropertyChanged(nameof(IsModelReadyOffline));
                    OnPropertyChanged(nameof(DictationButtonTitle));
                    NotifyWaveVisualsChanged();
                }
            }
        }

        public bool IsListening => _dictationState == DictationState.Listening;
        public bool IsProcessing => _dictationState == DictationState.Processing;
        public bool HasMicError => _dictationState == DictationState.Error;
        public bool IsModelReadyOffline => _dictationState != DictationState.ModelNotReady;

        public string DictationButtonTitle => _dictationState switch
        {
            DictationState.Listening => _settings.AutoLiveDictation ? "Listening Live... Speak Now" : "Listening... Click to Stop",
            DictationState.Processing => "Preparing / Recognizing...",
            DictationState.ModelNotReady => "Download Speech Model First",
            DictationState.Error => "Microphone Issue — Click to Retry",
            _ => _settings.AutoLiveDictation ? "Tap Once for Live Voice Typing" : "Click to Start Voice Typing"
        };

        public string StatusMessage
        {
            get => _statusMessage;
            set => SetProperty(ref _statusMessage, value);
        }

        public string LastRecognizedText
        {
            get => _lastRecognizedText;
            set => SetProperty(ref _lastRecognizedText, value);
        }

        public string PracticePadText
        {
            get => _practicePadText;
            set => SetProperty(ref _practicePadText, value);
        }

        public float InputLevel
        {
            get => _inputLevel;
            set
            {
                if (SetProperty(ref _inputLevel, value))
                {
                    NotifyWaveVisualsChanged();
                }
            }
        }

        public double MicCorePulseScale
        {
            get
            {
                if (_dictationState != DictationState.Listening) return 1.0;
                double idlePulse = 0.025 * (0.5 + 0.5 * Math.Sin(_wavePhase));
                return 1.01 + idlePulse + Math.Min(0.075, _inputLevel * 0.085);
            }
        }

        public double MicWaveInnerScale
        {
            get
            {
                if (_dictationState != DictationState.Listening) return 1.0;
                double idleRipple = 0.05 * (0.5 + 0.5 * Math.Sin(_wavePhase));
                return 1.05 + idleRipple + Math.Min(0.28, _inputLevel * 0.34);
            }
        }

        public double MicWaveOuterScale
        {
            get
            {
                if (_dictationState != DictationState.Listening) return 1.0;
                double idleRipple = 0.08 * (0.5 + 0.5 * Math.Sin(_wavePhase * 0.85 + 0.9));
                return 1.10 + idleRipple + Math.Min(0.46, _inputLevel * 0.56);
            }
        }

        public double WaveBar1Scale => ComputeWaveBarScale(0.58, 0.0);
        public double WaveBar2Scale => ComputeWaveBarScale(0.86, 1.1);
        public double WaveBar3Scale => ComputeWaveBarScale(1.00, 2.2);
        public double WaveBar4Scale => ComputeWaveBarScale(0.84, 3.3);
        public double WaveBar5Scale => ComputeWaveBarScale(0.60, 4.4);

        private double ComputeWaveBarScale(double weight, double phaseOffset)
        {
            if (_dictationState != DictationState.Listening) return 0.24;
            double oscillator = 0.5 + 0.5 * Math.Sin(_wavePhase * 1.45 + phaseOffset);
            double voiceAmp = Math.Max(0.18, Math.Min(1.0, _inputLevel * 0.95 + oscillator * 0.28));
            return Math.Min(1.05, 0.24 + (voiceAmp * 0.78 * weight));
        }

        private void NotifyWaveVisualsChanged()
        {
            OnPropertyChanged(nameof(MicCorePulseScale));
            OnPropertyChanged(nameof(MicWaveInnerScale));
            OnPropertyChanged(nameof(MicWaveOuterScale));
            OnPropertyChanged(nameof(WaveBar1Scale));
            OnPropertyChanged(nameof(WaveBar2Scale));
            OnPropertyChanged(nameof(WaveBar3Scale));
            OnPropertyChanged(nameof(WaveBar4Scale));
            OnPropertyChanged(nameof(WaveBar5Scale));
        }

        private void UpdateWaveTimerState()
        {
            if (_wavePulseTimer == null) return;
            bool shouldRun = _dictationState == DictationState.Listening || _isMicTesting;
            if (shouldRun && !_wavePulseTimer.IsEnabled)
            {
                _wavePulseTimer.Start();
            }
            else if (!shouldRun && _wavePulseTimer.IsEnabled)
            {
                _wavePulseTimer.Stop();
            }
        }

        private void OnWavePulseTick()
        {
            if (_dictationState != DictationState.Listening && !_isMicTesting)
            {
                _wavePulseTimer?.Stop();
                return;
            }

            _wavePhase += 0.42;
            if (_wavePhase > Math.PI * 200)
            {
                _wavePhase = 0;
            }

            // Gentle decay if no fresh audio callback just bumped _smoothedVisualLevel
            _smoothedVisualLevel *= 0.88f;
            _inputLevel = _smoothedVisualLevel;
            OnPropertyChanged(nameof(InputLevel));
            NotifyWaveVisualsChanged();
        }

        private static float BoostVisualLevel(float raw)
        {
            if (float.IsNaN(raw) || float.IsInfinity(raw) || raw <= 0.002f)
            {
                return 0f;
            }
            double boosted = Math.Pow(Math.Max(0.0, Math.Min(1.0, raw)), 0.58) * 1.35;
            return (float)Math.Min(1.0, boosted);
        }

        public bool IsMicTesting
        {
            get => _isMicTesting;
            set
            {
                if (SetProperty(ref _isMicTesting, value))
                {
                    OnPropertyChanged(nameof(MicTestButtonText));
                    UpdateWaveTimerState();
                }
            }
        }

        public string MicTestButtonText => _isMicTesting ? "Stop Microphone Test" : "Test Microphone";

        public string MicStatusMessage
        {
            get => _micStatusMessage;
            set => SetProperty(ref _micStatusMessage, value);
        }

        public string SelectedLanguageCode
        {
            get => _settings.SelectedLanguageCode;
            set
            {
                if (_settings.SelectedLanguageCode != value)
                {
                    SelectLanguage(value);
                }
            }
        }

        public string SelectedLanguageDisplay => DictationCoordinator.GetLanguageLabel(_settings.SelectedLanguageCode);

        public string HotkeyDisplay => _settings.ToHotkeyBinding().DisplayText;

        public string SelectedMicrophoneId
        {
            get => _settings.SelectedMicrophoneId;
            set
            {
                if (_settings.SelectedMicrophoneId != value)
                {
                    _settings.SelectedMicrophoneId = value ?? string.Empty;
                    _settingsService.Save(_settings);
                    OnPropertyChanged();
                }
            }
        }

        public bool StartWithWindows
        {
            get => _settings.StartWithWindows;
            set
            {
                if (_settings.StartWithWindows != value)
                {
                    if (_startupService.SetEnabled(value, out string err))
                    {
                        _settings.StartWithWindows = value;
                        _settingsService.Save(_settings);
                    }
                    else
                    {
                        MicStatusMessage = err;
                    }
                    OnPropertyChanged();
                }
            }
        }

        public bool MinimizeToTray
        {
            get => _settings.MinimizeToTray;
            set
            {
                _settings.MinimizeToTray = value;
                _settingsService.Save(_settings);
                OnPropertyChanged();
            }
        }

        public bool ShowFloatingWidget
        {
            get => _settings.ShowFloatingWidget;
            set
            {
                _settings.ShowFloatingWidget = value;
                _settingsService.Save(_settings);
                OnPropertyChanged();
                FloatingWidgetVisibilityChanged?.Invoke(value);
            }
        }

        public bool FloatingWidgetAlwaysOnTop
        {
            get => _settings.FloatingWidgetAlwaysOnTop;
            set
            {
                _settings.FloatingWidgetAlwaysOnTop = value;
                _settingsService.Save(_settings);
                OnPropertyChanged();
                FloatingWidgetTopmostChanged?.Invoke(value);
            }
        }

        public TextInsertionMethod InsertionMethod
        {
            get => _settings.InsertionMethod;
            set
            {
                _settings.InsertionMethod = value;
                _settingsService.Save(_settings);
                OnPropertyChanged();
            }
        }

        public IReadOnlyList<TextInsertionMethod> InsertionMethods { get; } = new[]
        {
            TextInsertionMethod.AutoUnicodeWithClipboardFallback,
            TextInsertionMethod.UnicodeKeyboardOnly,
            TextInsertionMethod.ClipboardPastePreserve
        };

        public int InferenceThreads
        {
            get => _settings.InferenceThreads;
            set
            {
                _settings.InferenceThreads = Math.Max(1, Math.Min(16, value));
                _settingsService.Save(_settings);
                OnPropertyChanged();
            }
        }

        public bool UseBeamSearch
        {
            get => _settings.UseBeamSearch;
            set
            {
                _settings.UseBeamSearch = value;
                _settingsService.Save(_settings);
                OnPropertyChanged();
            }
        }

        public bool AppendTrailingSpace
        {
            get => _settings.AppendTrailingSpace;
            set
            {
                _settings.AppendTrailingSpace = value;
                _settingsService.Save(_settings);
                OnPropertyChanged();
            }
        }

        public bool IsBengaliSelected => string.Equals(_settings.SelectedLanguageCode, "bn", StringComparison.OrdinalIgnoreCase);

        public BengaliOutputMode SelectedBengaliOutputMode
        {
            get => _settings.BengaliOutputMode;
            set
            {
                if (_settings.BengaliOutputMode != value)
                {
                    _settings.BengaliOutputMode = value;
                    _settingsService.Save(_settings);
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(IsBijoyMode));
                    OnPropertyChanged(nameof(BengaliFormatBadgeText));
                    _ = _coordinator.RefreshModelReadinessAsync(_settings);
                    TrayStateRefreshRequested?.Invoke();
                }
            }
        }

        public bool IsBijoyMode
        {
            get => _settings.BengaliOutputMode == BengaliOutputMode.BijoyAnsi;
            set => SelectedBengaliOutputMode = value ? BengaliOutputMode.BijoyAnsi : BengaliOutputMode.Unicode;
        }

        public string BengaliFormatBadgeText => IsBijoyMode ? "Bijoy (SutonnyMJ)" : "Unicode";

        public IReadOnlyList<BengaliOutputMode> BengaliOutputModes { get; } = new[]
        {
            BengaliOutputMode.Unicode,
            BengaliOutputMode.BijoyAnsi
        };

        public bool AutoLiveDictation
        {
            get => _settings.AutoLiveDictation;
            set
            {
                if (_settings.AutoLiveDictation != value)
                {
                    _settings.AutoLiveDictation = value;
                    _settingsService.Save(_settings);
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(DictationButtonTitle));
                }
            }
        }

        public int SilenceTimeoutSeconds
        {
            get => _settings.SilenceTimeoutSeconds;
            set
            {
                int clamped = Math.Max(2, Math.Min(10, value));
                if (_settings.SilenceTimeoutSeconds != clamped)
                {
                    _settings.SilenceTimeoutSeconds = clamped;
                    _settingsService.Save(_settings);
                    OnPropertyChanged();
                }
            }
        }

        public string ModelStorageDirectory
        {
            get => _settings.ModelStorageDirectory;
            set
            {
                if (!string.IsNullOrWhiteSpace(value))
                {
                    _settings.ModelStorageDirectory = value;
                    _settingsService.Save(_settings);
                    OnPropertyChanged();
                    RefreshLanguageAndModelStates();
                }
            }
        }

        public bool HotkeyControl
        {
            get => _settings.HotkeyControl;
            set { _settings.HotkeyControl = value; OnPropertyChanged(); }
        }

        public bool HotkeyShift
        {
            get => _settings.HotkeyShift;
            set { _settings.HotkeyShift = value; OnPropertyChanged(); }
        }

        public bool HotkeyAlt
        {
            get => _settings.HotkeyAlt;
            set { _settings.HotkeyAlt = value; OnPropertyChanged(); }
        }

        public int HotkeyVirtualKey
        {
            get => _settings.HotkeyVirtualKey;
            set { _settings.HotkeyVirtualKey = value; OnPropertyChanged(); }
        }

        public string HotkeyStatusMessage
        {
            get => _hotkeyStatusMessage;
            set => SetProperty(ref _hotkeyStatusMessage, value);
        }

        public bool HasHotkeyError
        {
            get => _hasHotkeyError;
            set => SetProperty(ref _hasHotkeyError, value);
        }

        public string LanguageManagerMessage
        {
            get => _languageManagerMessage;
            set => SetProperty(ref _languageManagerMessage, value);
        }

        public string AppVersion => Strings.AppVersion;
        public string DeveloperNameBengali => Strings.DeveloperNameBengali;
        public string DeveloperNameEnglish => Strings.DeveloperNameEnglish;
        public string CopyrightNotice => Strings.CopyrightNotice;

        public string OsEnvironmentSummary =>
            $"{OsVersionHelper.GetFriendlyOsName()} ({(Environment.Is64BitProcess ? "x64" : "x86")}) • Native Engine: {_engine.LoadedDllName}";

        public void SelectLanguage(string languageCode)
        {
            if (string.IsNullOrWhiteSpace(languageCode)) return;
            _settings.SelectedLanguageCode = languageCode;

            var activeModel = _modelManager.GetModelById(_settings.SelectedModelId);
            bool activeSupportsLang = activeModel != null &&
                activeModel.SupportedLanguageCodes.Exists(c => string.Equals(c, languageCode, StringComparison.OrdinalIgnoreCase));
            bool isWeakForBangla = string.Equals(languageCode, "bn", StringComparison.OrdinalIgnoreCase) &&
                (activeModel?.Id == "whisper-tiny" || activeModel?.Id == "whisper-base");

            if (!activeSupportsLang || isWeakForBangla)
            {
                var betterInstalled = FindBestInstalledModelForLanguage(languageCode, excludeWeakForBangla: true);
                if (betterInstalled != null && !string.Equals(betterInstalled.Id, _settings.SelectedModelId, StringComparison.OrdinalIgnoreCase))
                {
                    _settings.SelectedModelId = betterInstalled.Id;
                    LanguageManagerMessage = $"Auto-selected {betterInstalled.Tier} ({betterInstalled.FileName}) for {DictationCoordinator.GetLanguageLabel(languageCode)}.";
                }
            }

            _settingsService.Save(_settings);

            foreach (var item in Languages)
            {
                item.IsSelected = string.Equals(item.Code, languageCode, StringComparison.OrdinalIgnoreCase);
            }

            OnPropertyChanged(nameof(SelectedLanguageCode));
            OnPropertyChanged(nameof(SelectedLanguageDisplay));
            OnPropertyChanged(nameof(IsBengaliSelected));
            RefreshModelListFast();
            _ = _coordinator.RefreshModelReadinessAsync(_settings);
            TrayStateRefreshRequested?.Invoke();
        }

        private ModelManifestEntry? FindBestInstalledModelForLanguage(string languageCode, bool excludeWeakForBangla)
        {
            return _modelManager.ResolveBestInstalledModel(null, languageCode, _settings.ModelStorageDirectory, excludeWeakForBangla);
        }

        public void ToggleBijoyOutputMode()
        {
            IsBijoyMode = !IsBijoyMode;
        }

        private void CopyPracticePad()
        {
            try
            {
                string source = !string.IsNullOrEmpty(PracticePadText) ? PracticePadText : LastRecognizedText;
                if (string.IsNullOrEmpty(source)) return;
                string toCopy = (IsBengaliSelected && IsBijoyMode)
                    ? BengaliUnicodeToBijoyConverter.Convert(source)
                    : source;
                Clipboard.SetText(toCopy, TextDataFormat.UnicodeText);
                StatusMessage = IsBengaliSelected && IsBijoyMode
                    ? "Copied in Bijoy ANSI format (ready to paste in SutonnyMJ)!"
                    : "Copied recognized text to clipboard!";
            }
            catch
            {
                // Ignore transient clipboard locks
            }
        }

        public void RefreshLanguageAndModelStates()
        {
            RefreshModelListFast();
            _ = _coordinator.RefreshModelReadinessAsync(_settings);
            OnPropertyChanged(nameof(OsEnvironmentSummary));
            TrayStateRefreshRequested?.Invoke();
        }

        private void RefreshModelListFast()
        {
            var resolved = _modelManager.ResolveBestInstalledModel(
                _settings.SelectedModelId,
                _settings.SelectedLanguageCode,
                _settings.ModelStorageDirectory,
                excludeWeakForBangla: false);

            if (resolved != null && !string.Equals(resolved.Id, _settings.SelectedModelId, StringComparison.OrdinalIgnoreCase))
            {
                _settings.SelectedModelId = resolved.Id;
                _settingsService.Save(_settings);
            }

            var activeModel = _modelManager.GetModelById(_settings.SelectedModelId);
            bool activeModelValid = false;

            foreach (var modelVm in Models)
            {
                var check = _modelManager.InspectInstalledModel(_settings.ModelStorageDirectory, modelVm.ManifestEntry, verifyFullChecksum: false);
                modelVm.IsInstalled = check.IsValid;
                modelVm.IsActive = string.Equals(modelVm.Id, _settings.SelectedModelId, StringComparison.OrdinalIgnoreCase);
                modelVm.StatusText = check.IsValid
                    ? (modelVm.IsActive ? "Active & Ready (Offline)" : "Installed & Ready")
                    : check.Message;

                if (modelVm.IsActive && check.IsValid)
                {
                    activeModelValid = true;
                }
            }

            foreach (var langVm in Languages)
            {
                langVm.IsSelected = string.Equals(langVm.Code, _settings.SelectedLanguageCode, StringComparison.OrdinalIgnoreCase);
                bool supported = activeModel != null &&
                    activeModel.SupportedLanguageCodes.Exists(c => string.Equals(c, langVm.Code, StringComparison.OrdinalIgnoreCase));
                langVm.IsOfflineReady = activeModelValid && supported;

                if (activeModel != null && activeModel.LanguageQualityNotes.TryGetValue(langVm.Code, out string? note))
                {
                    langVm.QualityNote = note;
                }

                if (langVm.IsOfflineReady)
                {
                    langVm.StatusSummary = $"Offline Ready ({activeModel!.FileName})";
                }
                else if (activeModel != null && !supported)
                {
                    var fallback = FindBestInstalledModelForLanguage(langVm.Code, excludeWeakForBangla: false);
                    langVm.StatusSummary = fallback != null
                        ? $"Auto-switches to {fallback.FileName} when selected"
                        : "Requires a 4-language model (Medium Q5 / Small / Turbo)";
                }
                else
                {
                    langVm.StatusSummary = activeModel != null
                        ? $"Requires {activeModel.FileName} download"
                        : "No speech model selected";
                }
            }
        }

        private async Task DownloadModelAsync(ModelTierViewModel modelVm)
        {
            if (modelVm.IsDownloading) return;

            _downloadCts?.Cancel();
            _downloadCts = new CancellationTokenSource();
            modelVm.IsDownloading = true;
            modelVm.DownloadProgress = 0;
            modelVm.ProgressStage = "Starting download...";
            LanguageManagerMessage = $"Downloading {modelVm.FileName} from {modelVm.SourceName}...";

            var progress = new Progress<ModelDownloadProgress>(p =>
            {
                modelVm.DownloadProgress = p.Percentage;
                modelVm.ProgressStage = $"{p.Stage} {ModelManagerService.FormatBytes(p.BytesReceived)} / {ModelManagerService.FormatBytes(p.TotalBytes)}";
            });

            try
            {
                var result = await _modelManager.DownloadAndVerifyModelAsync(
                    _settings.ModelStorageDirectory,
                    modelVm.ManifestEntry,
                    progress,
                    _downloadCts.Token).ConfigureAwait(true);

                if (result.IsValid)
                {
                    _settings.SelectedModelId = modelVm.Id;
                    if (!modelVm.ManifestEntry.SupportedLanguageCodes.Exists(c =>
                            string.Equals(c, _settings.SelectedLanguageCode, StringComparison.OrdinalIgnoreCase)) &&
                        modelVm.ManifestEntry.SupportedLanguageCodes.Count > 0)
                    {
                        _settings.SelectedLanguageCode = modelVm.ManifestEntry.SupportedLanguageCodes[0];
                        OnPropertyChanged(nameof(SelectedLanguageCode));
                        OnPropertyChanged(nameof(SelectedLanguageDisplay));
                        OnPropertyChanged(nameof(IsBengaliSelected));
                    }
                    _settingsService.Save(_settings);

                    LanguageManagerMessage = modelVm.ManifestEntry.IsSharedMultilingual
                        ? $"{modelVm.FileName} downloaded and verified! All 4 languages (বাংলা, العربية, English, اردو) are now ready offline."
                        : $"{modelVm.FileName} downloaded and verified! Dedicated Bangla Pro model is active and ready offline.";
                }
                else
                {
                    LanguageManagerMessage = result.Message;
                }
            }
            catch (OperationCanceledException)
            {
                LanguageManagerMessage = "Download paused/cancelled. Partial file was saved so you can resume later.";
            }
            catch (Exception ex)
            {
                LanguageManagerMessage = $"Download failed: {ex.Message}";
            }
            finally
            {
                modelVm.IsDownloading = false;
                RefreshLanguageAndModelStates();
            }
        }

        private void ActivateModel(ModelTierViewModel modelVm)
        {
            if (!modelVm.IsInstalled)
            {
                LanguageManagerMessage = $"Please download {modelVm.FileName} before activating it.";
                return;
            }
            _settings.SelectedModelId = modelVm.Id;
            _settingsService.Save(_settings);
            LanguageManagerMessage = $"Activated {modelVm.Tier} ({modelVm.FileName}) for offline speech recognition.";
            RefreshLanguageAndModelStates();
        }

        private void RemoveModel(ModelTierViewModel modelVm)
        {
            bool ok = _modelManager.TryDeleteModel(
                _settings.ModelStorageDirectory,
                modelVm.ManifestEntry,
                path => _engine.IsModelPathInUse(path) || _dictationState == DictationState.Listening || _dictationState == DictationState.Processing,
                out string msg);

            LanguageManagerMessage = msg;
            if (ok)
            {
                RefreshLanguageAndModelStates();
            }
        }

        private void RefreshMicrophones()
        {
            _ = RefreshMicrophonesAsync();
        }

        private async Task RefreshMicrophonesAsync()
        {
            var result = await Task.Run(() =>
            {
                var devices = _audio.GetMicrophones(out string err);
                return (devices, err);
            }).ConfigureAwait(false);

            var disp = Application.Current?.Dispatcher;
            if (disp != null && !disp.HasShutdownStarted)
            {
                _ = disp.BeginInvoke(new Action(() =>
                {
                    Microphones.Clear();
                    Microphones.Add(new AudioInputDevice { Id = string.Empty, Name = "System Default Microphone", IsDefault = true });
                    foreach (var d in result.devices)
                    {
                        Microphones.Add(d);
                    }

                    MicStatusMessage = string.IsNullOrWhiteSpace(result.err)
                        ? $"Detected {result.devices.Count} active microphone(s)."
                        : result.err;
                }));
            }
        }

        private void ToggleMicTest()
        {
            if (IsMicTesting)
            {
                _audio.StopMicrophoneTest();
                IsMicTesting = false;
                MicStatusMessage = "Microphone test stopped.";
            }
            else
            {
                if (_audio.StartMicrophoneTest(_settings.SelectedMicrophoneId, out string err))
                {
                    IsMicTesting = true;
                    MicStatusMessage = "Speak into your microphone to test input levels...";
                }
                else
                {
                    MicStatusMessage = err;
                }
            }
        }

        private void ApplyHotkey()
        {
            var keyItem = AvailableTriggerKeys.FirstOrDefault(k => k.VirtualKey == _settings.HotkeyVirtualKey);
            _settings.HotkeyKeyDisplay = keyItem?.Label ?? ((char)_settings.HotkeyVirtualKey).ToString();

            var binding = _settings.ToHotkeyBinding();
            if (_hotkeyService.TryRegister(binding, out string err))
            {
                _settingsService.Save(_settings);
                HasHotkeyError = false;
                HotkeyStatusMessage = $"Global shortcut updated to {binding.DisplayText}.";
                OnPropertyChanged(nameof(HotkeyDisplay));
            }
            else
            {
                HasHotkeyError = true;
                HotkeyStatusMessage = err;
            }
        }

        private void ResetDefaultHotkey()
        {
            _settings.HotkeyControl = true;
            _settings.HotkeyShift = true;
            _settings.HotkeyAlt = false;
            _settings.HotkeyVirtualKey = 0x56;
            _settings.HotkeyKeyDisplay = "V";
            OnPropertyChanged(nameof(HotkeyControl));
            OnPropertyChanged(nameof(HotkeyShift));
            OnPropertyChanged(nameof(HotkeyAlt));
            OnPropertyChanged(nameof(HotkeyVirtualKey));
            ApplyHotkey();
        }

        private void BrowseModelFolder()
        {
            using (var dialog = new System.Windows.Forms.FolderBrowserDialog())
            {
                dialog.Description = "Select folder to store offline Whisper speech models";
                dialog.SelectedPath = _settings.ModelStorageDirectory;
                if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    ModelStorageDirectory = dialog.SelectedPath;
                }
            }
        }

        public void SaveFloatingWidgetPosition(double left, double top)
        {
            _settings.FloatingWidgetLeft = left;
            _settings.FloatingWidgetTop = top;
            _settingsService.Save(_settings);
        }

        public AppSettings CurrentSettings => _settings;
    }
}
