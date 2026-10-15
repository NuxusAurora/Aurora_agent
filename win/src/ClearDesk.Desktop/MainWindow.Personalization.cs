using System.Windows;
using System.Windows.Media;

namespace ClearDesk.Desktop;

public partial class MainWindow
{
    public static readonly DependencyProperty UserDisplayNameProperty = DependencyProperty.Register(nameof(UserDisplayName), typeof(string), typeof(MainWindow), new PropertyMetadata("用户"));
    public static readonly DependencyProperty UserBubbleBrushProperty = DependencyProperty.Register(nameof(UserBubbleBrush), typeof(Brush), typeof(MainWindow), new PropertyMetadata(Brushes.White));
    public static readonly DependencyProperty UserBubbleInkProperty = DependencyProperty.Register(nameof(UserBubbleInk), typeof(Brush), typeof(MainWindow), new PropertyMetadata(Brushes.Black));
    public string UserDisplayName { get => (string)GetValue(UserDisplayNameProperty); private set => SetValue(UserDisplayNameProperty, value); }
    public Brush UserBubbleBrush { get => (Brush)GetValue(UserBubbleBrushProperty); private set => SetValue(UserBubbleBrushProperty, value); }
    public Brush UserBubbleInk { get => (Brush)GetValue(UserBubbleInkProperty); private set => SetValue(UserBubbleInkProperty, value); }
    private PersonalizationPreferences? _personalization;
    private string? _loginName;
    private PersonalizationWindow? _personalizationWindow;
    internal void BindPersonalization(PersonalizationPreferences preferences, string? login)
    {
        _personalization = preferences; ApplyPersonalization(login);
        RefreshMoreFunctions();
        Closed += (_, _) => { _personalizationWindow?.Close(); _personalizationWindow = null; _personalization = null; };
        if (preferences.Warning.Length > 0) ShowExternalError(preferences.Warning);
    }
    private void ApplyPersonalization(string? login)
    {
        _loginName = login;
        if (_personalization is null) return;
        UserDisplayName = _personalization.NameFor(login);
        var color = (Color)ColorConverter.ConvertFromString(_personalization.For(login).Color);
        var brush = new SolidColorBrush(color); brush.Freeze();
        Resources["AgentAccent"] = brush; UserBubbleBrush = brush;
        UserBubbleInk = _personalization.For(login).Color == "#F0F2F5" ? Brushes.Black : Brushes.White;
    }
    private void Personalization_OnClick(object sender, RoutedEventArgs e)
    {
        if (_personalization is null || IsBusy || AnyRequestRunning || _messageClosed) return;
        if (_personalizationWindow is not null) { _personalizationWindow.Activate(); return; }
        var login = _loginName;
        var dialog = new PersonalizationWindow(login, _personalization.For(login), (nickname, color) =>
        {
            if (IsBusy || AnyRequestRunning || _messageClosed || _loginName != login) throw new InvalidOperationException("当前连接或任务已变化，请重新打开个性化。");
            _personalization.Save(login, nickname, color); ApplyPersonalization(login);
        }) { Owner = this };
        _personalizationWindow = dialog;
        try { dialog.ShowDialog(); }
        finally { _personalizationWindow = null; }
    }
}
