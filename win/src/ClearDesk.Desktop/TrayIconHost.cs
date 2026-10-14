using System.Drawing;
using System.Windows;
using Forms = System.Windows.Forms;

namespace ClearDesk.Desktop;

internal sealed class TrayIconHost : IDisposable
{
    private readonly Window _window;
    private readonly Action _exit;
    private readonly Icon _icon;
    private readonly Forms.ContextMenuStrip _menu;
    private readonly Forms.NotifyIcon _notifyIcon;
    private bool _disposed;

    internal TrayIconHost(Window window, Action exit)
    {
        _window = window;
        _exit = exit;
        _icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath
            ?? throw new InvalidOperationException("Aurora executable path is unavailable."))
            ?? throw new InvalidOperationException("Aurora tray icon could not be loaded.");

        var show = new Forms.ToolStripMenuItem("显示 Aurora");
        show.Click += (_, _) => ShowWindow();
        var quit = new Forms.ToolStripMenuItem("退出");
        quit.Click += (_, _) => _exit();
        _menu = new Forms.ContextMenuStrip();
        _menu.Items.Add(show);
        _menu.Items.Add(new Forms.ToolStripSeparator());
        _menu.Items.Add(quit);

        _notifyIcon = new Forms.NotifyIcon
        {
            Text = "Aurora",
            Icon = _icon,
            ContextMenuStrip = _menu,
            Visible = true
        };
        _notifyIcon.DoubleClick += (_, _) => ShowWindow();
    }

    internal bool IsVisible => !_disposed && _notifyIcon.Visible;

    internal void ShowWindow()
    {
        if (_disposed) return;
        _ = _window.Dispatcher.InvokeAsync(() =>
        {
            if (!_window.IsVisible) _window.Show();
            if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
            _window.Activate();
        });
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _menu.Dispose();
        _icon.Dispose();
    }
}
