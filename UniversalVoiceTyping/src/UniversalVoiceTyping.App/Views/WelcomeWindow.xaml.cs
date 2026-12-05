using System;
using System.Windows;
using System.Windows.Interop;
using UniversalVoiceTyping.App.Resources;
using UniversalVoiceTyping.App.Services;

namespace UniversalVoiceTyping.App.Views
{
    public partial class WelcomeWindow : Window
    {
        public event Action? ContinueRequested;

        public WelcomeWindow()
        {
            InitializeComponent();
            HeadingBlock.Text = Strings.WelcomeHeading;
            TitleBlock.Text = Strings.WelcomeTitle;
            TaglineBlock.Text = Strings.WelcomeTagline;
            DescriptionBlock.Text = Strings.WelcomeDescription;
            DeveloperBlock.Text = Strings.WelcomeDevelopedBy;
            ContinueBtn.Content = Strings.WelcomeContinueButton;
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            OsVersionHelper.TryEnableWindows11RoundedCorners(new WindowInteropHelper(this).Handle);
        }

        private void ContinueBtn_Click(object sender, RoutedEventArgs e)
        {
            ContinueRequested?.Invoke();
        }
    }
}
