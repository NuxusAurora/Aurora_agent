using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

internal sealed class DockWindow : Window
{
    internal const uint TransparencyColor = 0x030201;
    private readonly Func<DockIntent, bool> _intent;
    private readonly Dictionary<string, Button> _cells = [];
    private readonly Dictionary<string, Border> _visualCells = [];
    private readonly Dictionary<string, DockHoverMotion> _hoverMotions = [];
    private readonly Func<bool> _animateHover;
    private string? _hovered;
    private DockIcon[]? _icons;
    private Point? _dragStart;
    private bool _dragging;
    public DockFrame Frame { get; private set; } = null!;
    public DockIcon[] Icons => _icons ?? [];
    internal Window InputWindow { get; }
    public DockWindow(Func<DockIntent, bool> intent, Func<bool>? animateHover = null)
    {
        _intent = intent;
        _animateHover = animateHover ?? (() => SystemParameters.ClientAreaAnimation);
        Title = "Aurora · 软件底栏"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = false; ShowInTaskbar = false; ShowActivated = false;
        Background = new SolidColorBrush(Color.FromRgb(1, 2, 3));
        // A color-keyed glyph cannot receive input in its transparent pixels.
        // Keep visual pixels separate from a nonzero-alpha rectangular surface.
        InputWindow = new Window
        {
            Title = Title, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
            AllowsTransparency = false, ShowInTaskbar = false, ShowActivated = false,
            Background = Background, AllowDrop = true
        };
        InputWindow.DragOver += OnDragOver; InputWindow.Drop += OnDrop;
        InputWindow.MouseLeave += (_, _) => SetHovered(null);
        Closed += (_, _) => { ClearHover(); InputWindow.Close(); };
        AutomationProperties.SetName(this, "软件底栏，单击打开，拖入固定，拖出移除");
        AutomationProperties.SetName(InputWindow, "软件底栏，单击打开，拖入固定，拖出移除");
    }
    private static readonly ControlTemplate IconTemplate = (ControlTemplate)XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="Button">
          <Border Background="Black">
            <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsPressed" Value="True"><Setter Property="Opacity" Value="0.65"/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """);
    public void Render(DockSettings settings, DockFrame frame)
    {
        Frame = frame; Width = InputWindow.Width = frame.Width; Height = InputWindow.Height = frame.Height;
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var inputRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        ClearHover(); _cells.Clear(); _visualCells.Clear();
        foreach (var item in settings.Items)
        {
            var button = new Button { Width = frame.IconSize + 20, Height = frame.IconSize + 16, Template = IconTemplate, Cursor = Cursors.Hand, Tag = item, Background = Brushes.Transparent, BorderThickness = new Thickness(0) };
            button.Click += (_, _) => { if (!_dragging) _intent(new(DockIntentKind.Open, item)); };
            button.PreviewMouseLeftButtonDown += (_, eventArgs) => _dragStart = eventArgs.GetPosition(InputWindow);
            button.PreviewMouseMove += (_, eventArgs) => DragItem(button, item, eventArgs);
            button.PreviewMouseLeftButtonUp += (_, _) => _dragStart = null;
            button.MouseEnter += (_, _) => { if (!_dragging) SetHovered(item); };
            button.MouseLeave += (_, _) => { if (_hovered == item) SetHovered(null); };
            var visual = new Border { Width = button.Width, Height = button.Height, Padding = new Thickness(8), Background = Brushes.Transparent };
            visual.SetBinding(OpacityProperty, new Binding(nameof(Opacity)) { Source = button });
            _hoverMotions.Add(item, new DockHoverMotion(visual, _animateHover));
            _cells.Add(item, button); _visualCells.Add(item, visual);
            row.Children.Add(visual); inputRow.Children.Add(button);
        }
        Content = row; InputWindow.Content = inputRow; RenderIcons();
    }
    private void SetHovered(string? item)
    {
        if (_hovered == item) return;
        if (_hovered is { } previous && _hoverMotions.TryGetValue(previous, out var old)) old.SetActive(false);
        _hovered = item;
        if (item is not null && _hoverMotions.TryGetValue(item, out var current)) current.SetActive(true);
    }
    private void ClearHover()
    {
        _hovered = null;
        foreach (var motion in _hoverMotions.Values) motion.Dispose();
        _hoverMotions.Clear();
    }
    public void SetIcons(DockIcon[] icons) { _icons = icons; RenderIcons(); }
    private void RenderIcons()
    {
        foreach (var (item, button) in _cells)
        {
            var icon = _icons?.FirstOrDefault(icon => icon.Item == item);
            var name = icon?.Name ?? (item == "bilibili" ? "B 站" : item == "cloudmusic" ? "网易云" : item.StartsWith("desktop-", StringComparison.Ordinal) ? "桌面入口" : AppCatalog.AppName(item));
            _visualCells[item].Child = new Image { Source = icon?.Image ?? Fallback(item), Width = Frame.IconSize, Height = Frame.IconSize, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Stretch = Stretch.Uniform, Opacity = icon?.Available == false ? 0.45 : 1 };
            AutomationProperties.SetName(button, name);
            AutomationProperties.SetHelpText(button, icon?.Available == false ? "未找到入口，单击查看原因；拖出可移除" : "单击打开；拖动可排序，拖出可移除");
        }
    }
    private static ImageSource Fallback(string item)
    {
        var group = new DrawingGroup();
        using (var draw = group.Open())
        {
            var color = new SolidColorBrush(item == "bilibili" ? Color.FromRgb(220, 85, 130) : item == "cloudmusic" ? Color.FromRgb(210, 62, 65) : Color.FromRgb(115, 130, 145));
            var pen = new Pen(color, 3);
            if (item == "bilibili")
            {
                draw.DrawRoundedRectangle(null, pen, new Rect(5, 10, 38, 29), 7, 7);
                draw.DrawLine(pen, new Point(14, 3), new Point(21, 10)); draw.DrawLine(pen, new Point(34, 3), new Point(27, 10));
                draw.DrawLine(pen, new Point(17, 20), new Point(17, 29)); draw.DrawLine(pen, new Point(31, 20), new Point(31, 29));
            }
            else { draw.DrawRoundedRectangle(null, pen, new Rect(10, 4, 28, 40), 3, 3); draw.DrawLine(pen, new Point(17, 18), new Point(31, 18)); draw.DrawLine(pen, new Point(17, 26), new Point(31, 26)); draw.DrawLine(pen, new Point(17, 34), new Point(27, 34)); }
        }
        group.Freeze(); var image = new DrawingImage(group); image.Freeze(); return image;
    }
    private int DropIndex(Point point)
    {
        var index = 0;
        foreach (var cell in _cells.Values) { var at = cell.TranslatePoint(new Point(cell.ActualWidth / 2, 0), InputWindow); if (point.X < at.X) return index; index++; }
        return index;
    }
    private void OnDragOver(object sender, DragEventArgs args)
    {
        args.Effects = args.Data.GetDataPresent(DockDropData.ItemFormat) ? DragDropEffects.Move : DockDropData.Supports(args.Data) ? DragDropEffects.Copy : DragDropEffects.None;
        args.Handled = true;
    }
    private void OnDrop(object sender, DragEventArgs args)
    {
        args.Effects = AcceptDrop(args.Data, args.GetPosition(InputWindow));
        args.Handled = true;
    }
    internal DragDropEffects AcceptDrop(IDataObject data, Point point)
    {
        try
        {
            var index = DropIndex(point);
            var accepted = data.GetData(DockDropData.ItemFormat) is string item
                ? _intent(new(DockIntentKind.Move, item, Index: index))
                : _intent(new(DockIntentKind.Pin, Targets: DockDropData.Read(data), Index: index));
            return !accepted ? DragDropEffects.None : data.GetDataPresent(DockDropData.ItemFormat) ? DragDropEffects.Move : DragDropEffects.Copy;
        }
        catch (Exception failure) { _intent(new(DockIntentKind.ReportError, Message: failure.Message)); return DragDropEffects.None; }
    }
    internal bool FinishDrag(string item, bool cancelled, bool outside, DragDropEffects effect) => !cancelled && outside && effect == DragDropEffects.None && _intent(new(DockIntentKind.Remove, item));
    private void DragItem(Button button, string item, MouseEventArgs args)
    {
        if (_dragStart is not { } start || _dragging || args.LeftButton != MouseButtonState.Pressed) return;
        var at = args.GetPosition(InputWindow);
        if (Math.Abs(at.X - start.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(at.Y - start.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        _dragStart = null; _dragging = true; SetHovered(null); var outside = false; var cancelled = false;
        void Continue(object? sender, QueryContinueDragEventArgs query)
        {
            if (query.EscapePressed) { cancelled = true; query.Action = DragAction.Cancel; }
            else if ((query.KeyStates & DragDropKeyStates.LeftMouseButton) == 0)
            {
                if (GetCursorPos(out var cursor))
                {
                    var location = InputWindow.PointFromScreen(new Point(cursor.X, cursor.Y));
                    outside = location.X < 0 || location.Y < 0 || location.X > InputWindow.ActualWidth || location.Y > InputWindow.ActualHeight;
                }
                query.Action = DragAction.Drop;
            }
            query.Handled = true;
        }
        button.QueryContinueDrag += Continue;
        try
        {
            button.ReleaseMouseCapture();
            var result = DragDrop.DoDragDrop(button, new DataObject(DockDropData.ItemFormat, item), DragDropEffects.Move);
            FinishDrag(item, cancelled, outside, result);
        }
        catch (Exception failure) { _intent(new(DockIntentKind.ReportError, Message: "拖动没有完成：" + failure.Message)); }
        finally { button.QueryContinueDrag -= Continue; _dragging = false; args.Handled = true; }
    }
    [StructLayout(LayoutKind.Sequential)] private struct NativePoint { public int X, Y; }
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out NativePoint point);
}

internal sealed class DockHost(DesktopLayer desktop, ScreenArea screen, Func<DockWindow?, ScreenArea[]> occupied, DockIcons icons) : IDockSurface
{
    private readonly CancellationTokenSource _lifetime = new();
    private bool _disposed;
    private int _generation;
    private DockInteractions? _interactions;
    public DockWindow? Window { get; private set; }
    public Task Ready { get; private set; } = Task.CompletedTask;
    internal void Bind(DockInteractions interactions) => _interactions = interactions;
    private bool OnIntent(DockIntent intent) => !_disposed && (_interactions?.Handle(intent) ?? false);
    public void Apply(DockSettings settings)
    {
        ObjectDisposedException.ThrowIf(_disposed, this); var generation = ++_generation;
        if (!settings.Enabled) { Window?.Close(); Window = null; return; }
        var frame = DockLayout.Place(settings, screen, occupied(Window));
        if (Window is { } existing) { existing.Render(settings, frame); desktop.Place(existing.InputWindow, frame.X, frame.Y); desktop.Place(existing, frame.X, frame.Y); Ready = LoadIconsAsync(existing, settings.Items, generation, _lifetime.Token); return; }
        var window = new DockWindow(OnIntent);
        try
        {
            window.Render(settings, frame);
            window.InputWindow.Show();
            desktop.Attach(window.InputWindow, frame.X, frame.Y, 0, 0, DockWindow.TransparencyColor, alpha: 1, avoidTaskbar: true);
            window.Show();
            desktop.Attach(window, frame.X, frame.Y, 1, 4, DockWindow.TransparencyColor, mouseThrough: true, avoidTaskbar: true);
            Window = window; Ready = LoadIconsAsync(window, settings.Items, generation, _lifetime.Token);
        }
        catch { window.Close(); throw; }
    }
    private async Task LoadIconsAsync(DockWindow window, string[] items, int generation, CancellationToken cancellation)
    {
        try { var loaded = await icons.LoadAsync([.. items], cancellation); if (!_disposed && generation == _generation && ReferenceEquals(Window, window)) window.SetIcons(loaded); }
        catch (OperationCanceledException) { }
        catch (Exception) { if (!_disposed && generation == _generation && ReferenceEquals(Window, window)) window.SetIcons(items.Select(item => new DockIcon(item, "桌面入口", false, null)).ToArray()); }
    }
    public void Dispose() { if (_disposed) return; _disposed = true; _generation++; _lifetime.Cancel(); Window?.Close(); Window = null; _interactions = null; _lifetime.Dispose(); }
}
