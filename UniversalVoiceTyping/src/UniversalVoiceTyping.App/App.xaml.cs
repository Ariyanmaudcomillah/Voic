using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Windows;
using UniversalVoiceTyping.App.FloatingWidget;
using UniversalVoiceTyping.App.LanguageManager;
using UniversalVoiceTyping.App.Services;
using UniversalVoiceTyping.App.Settings;
using UniversalVoiceTyping.App.Tray;
using UniversalVoiceTyping.App.ViewModels;
using UniversalVoiceTyping.App.Views;

namespace UniversalVoiceTyping.App
{
    public partial class App : Application
    {
        private Mutex? _singleInstanceMutex;
        private SettingsService? _settingsService;
        private ModelManagerService? _modelManager;
        private VoiceTypingEngineService? _engineService;
        private AudioCaptureService? _audioService;
        private TextInsertionService? _textInsertionService;
        private DictationCoordinator? _coordinator;
        private GlobalHotkeyService? _hotkeyService;
        private StartupService? _startupService;
        private TrayIconService? _trayService;
        private FloatingMicWidget? _floatingWidget;
        private MainViewModel? _mainViewModel;
        private MainWindow? _mainWindow;
        private bool _isExiting;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            // Prevent accidental duplicate instances
            _singleInstanceMutex = new Mutex(true, "Local\\UniversalVoiceTyping_SingleInstance_Mutex", out bool createdNew);
            if (!createdNew)
            {
                MessageBox.Show(
                    "Universal Voice Typing is already running in the System Tray.",
                    "Universal Voice Typing",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                Shutdown();
                return;
            }

            // Enable TLS 1.2 explicitly for Windows 7 / 8 / 8.1 Schannel HTTPS model downloads
            try
            {
                ServicePointManager.SecurityProtocol =
                    SecurityProtocolType.Tls12 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls;
            }
            catch
            {
                // Ignore if restricted by OS policy
            }

            DispatcherUnhandledException += (_, args) =>
            {
                MessageBox.Show(
                    $"An unexpected error occurred:\n\n{args.Exception.Message}",
                    "Universal Voice Typing",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                args.Handled = true;
            };

            _settingsService = new SettingsService();
            var settings = _settingsService.Load();

            try
            {
                _modelManager = new ModelManagerService();
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Failed to load speech model manifest:\n{ex.Message}",
                    "Universal Voice Typing",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                Shutdown();
                return;
            }

            _engineService = new VoiceTypingEngineService();
            _engineService.Initialize(out _);

            _audioService = new AudioCaptureService(_engineService);
            _textInsertionService = new TextInsertionService();
            _coordinator = new DictationCoordinator(_engineService, _audioService, _modelManager, _textInsertionService, _settingsService);
            _hotkeyService = new GlobalHotkeyService();
            _startupService = new StartupService();

            _mainViewModel = new MainViewModel(
                _settingsService,
                _modelManager,
                _engineService,
                _audioService,
                _coordinator,
                _hotkeyService,
                _startupService,
                settings);

            // Register global shortcut
            _hotkeyService.HotkeyPressed += () =>
            {
                Dispatcher.BeginInvoke(new Action(() => _coordinator.ToggleDictation(_mainViewModel.CurrentSettings)));
            };
            if (!_hotkeyService.TryRegister(settings.ToHotkeyBinding(), out string hotkeyErr))
            {
                _mainViewModel.HasHotkeyError = true;
                _mainViewModel.HotkeyStatusMessage = hotkeyErr;
            }

            // Initialize System Tray
            _trayService = new TrayIconService();
            _trayService.StartRequested += () => Dispatcher.BeginInvoke(new Action(() => _coordinator.StartListening(_mainViewModel.CurrentSettings)));
            _trayService.StopRequested += () => Dispatcher.BeginInvoke(new Action(() => _coordinator.StopIfActive(_mainViewModel.CurrentSettings)));
            _trayService.LanguageSelected += code => Dispatcher.BeginInvoke(new Action(() => _mainViewModel.SelectLanguage(code)));
            _trayService.OpenMainRequested += () => Dispatcher.BeginInvoke(new Action(() => ShowMainWindow("Home")));
            _trayService.OpenSettingsRequested += () => Dispatcher.BeginInvoke(new Action(() => ShowMainWindow("Settings")));
            _trayService.OpenAboutRequested += () => Dispatcher.BeginInvoke(new Action(() => ShowMainWindow("About")));
            _trayService.ExitRequested += () => Dispatcher.BeginInvoke(new Action(ExitApplication));

            // Initialize Main Window
            _mainWindow = new MainWindow(_mainViewModel);
            _mainWindow.Closing += (s, args) =>
            {
                if (!_isExiting && _mainViewModel.MinimizeToTray)
                {
                    args.Cancel = true;
                    _mainWindow.Hide();
                }
                else if (!_isExiting)
                {
                    ExitApplication();
                }
            };

            // Initialize Optional Floating Microphone Widget
            InitializeFloatingWidget(settings);

            _mainViewModel.FloatingWidgetVisibilityChanged += visible =>
            {
                if (_floatingWidget == null) return;
                if (visible) _floatingWidget.Show();
                else _floatingWidget.Hide();
            };
            _mainViewModel.FloatingWidgetTopmostChanged += topmost =>
            {
                if (_floatingWidget != null) _floatingWidget.Topmost = topmost;
            };
            _mainViewModel.TrayStateRefreshRequested += SyncTrayAndWidget;
            _mainViewModel.ReplayWelcomeRequested += () => ShowWelcomeWindow(isFirstLaunch: false);

            SyncTrayAndWidget();

            bool startMinimized = e.Args.Any(a => string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase));
            if (!settings.HasCompletedFirstLaunch)
            {
                ShowWelcomeWindow(isFirstLaunch: true);
            }
            else if (!startMinimized)
            {
                ShowMainWindow("Home");
            }
        }

