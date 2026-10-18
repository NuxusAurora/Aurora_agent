using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Input;
using ShapePath = System.Windows.Shapes.Path;

namespace ClearDesk.Desktop;

public partial class ProjectSidebarView : UserControl
{
    private readonly Dictionary<string, (Button Row, TextBlock Title, ShapePath Spinner, RotateTransform Rotation)> _rows = [];
    private readonly HashSet<string> _collapsed = [];
    private readonly List<ProjectFolderMotion> _folderMotions = [];
    private string _structure = "";
    internal event Action? AddProjectRequested;
    internal event Action<string?>? NewChatRequested;
    internal event Action<string>? ChatSelected;
    internal event Action<string, string>? RenameRequested;
    internal Button AvatarButton => Account.AvatarButton;
    internal System.Windows.Controls.Primitives.Popup AccountPopup => Account.AccountPopup;
    internal TextBlock AccountName => Account.AccountName;
    internal Button SettingsButton => Account.SettingsButton;
    public ProjectSidebarView() => InitializeComponent();
    internal void Update(ProjectConversationHub hub)
    {
        var structure = string.Join("|", hub.Store.Projects.Select(project => project.Id + project.Name)) +
            string.Join("|", hub.Store.Chats.Select(chat => chat.Id + chat.Title));
        if (_structure != structure)
        {
            foreach (var row in _rows.Values) row.Rotation.BeginAnimation(RotateTransform.AngleProperty, null);
            foreach (var motion in _folderMotions) motion.Stop();
            _folderMotions.Clear();
            _structure = structure; _rows.Clear(); FolderItems.Children.Clear();
            foreach (var project in hub.Store.Projects)
            {
                var header = new Grid(); header.ColumnDefinitions.Add(new() { Width = new(22) }); header.ColumnDefinitions.Add(new()); header.ColumnDefinitions.Add(new() { Width = new(26) });
                header.Children.Add(new ShapePath { Data = Geometry.Parse("M 1,3 L 6,3 L 8,5 L 17,5 L 17,15 L 1,15 Z"), Stroke = Brushes.LightGray,
                    StrokeThickness = 1.2, Width = 18, Height = 18, VerticalAlignment = VerticalAlignment.Center });
                var label = new TextBlock { Text = project.Name, ToolTip = project.Directory, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
                Grid.SetColumn(label, 1); header.Children.Add(label);
                var add = RowButton("+", "在“" + project.Name + "”中新建对话"); add.Style = (Style)FindResource("SidebarAddButton");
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
                    row.Tag = chat.Id;
                    void EditTitle()
                    {
                        var editor = new TextBox { Text = title.Text, MaxLength = 120, Background = new SolidColorBrush(Color.FromRgb(36, 36, 36)), Foreground = Foreground,
                            BorderBrush = Brushes.Gray, Padding = new(2), FontSize = 12 };
                        System.Windows.Automation.AutomationProperties.SetName(editor, "对话标题");
                        var finished = false;
                        void Finish(bool save, bool restoreFocus = true)
                        {
                            if (finished) return; finished = true; layout.Children.Remove(editor); title.Visibility = Visibility.Visible;
                            if (save && !string.IsNullOrWhiteSpace(editor.Text)) RenameRequested?.Invoke(chat.Id, editor.Text);
                            if (restoreFocus) row.Focus();
                        }
                        editor.KeyDown += (_, e) => { if (e.Key is Key.Enter or Key.Escape) { e.Handled = true; Finish(e.Key == Key.Enter); } };
                        editor.LostKeyboardFocus += (_, _) => Finish(true, false);
                        title.Visibility = Visibility.Collapsed; layout.Children.Add(editor); editor.Focus(); editor.SelectAll();
                    }
                    var menu = new ContextMenu { Background = new SolidColorBrush(Color.FromRgb(41, 41, 41)), Foreground = Foreground }; var rename = new MenuItem { Header = "重命名", InputGestureText = "F2" };
                    rename.Click += (_, _) => Dispatcher.BeginInvoke(EditTitle); menu.Items.Add(rename); row.ContextMenu = menu;
                    row.KeyDown += (_, e) => { if (e.Key == Key.F2) { e.Handled = true; EditTitle(); } };
                    row.Click += (_, _) => ChatSelected?.Invoke(chat.Id); contents.Children.Add(row);
                    _rows.Add(chat.Id, (row, title, spinner, rotation));
                }
                var folder = new Expander { Style = (Style)FindResource("ProjectFolder"), Header = header, Content = contents, IsExpanded = !_collapsed.Contains(project.Id), Foreground = Foreground,
                    HorizontalContentAlignment = HorizontalAlignment.Stretch, Margin = new(2, 3, 0, 0) };
                label.MouseLeftButtonUp += (_, e) => { folder.IsExpanded = !folder.IsExpanded; e.Handled = true; };
                folder.Expanded += (_, _) => _collapsed.Remove(project.Id); folder.Collapsed += (_, _) => _collapsed.Add(project.Id);
                _folderMotions.Add(new ProjectFolderMotion(folder));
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
    internal void CloseMenu() => Account.CloseMenu();
    internal void StopMotion()
    {
        foreach (var motion in _folderMotions) motion.Stop();
        CloseMenu(); foreach (var row in _rows.Values) row.Rotation.BeginAnimation(RotateTransform.AngleProperty, null);
    }
    private void NewChat_OnClick(object sender, RoutedEventArgs e) => NewChatRequested?.Invoke(null);
    private void AddProject_OnClick(object sender, RoutedEventArgs e) => AddProjectRequested?.Invoke();
}
