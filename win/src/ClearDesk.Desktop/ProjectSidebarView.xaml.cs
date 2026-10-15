using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using ShapePath = System.Windows.Shapes.Path;

namespace ClearDesk.Desktop;

public partial class ProjectSidebarView : UserControl
{
    private readonly Dictionary<string, (Button Row, TextBlock Title, ShapePath Spinner, RotateTransform Rotation)> _rows = [];
    private readonly HashSet<string> _collapsed = [];
    private string _structure = "";
    internal event Action? AddProjectRequested;
    internal event Action<string?>? NewChatRequested;
    internal event Action<string>? ChatSelected;
    internal event Action? AccountOpened;
    internal event Action? SettingsRequested;
    internal event Action? QuotaRequested;
    internal event Action? AccountActionRequested;
    public ProjectSidebarView() => InitializeComponent();
    internal void Update(ProjectConversationHub hub)
    {
        var structure = string.Join("|", hub.Store.Projects.Select(project => project.Id + project.Name)) +
            string.Join("|", hub.Store.Chats.Select(chat => chat.Id + chat.Title));
        if (_structure != structure)
        {
            foreach (var row in _rows.Values) row.Rotation.BeginAnimation(RotateTransform.AngleProperty, null);
            _structure = structure; _rows.Clear(); FolderItems.Children.Clear();
            foreach (var project in hub.Store.Projects)
            {
                var header = new Grid(); header.ColumnDefinitions.Add(new() { Width = new(22) }); header.ColumnDefinitions.Add(new()); header.ColumnDefinitions.Add(new() { Width = new(26) });
                header.Children.Add(new ShapePath { Data = Geometry.Parse("M 1,3 L 6,3 L 8,5 L 17,5 L 17,15 L 1,15 Z"), Stroke = Brushes.LightGray,
                    StrokeThickness = 1.2, Width = 18, Height = 18, VerticalAlignment = VerticalAlignment.Center });
                var label = new TextBlock { Text = project.Name, ToolTip = project.Directory, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
                Grid.SetColumn(label, 1); header.Children.Add(label);
                var add = RowButton("+", "在“" + project.Name + "”中新建对话"); add.Padding = new(0); add.FontSize = 17;
                Grid.SetColumn(add, 2); add.Click += (_, e) => { e.Handled = true; NewChatRequested?.Invoke(project.Id); }; header.Children.Add(add);
                var contents = new StackPanel { Margin = new(12, 2, 0, 8) };
                foreach (var chat in hub.Store.Chats.Where(chat => chat.ProjectId == project.Id))
                {
                    var row = RowButton(null, chat.Title); row.Height = 34;
                    var layout = new Grid(); layout.ColumnDefinitions.Add(new()); layout.ColumnDefinitions.Add(new() { Width = new(18) });
                    var title = new TextBlock { Text = chat.Title, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
                    var rotation = new RotateTransform();
                    var spinner = new ShapePath { Data = Geometry.Parse("M 8,1 A 7,7 0 1 1 1,8"), Stroke = Brushes.LightGray, StrokeThickness = 1.5,
                        Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Center, RenderTransformOrigin = new(.5, .5), RenderTransform = rotation, Visibility = Visibility.Collapsed };
                    Grid.SetColumn(spinner, 1); layout.Children.Add(title); layout.Children.Add(spinner); row.Content = layout;
                    row.Click += (_, _) => ChatSelected?.Invoke(chat.Id); contents.Children.Add(row);
                    _rows.Add(chat.Id, (row, title, spinner, rotation));
                }
                var folder = new Expander { Style = (Style)FindResource("ProjectFolder"), Header = header, Content = contents, IsExpanded = !_collapsed.Contains(project.Id), Foreground = Foreground,
                    HorizontalContentAlignment = HorizontalAlignment.Stretch, Margin = new(2, 3, 0, 0) };
                label.MouseLeftButtonUp += (_, e) => { folder.IsExpanded = !folder.IsExpanded; e.Handled = true; };
                folder.Expanded += (_, _) => _collapsed.Remove(project.Id); folder.Collapsed += (_, _) => _collapsed.Add(project.Id);
                FolderItems.Children.Add(folder);
            }
        }
        foreach (var entry in _rows)
        {
            var (row, _, spinner, rotation) = entry.Value;
            row.Background = entry.Key == hub.Store.SelectedChat ? new SolidColorBrush(Color.FromRgb(45, 45, 45)) : Brushes.Transparent;
            var running = hub.IsRunning(entry.Key);
            if ((spinner.Visibility == Visibility.Visible) == running) continue;
            rotation.BeginAnimation(RotateTransform.AngleProperty, null);
            spinner.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
            System.Windows.Automation.AutomationProperties.SetHelpText(row, running ? "正在运行" : "");
            if (running && SystemParameters.ClientAreaAnimation)
                rotation.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1)) { RepeatBehavior = RepeatBehavior.Forever });
        }
    }
    private Button RowButton(object? content, string label)
    {
        var button = new Button { Content = content, Style = (Style)FindResource("SidebarRow") };
        System.Windows.Automation.AutomationProperties.SetName(button, label); return button;
    }
    internal void UpdateAccount(string name, string identity, string quota, bool loggedIn, bool canChange)
    {
        AccountName.Text = name; AccountIdentity.Text = identity; QuotaText.Text = quota;
        AvatarLetters.Text = string.Concat(name.EnumerateRunes().Take(2).Select(rune => rune.ToString())).ToUpperInvariant();
        AccountAction.Content = loggedIn ? "退出登录" : "登录"; AccountAction.IsEnabled = canChange;
    }
    internal void CloseMenu() => AccountPopup.IsOpen = false;
    internal void StopMotion()
    {
        CloseMenu(); foreach (var row in _rows.Values) row.Rotation.BeginAnimation(RotateTransform.AngleProperty, null);
    }
    private void Avatar_OnClick(object sender, RoutedEventArgs e) { AccountOpened?.Invoke(); AccountPopup.IsOpen = !AccountPopup.IsOpen; }
    private void NewChat_OnClick(object sender, RoutedEventArgs e) => NewChatRequested?.Invoke(null);
    private void AddProject_OnClick(object sender, RoutedEventArgs e) => AddProjectRequested?.Invoke();
    private void Settings_OnClick(object sender, RoutedEventArgs e) { CloseMenu(); SettingsRequested?.Invoke(); }
    private void Quota_OnClick(object sender, RoutedEventArgs e) => QuotaRequested?.Invoke();
    private void Account_OnClick(object sender, RoutedEventArgs e) { CloseMenu(); AccountActionRequested?.Invoke(); }
}
