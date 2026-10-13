using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Input;

namespace ClearDesk.Desktop;

// Explicit acceptance mode only. All keyboard text is sent only after confirming
// that the clicked HWND and native keyboard focus belong to our own input panel.
internal static class DesktopProbe
{
    [StructLayout(LayoutKind.Sequential)] private struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct KeyInput { public ushort Key, Scan; public uint Flags, Time; public IntPtr Extra; }
    [StructLayout(LayoutKind.Sequential)] private struct MouseInput { public int X, Y; public uint Data, Flags, Time; public IntPtr Extra; }
    [StructLayout(LayoutKind.Explicit, Size = 40)] private struct Input
    { [FieldOffset(0)] public uint Type; [FieldOffset(8)] public KeyInput Key; [FieldOffset(8)] public MouseInput Mouse; }
    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")] private static extern IntPtr GetFocus();
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    private static Input Key(ushort key, uint flags = 0, ushort scan = 0) => new() { Type = 1, Key = new() { Key = key, Flags = flags, Scan = scan } };
    private static void Send(params Input[] inputs)
    { if (SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>()) != inputs.Length) throw new InvalidOperationException("系统没有接受验证输入。"); }
    private static void WinD() => Send(Key(0x5B), Key(0x44), Key(0x44, 2), Key(0x5B, 2));
    public static async Task<object> VerifyAsync(MainWindow main, IReadOnlyCollection<WidgetWindow> widgets)
    {
        var work = SystemParameters.WorkArea;
        var canary = new Window { Title = "Aurora验收窗口", Width = 230, Height = 130, Left = work.Left + work.Width / 2, Top = work.Top + 40, Content = "正在验证 Win+D", ShowInTaskbar = true };
        var toggled = false;
        GetCursorPos(out var cursor);
        try
        {
            canary.Show(); canary.Activate();
            await Task.Delay(400);
            WinD(); toggled = true;
            await Task.Delay(800);
            if (canary.WindowState != WindowState.Minimized) throw new InvalidOperationException("Win+D 未使普通验收窗口最小化。");
            var all = widgets.Cast<Window>().Append(main).ToArray();
            var embedded = all.Select(DesktopLayer.Verify).ToArray();
            foreach (var window in all)
            {
                var center = window.PointToScreen(new System.Windows.Point(window.ActualWidth / 2, window.ActualHeight / 2));
                if (WindowFromPoint(new Point { X = (int)center.X, Y = (int)center.Y }) != new WindowInteropHelper(window).Handle)
                    throw new InvalidOperationException("Win+D 后有组件未实际显示在桌面上：" + window.Title);
            }
            var inputPoint = main.Request.PointToScreen(new System.Windows.Point(main.Request.ActualWidth / 2, main.Request.ActualHeight / 2));
            var inputHandle = new WindowInteropHelper(main).Handle;
            var input = new Point { X = (int)inputPoint.X, Y = (int)inputPoint.Y };
            if (WindowFromPoint(input) != inputHandle) throw new InvalidOperationException("桌面对话输入框被遮挡。");
            SetCursorPos(input.X, input.Y);
            Send(new Input { Type = 0, Mouse = new() { Flags = 2 } }, new Input { Type = 0, Mouse = new() { Flags = 4 } });
            await Task.Delay(150);
            if (GetFocus() != inputHandle || Keyboard.FocusedElement != main.Request) throw new InvalidOperationException("嵌入后的输入框未获得键盘焦点。");
            Send(Key(0, 4, 'x'), Key(0, 6, 'x'));
            for (var wait = 0; wait < 20 && main.Request.Text != "x"; wait++) await Task.Delay(50);
            if (main.Request.Text != "x") throw new InvalidOperationException($"嵌入后的输入框未接受真实键盘输入。text={main.Request.Text}, focus={GetFocus()}, foreground={GetForegroundWindow()}, target={inputHandle}");
            main.Request.Clear();
            WinD(); toggled = false;
            await Task.Delay(400);
            if (canary.WindowState != WindowState.Normal) throw new InvalidOperationException("再次 Win+D 未恢复普通验收窗口。");
            return new { passed = true, real_win_d = true, normal_window_minimized = true, normal_window_restored = true, desktop_point_hits = true, native_text_input = true, embedded };
        }
        finally
        {
            if (toggled) { WinD(); await Task.Delay(400); }
            canary.Close(); SetCursorPos(cursor.X, cursor.Y);
        }
    }
}
