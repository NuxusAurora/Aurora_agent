using System.Drawing;
using System.Windows;
using System.Windows.Interop;
using Forms = System.Windows.Forms;

namespace ClearDesk.Desktop;

internal sealed class TrayIconHost : IDisposable
{
    private readonly Window _window;
    private readonly Action _exit;
    private readonly Icon _icon;
    private readonly Forms.ContextMenuStrip _menu;
    private readonly Forms.NotifyIcon _notifyIcon;
    private readonly HwndSource _source;
    private bool _disposed;

    internal TrayIconHost(Window window, Action exit)
    {
        _window = window;
        _exit = exit;
        _source = HwndSource.FromHwnd(new WindowInteropHelper(window).Handle)
            ?? throw new InvalidOperationException("Aurora window must be created before its tray icon.");
        _icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath
            ?? throw new InvalidOperationException("Aurora executable path is unavailable."))
            ?? throw new InvalidOperationException("Aurora tray icon could not be loaded.");

        var show = new Forms.ToolStripMenuItem("显示 Aurora");
        show.Click += (_, _) => ShowWindow();
        var quit = new Forms.ToolStripMenuItem("退出");
        quit.Click += (_, _) => ExitApplication();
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
        _source.AddHook(WindowHook);
        _window.Closed += WindowClosed;
    }

    internal bool IsVisible => !_disposed && _notifyIcon.Visible;

    private IntPtr WindowHook(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        // Only the native user close command goes to tray. Explicit WPF Close()
        // remains the shutdown/restart boundary, including request cleanup.
        if (message == 0x0112 && (wParam.ToInt64() & 0xFFF0) == 0xF060 && IsVisible)
        {
            handled = true;
            _window.Hide();
        }
        return IntPtr.Zero;
    }

    private void WindowClosed(object? sender, EventArgs e) => Dispose();

    internal void ExitApplication()
    {
        if (!_disposed) _exit();
    }

    internal void ShowWindow()
    {
        if (_disposed) return;
        _ = _window.Dispatcher.InvokeAsync(() =>
        {
            if (_disposed) return;
            if (!_window.IsVisible) _window.Show();
            if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
            _window.Activate();
        });
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _window.Closed -= WindowClosed;
        _source.RemoveHook(WindowHook);
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _menu.Dispose();
        _icon.Dispose();
    }
}
