using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

internal sealed class DockWindow : Window
{
    private readonly Dictionary<string, StackPanel> _cells = [];
    private DockSettings _settings = DockSettings.Initial;
    private DockIcon[]? _icons;
    public DockFrame Frame { get; private set; } = null!;
    public DockIcon[] Icons => _icons ?? [];
    public DockWindow()
    {
        Title = "清桌 · 软件底栏"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = false; ShowInTaskbar = false; ShowActivated = false;
        FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI");
        AutomationProperties.SetName(this, "软件底栏，请在清桌输入需求来打开软件或调整布局");
    }
    public void Render(DockSettings settings, DockFrame frame)
    {
        _settings = settings.Copy(); Frame = frame; Width = frame.Width; Height = frame.Height;
        var dark = settings.Style == "dark";
        Background = new SolidColorBrush(dark ? Color.FromRgb(37, 40, 45) : Color.FromRgb(241, 243, 245));
        Foreground = new SolidColorBrush(dark ? Color.FromRgb(241, 243, 246) : Color.FromRgb(38, 43, 49));
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        _cells.Clear();
        foreach (var item in settings.Items)
        {
            var cell = new StackPanel { Width = frame.IconSize + 20, HorizontalAlignment = HorizontalAlignment.Center };
            _cells.Add(item, cell); row.Children.Add(cell);
        }
        Content = new Border { Margin = new Thickness(4), Padding = new Thickness(8, 5, 8, 5), CornerRadius = new CornerRadius(18), BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(dark ? Color.FromRgb(85, 91, 100) : Color.FromRgb(197, 204, 211)), Child = row };
        RenderIcons();
    }
    public void SetIcons(DockIcon[] icons) { _icons = icons; RenderIcons(); }
    private void RenderIcons()
    {
        foreach (var (item, cell) in _cells)
        {
            cell.Children.Clear();
            var icon = _icons?.FirstOrDefault(icon => icon.Item == item);
            var name = icon?.Name ?? (item == "bilibili" ? "B 站" : item == "cloudmusic" ? "网易云" : AppCatalog.AppName(item));
            FrameworkElement image;
            if (icon?.Image is not null) image = new Image { Source = icon.Image, Width = Frame.IconSize, Height = Frame.IconSize, Stretch = Stretch.Uniform };
            else if (item == "bilibili") image = new Viewbox { Width = Frame.IconSize, Height = Frame.IconSize, Child = new Border { Width = 48, Height = 40, CornerRadius = new CornerRadius(9), BorderBrush = new SolidColorBrush(Color.FromRgb(220, 85, 130)), BorderThickness = new Thickness(3), Child = new TextBlock { Text = "B", FontSize = 27, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(220, 85, 130)), TextAlignment = TextAlignment.Center } } };
            else image = new TextBlock { Text = name[..Math.Min(name.Length, 2)], Width = Frame.IconSize, Height = Frame.IconSize, FontSize = Math.Min(22, Frame.IconSize / 2), FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(0, 8, 0, 0) };
            image.HorizontalAlignment = HorizontalAlignment.Center;
            AutomationProperties.SetName(image, name);
            if (icon?.Available == false) image.Opacity = 0.45;
            cell.Children.Add(image);
            cell.Children.Add(new TextBlock { Text = name, FontSize = 11, Margin = new Thickness(0, 4, 0, 0), TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            cell.Children.Add(new TextBlock { Text = icon is null ? "读取中" : icon.Available ? "" : "未找到", FontSize = 10, Height = 13, TextAlignment = TextAlignment.Center, Opacity = 0.8 });
            AutomationProperties.SetName(cell, name + (icon?.Available == false ? "，没有找到安装位置" : ""));
        }
    }
}

internal sealed class DockHost(DesktopLayer desktop, ScreenArea screen, Func<DockWindow?, ScreenArea[]> occupied, DockIcons icons) : IDockSurface
{
    private readonly CancellationTokenSource _lifetime = new();
    private bool _disposed;
    public DockWindow? Window { get; private set; }
    public Task Ready { get; private set; } = Task.CompletedTask;
    public void Apply(DockSettings settings)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!settings.Enabled) { Window?.Close(); Window = null; return; }
        var frame = DockLayout.Place(settings, screen, occupied(Window));
        if (Window is { } existing) { existing.Render(settings, frame); desktop.Place(existing, frame.X, frame.Y); return; }
        var window = new DockWindow();
        try { window.Render(settings, frame); window.Show(); desktop.Attach(window, frame.X, frame.Y, 4, 18); Window = window; Ready = LoadIconsAsync(window, _lifetime.Token); }
        catch { window.Close(); throw; }
    }
    private async Task LoadIconsAsync(DockWindow window, CancellationToken cancellation)
    {
        try
        {
            var loaded = await icons.LoadAsync(cancellation);
            if (!_disposed && ReferenceEquals(Window, window)) window.SetIcons(loaded);
        }
        catch (OperationCanceledException) { }
        catch (Exception) { if (!_disposed && ReferenceEquals(Window, window)) window.SetIcons(DockSettings.AllowedItems.Select(item => new DockIcon(item, item == "bilibili" ? "B 站" : AppCatalog.AppName(item), item == "bilibili", null)).ToArray()); }
    }
    public void Dispose() { if (_disposed) return; _disposed = true; _lifetime.Cancel(); Window?.Close(); Window = null; _lifetime.Dispose(); }
}
