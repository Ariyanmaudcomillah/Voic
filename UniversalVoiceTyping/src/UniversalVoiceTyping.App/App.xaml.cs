using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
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
        private EventWaitHandle? _activateWindowEvent;
        private Thread? _activationListenerThread;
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
        private WelcomeWindow? _activeWelcomeWindow;
        private volatile bool _isExiting;

        private const string SingleInstanceMutexName = "Local\\UniversalVoiceTyping_SingleInstance_Mutex";
        private const string ActivateEventName = "Local\\UniversalVoiceTyping_ActivateWindow_Event";

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            // Single-instance check: if a live instance exists, bring its window to the foreground.
            // If the previous instance just closed/crashed without signaling, wait briefly to take ownership cleanly.
            _singleInstanceMutex = new Mutex(true, SingleInstanceMutexName, out bool createdNew);
            if (!createdNew)
            {
                bool signaledLiveInstance = false;
                try
                {
                    using (var existingEvent = EventWaitHandle.OpenExisting(ActivateEventName))
                    {
                        existingEvent.Set();
                        signaledLiveInstance = true;
                    }
                }
                catch
                {
                    signaledLiveInstance = false;
                }

                if (signaledLiveInstance)
                {
                    Shutdown();
                    return;
                }

                // Previous process is shutting down or orphaned: wait up to 800ms for mutex ownership
                bool acquired = false;
                try
                {
                    acquired = _singleInstanceMutex.WaitOne(800);
                }
                catch (AbandonedMutexException)
                {
                    acquired = true;
                }

                if (!acquired)
                {
                    Shutdown();
                    return;
                }
            }

            _activateWindowEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName);
            _activationListenerThread = new Thread(ListenForSecondInstanceActivation)
            {
                IsBackground = true,
                Name = "UVT-ActivationListener"
            };
            _activationListenerThread.Start();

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
                LogCrash(args.Exception);
                MessageBox.Show(
                    $"An unexpected error occurred:\n\n{args.Exception.Message}",
                    "Universal Voice Typing",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                args.Handled = true;
            };

            AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            {
                if (args.ExceptionObject is Exception ex)
                {
                    LogCrash(ex);
                    MessageBox.Show(
                        $"An unexpected background error occurred:\n\n{ex.Message}",
                        "Universal Voice Typing",
                        MessageBoxButton.OK,
                        MessageBoxImage.Error);
                }
            };

            TaskScheduler.UnobservedTaskException += (_, args) =>
            {
                LogCrash(args.Exception);
                args.SetObserved();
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
            _mainViewModel.LiveAudioLevelForwarded += lvl => _floatingWidget?.UpdateAudioLevel(lvl);
            _mainViewModel.ReplayWelcomeRequested += () => ShowWelcomeWindow(isFirstLaunch: false);

            SyncTrayAndWidget();

            bool startMinimized = e.Args.Any(a => string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase));
            if (!settings.HasCompletedFirstLaunch)
            {
                ShowWelcomeWindow(isFirstLaunch: true);
            }
            else if (!startMinimized)
            {
                bool hasAnyModel = _mainViewModel.Models.Any(m => m.IsInstalled);
                ShowMainWindow(hasAnyModel ? "Home" : "Guide");
            }
        }

        private void ListenForSecondInstanceActivation()
        {
            while (!_isExiting && _activateWindowEvent != null)
            {
                try
                {
                    if (!_activateWindowEvent.WaitOne()) continue;
                    if (_isExiting) break;

                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (_isExiting) return;
                        if (_activeWelcomeWindow != null && _activeWelcomeWindow.IsVisible)
                        {
                            BringWindowToFront(_activeWelcomeWindow);
                        }
                        else
                        {
                            ShowMainWindow("Home");
                        }
                    }));
                }
                catch
                {
                    if (_isExiting) break;
                }
            }
        }

        private static void BringWindowToFront(Window win)
        {
            if (!win.IsVisible)
            {
                win.Show();
            }
            if (win.WindowState == WindowState.Minimized)
            {
                win.WindowState = WindowState.Normal;
            }
            win.Topmost = true;
            win.Activate();
            win.Topmost = false;
            win.Focus();
        }

        private void InitializeFloatingWidget(AppSettings settings)
        {
            _floatingWidget = new FloatingMicWidget();
            _floatingWidget.Topmost = settings.FloatingWidgetAlwaysOnTop;
            _floatingWidget.RestorePosition(settings.FloatingWidgetLeft, settings.FloatingWidgetTop);
            _floatingWidget.ToggleDictationRequested += () =>
            {
                if (_mainViewModel == null || _coordinator == null) return;
                if (_mainViewModel.DictationState == Models.DictationState.ModelNotReady &&
                    (_modelManager == null || _modelManager.ResolveBestInstalledModel(
                        _mainViewModel.CurrentSettings.SelectedModelId,
                        _mainViewModel.CurrentSettings.SelectedLanguageCode,
                        _mainViewModel.CurrentSettings.ModelStorageDirectory) == null))
                {
                    ShowMainWindow("LanguageManager");
                    return;
                }
                _coordinator.ToggleDictation(_mainViewModel.CurrentSettings);
            };
            _floatingWidget.ToggleBijoyRequested += () => _mainViewModel?.ToggleBijoyOutputMode();
            _floatingWidget.OpenSettingsRequested += () => ShowMainWindow("Settings");
            _floatingWidget.OpenAppRequested += () => ShowMainWindow("Home");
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
            _floatingWidget?.UpdateState(
                _mainViewModel.DictationState,
                _mainViewModel.SelectedLanguageCode,
                _mainViewModel.IsBijoyMode,
                _mainViewModel.StatusMessage);
        }

        private void ShowWelcomeWindow(bool isFirstLaunch)
        {
            if (_activeWelcomeWindow != null && _activeWelcomeWindow.IsVisible)
            {
                BringWindowToFront(_activeWelcomeWindow);
                return;
            }

            bool continued = false;
            var welcome = new WelcomeWindow();
            _activeWelcomeWindow = welcome;

            welcome.ContinueRequested += () =>
            {
                continued = true;
                if (isFirstLaunch && _mainViewModel != null && _settingsService != null)
                {
                    _mainViewModel.CurrentSettings.HasCompletedFirstLaunch = true;
                    _settingsService.Save(_mainViewModel.CurrentSettings);
                }
                welcome.Close();
                bool hasAnyModel = _mainViewModel != null && _mainViewModel.Models.Any(m => m.IsInstalled);
                ShowMainWindow(hasAnyModel ? "Home" : "Guide");
            };

            welcome.OpenLanguageManagerRequested += () =>
            {
                continued = true;
                if (isFirstLaunch && _mainViewModel != null && _settingsService != null)
                {
                    _mainViewModel.CurrentSettings.HasCompletedFirstLaunch = true;
                    _settingsService.Save(_mainViewModel.CurrentSettings);
                }
                welcome.Close();
                ShowMainWindow("LanguageManager");
            };

            welcome.Closed += (_, _) =>
            {
                if (ReferenceEquals(_activeWelcomeWindow, welcome))
                {
                    _activeWelcomeWindow = null;
                }
                if (isFirstLaunch && !continued && !_isExiting)
                {
                    ExitApplication();
                }
            };

            welcome.Show();
            BringWindowToFront(welcome);
        }

        private void ShowMainWindow(string page)
        {
            if (_mainWindow == null || _mainViewModel == null) return;
            _mainViewModel.ActivePage = page;
            BringWindowToFront(_mainWindow);
        }

        public void ExitApplication()
        {
            if (_isExiting) return;
            _isExiting = true;

            try { _coordinator?.AbortImmediately(); } catch { }
            try { _audioService?.StopMicrophoneTest(); } catch { }

            // Release single-instance handles FIRST so relaunching never gets blocked
            try
            {
                _activateWindowEvent?.Set();
                _activateWindowEvent?.Dispose();
                _activateWindowEvent = null;
            }
            catch
            {
                // Safe cleanup
            }

            try
            {
                _singleInstanceMutex?.ReleaseMutex();
            }
            catch
            {
                // Ignore if not owned or already released
            }
            try
            {
                _singleInstanceMutex?.Dispose();
                _singleInstanceMutex = null;
            }
            catch
            {
                // Safe cleanup
            }

            try { _hotkeyService?.Dispose(); } catch { }
            try { _trayService?.Dispose(); } catch { }
            try { _floatingWidget?.Close(); } catch { }
            try { _activeWelcomeWindow?.Close(); } catch { }
            try { _engineService?.Dispose(); } catch { }

            try { Shutdown(0); } catch { }
            Environment.Exit(0);
        }

        private static void LogCrash(Exception ex)
        {
            try
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "UniversalVoiceTyping");
                Directory.CreateDirectory(dir);
                string logPath = Path.Combine(dir, "crash.log");
                string entry = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}{Environment.NewLine}----------------------------------------{Environment.NewLine}";
                File.AppendAllText(logPath, entry);
            }
            catch
            {
                // Never throw while logging a crash
            }
        }
    }
}
