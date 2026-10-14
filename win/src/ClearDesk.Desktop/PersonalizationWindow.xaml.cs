using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ClearDesk.Desktop;

public partial class PersonalizationWindow : Window
{
    private readonly Action<string?, string> _save;
    private readonly string? _login;
    private string _color;
    internal PersonalizationWindow(string? login, Personalization current, Action<string?, string> save)
    {
        InitializeComponent(); _login = login; _save = save; _color = current.Color;
        LoginLabel.Text = login is null ? "API key" : "登录名 · " + login;
        Nickname.Text = current.Nickname ?? login ?? "";
        foreach (var (name, color) in PersonalizationPreferences.Palette)
        {
            var choice = new RadioButton { Tag = color, ToolTip = name, GroupName = "ThemeColor", IsChecked = color == _color,
                Content = new Border { Width = 24, Height = 24, CornerRadius = new(12), Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)) },
                VerticalContentAlignment = VerticalAlignment.Center };
            System.Windows.Automation.AutomationProperties.SetName(choice, name + "色");
            choice.Checked += (_, _) => _color = color; Colors.Children.Add(choice);
        }
    }
    private void Reset_OnClick(object sender, RoutedEventArgs e)
    {
        Nickname.Text = _login ?? "";
        ((RadioButton)Colors.Children[0]).IsChecked = true;
    }
    private void Save_OnClick(object sender, RoutedEventArgs e)
    {
        try { _save(Nickname.Text, _color); DialogResult = true; }
        catch (Exception error) { Notice.Text = error.Message; }
    }
}
