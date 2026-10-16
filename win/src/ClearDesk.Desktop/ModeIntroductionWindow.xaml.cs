using System.Windows;

namespace ClearDesk.Desktop;

public partial class ModeIntroductionWindow : Window
{
    public ModeIntroductionWindow() => InitializeComponent();
    private void Continue_OnClick(object sender, RoutedEventArgs e) => Close();
}
