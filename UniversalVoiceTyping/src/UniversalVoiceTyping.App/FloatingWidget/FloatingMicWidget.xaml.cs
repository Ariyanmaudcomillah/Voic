using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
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
        private double _wavePhaseRad;
        private float _latestBoostedLevel;
        private string _lastVisualKey = string.Empty;
        private readonly DispatcherTimer _waveTimer;

        public event Action? ToggleDictationRequested;
        public event Action? ToggleBijoyRequested;
        public event Action? OpenSettingsRequested;
        public event Action? OpenAppRequested;
        public event Action? HideRequested;
        public event Action<double, double>? PositionChanged;

        public FloatingMicWidget()
        {
            InitializeComponent();
            _waveTimer = new DispatcherTimer(DispatcherPriority.Render, Dispatcher)
            {
                Interval = TimeSpan.FromMilliseconds(55)
            };
            _waveTimer.Tick += (_, _) => OnWaveTimerTick();
        }

        protected override void OnClosed(EventArgs e)
        {
            _waveTimer.Stop();
            base.OnClosed(e);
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

        private string _lastStyleKey = string.Empty;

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

            SubtitleLine.ToolTip = statusSummary;
            string styleKey = $"{(int)state}|{languageCode}|{isBijoyMode}";
            bool styleChanged = !string.Equals(_lastStyleKey, styleKey, StringComparison.Ordinal);
            _lastStyleKey = styleKey;

            if (styleChanged)
            {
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
            }

            switch (state)
            {
                case DictationState.Listening:
                    TitleLine.Text = "Listening Live...";
                    SubtitleLine.Text = string.IsNullOrEmpty(shortHint) ? "Speak now • Auto-stops in 3s" : shortHint;
                    if (styleChanged)
                    {
                        ApplyMicVisualStyle(
                            Color.FromRgb(34, 211, 153),
                            Color.FromRgb(5, 150, 105),
                            Color.FromRgb(167, 243, 208),
                            2.6,
                            Color.FromArgb(52, 16, 185, 129),
                            Color.FromArgb(88, 16, 185, 129),
                            showWaveBars: true);
                        if (!_waveTimer.IsEnabled)
                        {
                            _waveTimer.Start();
                        }
                        RenderLiveWaveFrame();
                    }
                    break;

                case DictationState.Processing:
                    _waveTimer.Stop();
                    _latestBoostedLevel = 0f;
                    TitleLine.Text = "Recognizing...";
                    SubtitleLine.Text = "Offline processing";
                    if (styleChanged)
                    {
                        ApplyMicVisualStyle(
                            Color.FromRgb(59, 130, 246),
                            Color.FromRgb(29, 78, 216),
                            Color.FromRgb(147, 197, 253),
                            2.5,
                            Color.FromArgb(36, 37, 99, 235),
                            Color.FromArgb(56, 37, 99, 235),
                            showWaveBars: false);
                        ResetWaveTransforms();
                    }
                    break;

                case DictationState.ModelNotReady:
                    _waveTimer.Stop();
                    _latestBoostedLevel = 0f;
                    TitleLine.Text = "Model Needed";
                    SubtitleLine.Text = "Tap mic to download";
                    if (styleChanged)
                    {
                        ApplyMicVisualStyle(
                            Color.FromRgb(245, 158, 11),
                            Color.FromRgb(217, 119, 6),
                            Color.FromRgb(253, 230, 138),
                            2.0,
                            Color.FromArgb(30, 245, 158, 11),
                            Color.FromArgb(46, 245, 158, 11),
                            showWaveBars: false);
                        ResetWaveTransforms();
                    }
                    break;

                case DictationState.Error:
                    _waveTimer.Stop();
                    _latestBoostedLevel = 0f;
                    TitleLine.Text = "Tap Mic to Retry";
                    SubtitleLine.Text = string.IsNullOrEmpty(shortHint) ? "Click here for details" : shortHint;
                    if (styleChanged)
                    {
                        ApplyMicVisualStyle(
                            Color.FromRgb(239, 68, 68),
                            Color.FromRgb(185, 28, 28),
                            Color.FromRgb(252, 165, 165),
                            2.2,
                            Color.FromArgb(34, 239, 68, 68),
                            Color.FromArgb(52, 239, 68, 68),
                            showWaveBars: false);
                        ResetWaveTransforms();
                    }
                    break;

                default:
                    _waveTimer.Stop();
                    _latestBoostedLevel = 0f;
                    TitleLine.Text = "Tap Mic Once";
                    SubtitleLine.Text = "Speak live • Auto-stops";
                    if (styleChanged)
                    {
                        ApplyMicVisualStyle(
                            Color.FromRgb(32, 143, 255),
                            Color.FromRgb(11, 99, 223),
                            Color.FromRgb(185, 217, 255),
                            1.8,
                            Color.FromArgb(30, 17, 125, 246),
                            Color.FromArgb(48, 17, 125, 246),
                            showWaveBars: false);
                        ResetWaveTransforms();
                    }
                    break;
            }
        }

        private void ApplyMicVisualStyle(
            Color topColor,
            Color bottomColor,
            Color strokeColor,
            double strokeThickness,
            Color outerRing,
            Color innerRing,
            bool showWaveBars)
        {
            MicGradTop.Color = topColor;
            MicGradBottom.Color = bottomColor;
            MicCircle.Stroke = new SolidColorBrush(strokeColor);
            MicCircle.StrokeThickness = strokeThickness;
            WaveOuterRing.Fill = new SolidColorBrush(outerRing);
            WaveInnerRing.Fill = new SolidColorBrush(innerRing);
            WaveOuterRing.Opacity = showWaveBars ? 0.92 : 0.55;
            WaveInnerRing.Opacity = showWaveBars ? 0.96 : 0.72;
            MicGlyph.Visibility = showWaveBars ? Visibility.Collapsed : Visibility.Visible;
            WaveBarsPanel.Visibility = showWaveBars ? Visibility.Visible : Visibility.Collapsed;
        }

        public void UpdateAudioLevel(float level)
        {
            if (_currentState != DictationState.Listening)
            {
                _latestBoostedLevel = 0f;
                return;
            }

            float safe = float.IsNaN(level) || float.IsInfinity(level) ? 0f : Math.Max(0f, Math.Min(1f, level));
            _latestBoostedLevel = safe > _latestBoostedLevel
                ? safe
                : (_latestBoostedLevel * 0.60f + safe * 0.40f);
            RenderLiveWaveFrame();
        }

        private void OnWaveTimerTick()
        {
            if (_currentState != DictationState.Listening)
            {
                _waveTimer.Stop();
                ResetWaveTransforms();
                return;
            }

            _wavePhaseRad += 0.42;
            if (_wavePhaseRad > Math.PI * 200)
            {
                _wavePhaseRad = 0;
            }

            _latestBoostedLevel *= 0.88f;
            RenderLiveWaveFrame();
        }

        private void RenderLiveWaveFrame()
        {
            double level = Math.Max(0.0, Math.Min(1.0, _latestBoostedLevel));
            double outerPulse = 0.08 * (0.5 + 0.5 * Math.Sin(_wavePhaseRad * 0.85 + 0.9));
            double innerPulse = 0.05 * (0.5 + 0.5 * Math.Sin(_wavePhaseRad));
            double corePulse = 0.025 * (0.5 + 0.5 * Math.Sin(_wavePhaseRad));

            double outerS = 1.10 + outerPulse + Math.Min(0.46, level * 0.56);
            WaveOuterScale.ScaleX = outerS;
            WaveOuterScale.ScaleY = outerS;

            double innerS = 1.05 + innerPulse + Math.Min(0.28, level * 0.34);
            WaveInnerScale.ScaleX = innerS;
            WaveInnerScale.ScaleY = innerS;

            double circleS = 1.01 + corePulse + Math.Min(0.075, level * 0.085);
            MicCircleScale.ScaleX = circleS;
            MicCircleScale.ScaleY = circleS;

            WaveBar1Scale.ScaleY = ComputeWaveBar(level, 0.58, 0.0);
            WaveBar2Scale.ScaleY = ComputeWaveBar(level, 0.86, 1.1);
            WaveBar3Scale.ScaleY = ComputeWaveBar(level, 1.00, 2.2);
            WaveBar4Scale.ScaleY = ComputeWaveBar(level, 0.84, 3.3);
            WaveBar5Scale.ScaleY = ComputeWaveBar(level, 0.60, 4.4);
        }

        private double ComputeWaveBar(double level, double weight, double phaseOffset)
        {
            double osc = 0.5 + 0.5 * Math.Sin(_wavePhaseRad * 1.45 + phaseOffset);
            double voiceAmp = Math.Max(0.18, Math.Min(1.0, level * 0.95 + osc * 0.28));
            return Math.Max(0.22, Math.Min(1.05, 0.24 + (voiceAmp * 0.78 * weight)));
        }

        private void ResetWaveTransforms()
        {
            WaveOuterScale.ScaleX = 1.0;
            WaveOuterScale.ScaleY = 1.0;
            WaveInnerScale.ScaleX = 1.0;
            WaveInnerScale.ScaleY = 1.0;
            MicCircleScale.ScaleX = 1.0;
            MicCircleScale.ScaleY = 1.0;
            WaveBar1Scale.ScaleY = 0.28;
            WaveBar2Scale.ScaleY = 0.45;
            WaveBar3Scale.ScaleY = 0.60;
            WaveBar4Scale.ScaleY = 0.45;
            WaveBar5Scale.ScaleY = 0.28;
        }

        private static bool IsButtonAncestor(DependencyObject? source)
        {
            while (source != null)
            {
                if (source is ButtonBase)
                {
                    return true;
                }
                source = VisualTreeHelper.GetParent(source);
            }
            return false;
        }

        private void WidgetSurface_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (IsButtonAncestor(e.OriginalSource as DependencyObject))
            {
                return;
            }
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