        private void InitializeFloatingWidget(AppSettings settings)
        {
            _floatingWidget = new FloatingMicWidget();
            _floatingWidget.Topmost = settings.FloatingWidgetAlwaysOnTop;
            _floatingWidget.RestorePosition(settings.FloatingWidgetLeft, settings.FloatingWidgetTop);
            _floatingWidget.ToggleDictationRequested += () => _coordinator?.ToggleDictation(_mainViewModel!.CurrentSettings);
            _floatingWidget.OpenSettingsRequested += () => ShowMainWindow("Settings");
            _floatingWidget.HideRequested += () =>
            {
                if (_mainViewModel != null)
                {
                    _mainViewModel.ShowFloatingWidget = false;
                }
            };
            _floatingWidget.PositionChanged += (left, top) => _mainViewModel?.SaveFloatingWidgetPosition(left, top);

            if (settings.ShowFloatingWidget)
            {
                _floatingWidget.Show();
            }
        }

        private void SyncTrayAndWidget()
        {
            if (_mainViewModel == null) return;
            _trayService?.UpdateState(_mainViewModel.DictationState, _mainViewModel.SelectedLanguageCode, _mainViewModel.StatusMessage);
            _floatingWidget?.UpdateState(_mainViewModel.DictationState, _mainViewModel.SelectedLanguageCode);
        }

        private void ShowWelcomeWindow(bool isFirstLaunch)
        {
            var welcome = new WelcomeWindow();
            welcome.ContinueRequested += () =>
            {
                if (isFirstLaunch && _mainViewModel != null && _settingsService != null)
                {
                    _mainViewModel.CurrentSettings.HasCompletedFirstLaunch = true;
                    _settingsService.Save(_mainViewModel.CurrentSettings);
                }
                welcome.Close();
                ShowMainWindow("Home");
            };
            welcome.Show();
            welcome.Activate();
        }

        private void ShowMainWindow(string page)
        {
            if (_mainWindow == null || _mainViewModel == null) return;
            _mainViewModel.ActivePage = page;
            if (!_mainWindow.IsVisible)
            {
                _mainWindow.Show();
            }
            if (_mainWindow.WindowState == WindowState.Minimized)
            {
                _mainWindow.WindowState = WindowState.Normal;
            }
            _mainWindow.Activate();
        }

        public void ExitApplication()
        {
            if (_isExiting) return;
            _isExiting = true;

            _audioService?.StopMicrophoneTest();
            _hotkeyService?.Dispose();
            _trayService?.Dispose();
            _floatingWidget?.Close();
            _engineService?.Dispose();

            try
            {
                _singleInstanceMutex?.ReleaseMutex();
                _singleInstanceMutex?.Dispose();
            }
            catch
            {
                // Safe cleanup
            }

            Shutdown();
        }
    }
}
