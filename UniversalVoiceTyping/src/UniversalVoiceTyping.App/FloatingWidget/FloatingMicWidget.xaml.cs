using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using UniversalVoiceTyping.App.Models;

namespace UniversalVoiceTyping.App.FloatingWidget
{
    public partial class FloatingMicWidget : Window
    {
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WM_MOUSEACTIVATE = 0x0021;
        private const int MA_NOACTIVATE = 3;

        [DllImport("user32.dll", EntryPoint = "GetWindowLong")]
        private static extern IntPtr GetWindowLong32(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")]
        private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "SetWindowLong")]
        private static extern IntPtr SetWindowLong32(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")]
        private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        private DictationState _currentState = DictationState.Idle;
        private int _wavePhase;
        private bool _lastWasIdleZero;
        private int _lastLevelTick;
        private string _lastVisualKey = string.Empty;

        public event Action? ToggleDictationRequested;
        public event Action? ToggleBijoyRequested;
        public event Action? OpenSettingsRequested;
        public event Action? OpenAppRequested;
        public event Action? HideRequested;
        public event Action<double, double>? PositionChanged;

        public FloatingMicWidget()
        {
            InitializeComponent();
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            var source = PresentationSource.FromVisual(this) as HwndSource;
            if (source != null)
            {
                // Ensure clicking the floating widget NEVER steals focus from Word/Notepad/Browser
                IntPtr style = IntPtr.Size == 8
                    ? GetWindowLongPtr64(source.Handle, GWL_EXSTYLE)
                    : GetWindowLong32(source.Handle, GWL_EXSTYLE);
                long newStyle = style.ToInt64() | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW;
                if (IntPtr.Size == 8)
                    SetWindowLongPtr64(source.Handle, GWL_EXSTYLE, new IntPtr(newStyle));
                else
                    SetWindowLong32(source.Handle, GWL_EXSTYLE, new IntPtr(newStyle));

                source.AddHook(WndProc);
            }
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_MOUSEACTIVATE)
            {
                handled = true;
                return new IntPtr(MA_NOACTIVATE);
            }
            return IntPtr.Zero;
        }

        public void RestorePosition(double left, double top)
        {
            Rect workArea = SystemParameters.WorkArea;
            if (left >= workArea.Left && top >= workArea.Top &&
                left <= workArea.Right - 60 && top <= workArea.Bottom - 60)
            {
                Left = left;
                Top = top;
            }
            else
            {
                Left = workArea.Right - Width - 28;
                Top = workArea.Top + 28;
            }
        }

        public void UpdateState(DictationState state, string languageCode, bool isBijoyMode, string statusSummary)
        {
            string shortHint = string.IsNullOrWhiteSpace(statusSummary)
                ? string.Empty
                : (statusSummary.Length > 34 ? statusSummary.Substring(0, 31) + "..." : statusSummary);

            string visualKey = $"{(int)state}|{languageCode}|{isBijoyMode}|{shortHint}";
            if (string.Equals(_lastVisualKey, visualKey, StringComparison.Ordinal))
            {
                return;
            }
            _lastVisualKey = visualKey;
            _currentState = state;

            LanguageBadgeText.Text = languageCode switch
            {
                "bn" => "বাংলা (bn)",
                "ar" => "العربية (ar)",
                "ur" => "اردو (ur)",
                _ => "English (en)"
            };

            bool isBengali = string.Equals(languageCode, "bn", StringComparison.OrdinalIgnoreCase);
            FormatToggleBtn.Visibility = isBengali ? Visibility.Visible : Visibility.Collapsed;
            if (isBengali)
            {
                FormatBadgeBorder.Background = new SolidColorBrush(isBijoyMode ? Color.FromRgb(236, 253, 245) : Colors.White);
                FormatBadgeBorder.BorderBrush = new SolidColorBrush(isBijoyMode ? Color.FromRgb(16, 185, 129) : Color.FromRgb(191, 215, 251));
                FormatBadgeText.Text = isBijoyMode ? "Bijoy" : "Unicode";
                FormatBadgeText.Foreground = new SolidColorBrush(isBijoyMode ? Color.FromRgb(4, 120, 87) : Color.FromRgb(15, 84, 189));
            }

            SubtitleLine.ToolTip = statusSummary;

            switch (state)
            {
                case DictationState.Listening:
                    TitleLine.Text = "Listening Live...";
                    SubtitleLine.Text = string.IsNullOrEmpty(shortHint) ? "Speak now • Auto-stops" : shortHint;
                    ApplyMicVisualStyle(
                        Color.FromRgb(28, 200, 138),
                        Color.FromRgb(13, 148, 100),
                        Color.FromArgb(44, 16, 185, 129),
                        Color.FromArgb(72, 16, 185, 129),
                        showWaveBars: true);
                    break;

                case DictationState.Processing:
                    TitleLine.Text = "Recognizing...";
                    SubtitleLine.Text = "Offline processing";
                    ApplyMicVisualStyle(
                        Color.FromRgb(59, 130, 246),
                        Color.FromRgb(29, 78, 216),
                        Color.FromArgb(26, 37, 99, 235),
                        Color.FromArgb(40, 37, 99, 235),
                        showWaveBars: false);
                    UpdateAudioLevel(0f);
                    break;

                case DictationState.ModelNotReady:
                    TitleLine.Text = "Model Needed";
                    SubtitleLine.Text = "Tap mic to download";
                    ApplyMicVisualStyle(
                        Color.FromRgb(245, 158, 11),
                        Color.FromRgb(217, 119, 6),
                        Color.FromArgb(26, 245, 158, 11),
                        Color.FromArgb(40, 245, 158, 11),
                        showWaveBars: false);
                    UpdateAudioLevel(0f);
                    break;

                case DictationState.Error:
                    TitleLine.Text = "Tap Mic to Retry";
                    SubtitleLine.Text = string.IsNullOrEmpty(shortHint) ? "Click here for details" : shortHint;
                    ApplyMicVisualStyle(
                        Color.FromRgb(239, 68, 68),
                        Color.FromRgb(185, 28, 28),
                        Color.FromArgb(28, 239, 68, 68),
                        Color.FromArgb(44, 239, 68, 68),
                        showWaveBars: false);
                    UpdateAudioLevel(0f);
                    break;

                default:
                    TitleLine.Text = "Tap Mic Once";
                    SubtitleLine.Text = "Speak live • Auto-stops";
                    ApplyMicVisualStyle(
                        Color.FromRgb(32, 143, 255),
                        Color.FromRgb(11, 99, 223),
                        Color.FromArgb(26, 17, 125, 246),
                        Color.FromArgb(40, 17, 125, 246),
                        showWaveBars: false);
                    UpdateAudioLevel(0f);
                    break;
            }
        }

