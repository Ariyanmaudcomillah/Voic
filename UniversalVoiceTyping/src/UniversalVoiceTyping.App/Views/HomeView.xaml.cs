using System.Windows;
using System.Windows.Controls;

namespace UniversalVoiceTyping.App.Views
{
    public partial class HomeView : UserControl
    {
        public HomeView()
        {
            InitializeComponent();
        }

        private void HeroMicButton_Click(object sender, RoutedEventArgs e)
        {
            // Keep keyboard focus in the Quick Live Pad when dictating from inside the main window
            PracticePadBox.Focus();
            PracticePadBox.CaretIndex = PracticePadBox.Text?.Length ?? 0;
        }
    }
}
