using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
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

        public event Action? ToggleDictationRequested;
        public event Action? OpenSettingsRequested;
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

        public void UpdateState(DictationState state, string languageCode)
        {
            LanguageBadgeText.Text = languageCode switch
            {
                "bn" => "বাংলা (bn)",
                "ar" => "العربية (ar)",
                "ur" => "اردو (ur)",
                _ => "English (en)"
            };

            switch (state)
            {
                case DictationState.Listening:
                    TitleLine.Text = "Listening...";
                    SubtitleLine.Text = "Speak now • Click to Stop";
                    break;
                case DictationState.Processing:
                    TitleLine.Text = "Recognizing...";
                    SubtitleLine.Text = "Offline processing";
                    break;
                case DictationState.ModelNotReady:
                    TitleLine.Text = "Model Needed";
                    SubtitleLine.Text = "Download in Language Manager";
                    break;
                case DictationState.Error:
                    TitleLine.Text = "Attention";
                    SubtitleLine.Text = "Check status in app";
                    break;
                default:
                    TitleLine.Text = "Voice Typing";
                    SubtitleLine.Text = "(Click to Start / Stop)";
                    break;
            }
        }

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
