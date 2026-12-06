using System;
using System.Windows;
using UniversalVoiceTyping.App.Resources;

namespace UniversalVoiceTyping.App.Views
{
    public partial class WelcomeWindow : Window
    {
        public event Action? ContinueRequested;
        public event Action? OpenLanguageManagerRequested;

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

        private void ContinueBtn_Click(object sender, RoutedEventArgs e)
        {
            ContinueRequested?.Invoke();
        }

        private void LanguageManagerBtn_Click(object sender, RoutedEventArgs e)
        {
            OpenLanguageManagerRequested?.Invoke();
        }
    }
}