        private void ApplyMicVisualStyle(Color topColor, Color bottomColor, Color outerRing, Color innerRing, bool showWaveBars)
        {
            MicGradTop.Color = topColor;
            MicGradBottom.Color = bottomColor;
            WaveOuterRing.Fill = new SolidColorBrush(outerRing);
            WaveInnerRing.Fill = new SolidColorBrush(innerRing);
            MicGlyph.Visibility = showWaveBars ? Visibility.Collapsed : Visibility.Visible;
            WaveBarsPanel.Visibility = showWaveBars ? Visibility.Visible : Visibility.Collapsed;
        }

        public void UpdateAudioLevel(float level)
        {
            if (_currentState != DictationState.Listening)
            {
                if (_lastWasIdleZero)
                {
                    return;
                }
                _lastWasIdleZero = true;
            }
            else
            {
                int tick = Environment.TickCount;
                if (!_lastWasIdleZero && unchecked(tick - _lastLevelTick) < 100)
                {
                    return;
                }
                _lastLevelTick = tick;
                _lastWasIdleZero = false;
            }

            double safe = _currentState == DictationState.Listening
                ? Math.Max(0.08, Math.Min(1.0, double.IsNaN(level) || double.IsInfinity(level) ? 0.0 : level))
                : 0.0;

            _wavePhase = (_wavePhase + 1) % 6;
            double ripple = _currentState == DictationState.Listening ? 0.04 * (_wavePhase % 3) : 0.0;

            double outerS = _currentState == DictationState.Listening ? 1.04 + safe * 0.40 + ripple : 1.0;
            WaveOuterScale.ScaleX = outerS;
            WaveOuterScale.ScaleY = outerS;

            double innerS = _currentState == DictationState.Listening ? 1.02 + safe * 0.24 + (ripple * 0.5) : 1.0;
            WaveInnerScale.ScaleX = innerS;
            WaveInnerScale.ScaleY = innerS;

            WaveBar1Scale.ScaleY = ClampScale(0.24 + safe * (0.44 + (_wavePhase % 2 == 0 ? 0.12 : 0.0)));
            WaveBar2Scale.ScaleY = ClampScale(0.30 + safe * (0.62 + (_wavePhase % 3 == 1 ? 0.14 : 0.0)));
            WaveBar3Scale.ScaleY = ClampScale(0.36 + safe * (0.70 + (_wavePhase % 2 == 1 ? 0.12 : 0.0)));
            WaveBar4Scale.ScaleY = ClampScale(0.30 + safe * (0.58 + (_wavePhase % 3 == 2 ? 0.14 : 0.0)));
            WaveBar5Scale.ScaleY = ClampScale(0.24 + safe * (0.44 + (_wavePhase % 2 == 1 ? 0.10 : 0.0)));
        }

        private static double ClampScale(double s) => Math.Max(0.20, Math.Min(1.05, s));

        private void WidgetSurface_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                try
                {
                    DragMove();
                    PositionChanged?.Invoke(Left, Top);
                }
                catch
                {
                    // Ignore transient drag exceptions
                }
            }
        }

        private void MicToggleBtn_Click(object sender, RoutedEventArgs e)
        {
            ToggleDictationRequested?.Invoke();
        }

        private void FormatToggleBtn_Click(object sender, RoutedEventArgs e)
        {
            ToggleBijoyRequested?.Invoke();
        }

        private void StatusPill_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            OpenAppRequested?.Invoke();
        }

        private void OpenSettingsBtn_Click(object sender, RoutedEventArgs e)
        {
            OpenSettingsRequested?.Invoke();
        }

        private void HideWidgetBtn_Click(object sender, RoutedEventArgs e)
        {
            HideRequested?.Invoke();
        }
    }
}
