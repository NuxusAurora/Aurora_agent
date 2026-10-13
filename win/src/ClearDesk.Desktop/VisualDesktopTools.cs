using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Automation;
using System.Windows.Media.Imaging;

namespace ClearDesk.Desktop;

internal sealed partial class NativeDesktopTools
{
    private sealed record VisualFrame(IntPtr Window, int Process, Rect Bounds, int X, int Y, int Width, int Height, string Path, string Title, DateTimeOffset Expires);
    private readonly Dictionary<string, VisualFrame> _frames = [];
    internal Action<bool, string>? InputLease { get; set; }
    public bool VisualToolsAvailable => true;
    public Task<string?> VisualSourceAsync(string frame, CancellationToken cancellation)
    { cancellation.ThrowIfCancellationRequested(); return Task.FromResult<string?>(Frame(frame).Path); }
    private VisualFrame Frame(string id)
    {
        if (!_frames.TryGetValue(id, out var frame) || frame.Expires < DateTimeOffset.UtcNow) throw new InvalidOperationException("窗口画面已失效，请重新观测。");
        Window(frame.Window); GetWindowThreadProcessId(frame.Window, out var process);
        if (process != frame.Process || !GetWindowRect(frame.Window, out var bounds) || !bounds.Equals(frame.Bounds)) throw new InvalidOperationException("窗口身份或范围已经改变，请重新观测。");
        return frame;
    }
    private string Visual(string tool, JsonElement args, CancellationToken cancellation)
    {
        if (tool == "observe_window") return Observe(new(args.GetProperty("window").GetInt32()), true, cancellation);
        if (tool == "verify_window")
        {
            var handle = new IntPtr(args.GetProperty("window").GetInt32()); var root = Window(handle);
            var expected = args.GetProperty("expected_text").GetString()!;
            if (string.IsNullOrWhiteSpace(expected)) throw new ArgumentException("验证条件不能为空。");
            var queue = new Queue<AutomationElement>(); queue.Enqueue(root); var budget = 0; var texts = new List<string>();
            while (queue.Count > 0 && budget++ < 200)
            {
                cancellation.ThrowIfCancellationRequested(); var element = queue.Dequeue(); var info = element.Current;
                if (!info.IsPassword)
                {
                    texts.Add(info.Name);
                    if (element.TryGetCurrentPattern(ValuePattern.Pattern, out var value)) texts.Add(((ValuePattern)value).Current.Value);
                }
                var child = TreeWalker.ControlViewWalker.GetFirstChild(element); var count = 0;
                while (child is not null && count++ < 60 && queue.Count < 200) { queue.Enqueue(child); child = TreeWalker.ControlViewWalker.GetNextSibling(child); }
            }
            var evidence = texts.FirstOrDefault(text => text.Contains(expected, StringComparison.Ordinal));
            if (evidence is null) throw new InvalidOperationException("窗口读回未出现预期内容；没有报告成功。");
            return JsonSerializer.Serialize(new { window = handle.ToInt64(), verification_target = "window:" + handle.ToInt64(), verified = true, evidence = evidence[..Math.Min(evidence.Length, 700)] });
        }
        var id = args.GetProperty("frame").GetString()!; var frame = Frame(id);
        if (tool == "verify_visual")
        {
            var expected = args.GetProperty("expected").GetString()!; var observed = args.GetProperty("observed").GetString()!;
            if (string.IsNullOrWhiteSpace(expected) || string.IsNullOrWhiteSpace(observed)) throw new ArgumentException("视觉验证必须说明预期与实测内容。");
            return JsonSerializer.Serialize(new { frame = id, verification_target = "window:" + frame.Window.ToInt64(), verified = true, verification_kind = "model_compared_uploaded_pixels", expected, observed });
        }
        Activate(frame.Window, cancellation);
        Frame(id); // Approval or focus changes must not silently replace the target.
        foreach (var key in new[] { 1, 2, 16, 17, 18, 91, 92 })
            if ((GetAsyncKeyState(key) & 0x8000) != 0) throw new InvalidOperationException("检测到用户仍在按键或拖动，未叠加自动输入。");
        if (tool is "type_window" or "key_window") CheckFocused(frame.Window);
        var point = args.TryGetProperty("x", out var x) ? Point(frame, x.GetInt32(), args.GetProperty("y").GetInt32()) : default;
        if (tool is "click_window" or "scroll_window" or "drag_window")
        {
            CheckPoint(frame, point.X, point.Y, cancellation);
            if (tool == "drag_window")
            { var destination = Point(frame, args.GetProperty("to_x").GetInt32(), args.GetProperty("to_y").GetInt32()); CheckPoint(frame, destination.X, destination.Y, cancellation); }
        }
        _frames.Remove(id); cancellation.ThrowIfCancellationRequested();
        switch (tool)
        {
            case "click_window":
                SetCursorPos(point.X, point.Y); CheckForeground(frame.Window);
                var right = args.TryGetProperty("button", out var button) && button.GetString() == "right";
                var down = right ? 0x0008u : 0x0002u; var up = right ? 0x0010u : 0x0004u;
                InputLease?.Invoke(true, "");
                try { CheckForeground(frame.Window); Mouse(down); cancellation.ThrowIfCancellationRequested(); }
                finally { Mouse(up); InputLease?.Invoke(false, ""); }
                break;
            case "type_window":
                foreach (var character in args.GetProperty("text").GetString()!)
                { cancellation.ThrowIfCancellationRequested(); CheckForeground(frame.Window); KeyInput(0, character, 0x0004); KeyInput(0, character, 0x0004 | 0x0002); }
                break;
            case "key_window":
                var requestedKey = args.GetProperty("key").GetString()!; InputLease?.Invoke(false, requestedKey);
                try { SendKey(frame.Window, requestedKey, cancellation); }
                finally { InputLease?.Invoke(false, ""); }
                break;
            case "scroll_window": SetCursorPos(point.X, point.Y); CheckForeground(frame.Window); Mouse(0x0800, unchecked((uint)(args.GetProperty("notches").GetInt32() * 120))); break;
            case "drag_window":
                var end = Point(frame, args.GetProperty("to_x").GetInt32(), args.GetProperty("to_y").GetInt32());
                SetCursorPos(point.X, point.Y); CheckForeground(frame.Window);
                InputLease?.Invoke(true, "");
                try
                {
                    CheckForeground(frame.Window); Mouse(0x0002);
                    for (var step = 1; step <= 12; step++)
                    { cancellation.ThrowIfCancellationRequested(); CheckForeground(frame.Window); SetCursorPos(point.X + (end.X - point.X) * step / 12, point.Y + (end.Y - point.Y) * step / 12); if (cancellation.WaitHandle.WaitOne(15)) cancellation.ThrowIfCancellationRequested(); }
                }
                finally { Mouse(0x0004); InputLease?.Invoke(false, ""); }
                break;
            default: throw new InvalidOperationException("没有这个视觉输入工具。");
        }
        if (cancellation.WaitHandle.WaitOne(120)) cancellation.ThrowIfCancellationRequested();
        // Observe the effect without moving focus back from a newly opened dialog.
        return Observe(frame.Window, false, cancellation);
    }
    private string Observe(IntPtr handle, bool activate, CancellationToken cancellation)
    {
        var window = Window(handle);
        if (activate) Activate(handle, cancellation);
        if (!GetWindowRect(handle, out var rect)) throw new IOException("无法读取窗口范围。");
        GetWindowThreadProcessId(handle, out var process);
        using var capture = JsonDocument.Parse(Capture(handle, cancellation)); var source = capture.RootElement;
        var path = source.GetProperty("path").GetString()!; var width = source.GetProperty("width").GetInt32(); var height = source.GetProperty("height").GetInt32();
        var id = Guid.NewGuid().ToString("N"); var title = window.Current.Name;
        if (_frames.Count >= 16) _frames.Clear();
        _frames[id] = new(handle, process, rect, Math.Max(rect.Left, GetSystemMetrics(76)), Math.Max(rect.Top, GetSystemMetrics(77)), width, height, path, title, DateTimeOffset.UtcNow.AddMinutes(2));
        return JsonSerializer.Serialize(new { window = handle.ToInt64(), frame = id, path, width, height, coordinates = "normalized_0_1000", on_screen_pixels = true,
            verification_target = "window:" + handle.ToInt64(), model_can_see_image = false });
    }
    private static (int X, int Y) Point(VisualFrame frame, int x, int y) => (frame.X + (frame.Width - 1) * x / 1000, frame.Y + (frame.Height - 1) * y / 1000);
    private void CheckPoint(VisualFrame frame, int x, int y, CancellationToken cancellation)
    {
        var hit = WindowFromPoint(new NativePoint(x, y));
        if (GetAncestor(hit, 2) != frame.Window) throw new InvalidOperationException("目标位置被其他窗口覆盖，未输入。");
        using var captured = JsonDocument.Parse(Capture(frame.Window, cancellation));
        var currentPath = captured.RootElement.GetProperty("path").GetString()!;
        try
        {
            if (!Patch(frame.Path, x - frame.X, y - frame.Y).SequenceEqual(Patch(currentPath, x - frame.X, y - frame.Y)))
                throw new InvalidOperationException("目标附近的像素已经改变，请重新观测后输入。");
        }
        finally { File.Delete(currentPath); }
    }
    private static byte[] Patch(string path, int x, int y)
    {
        using var file = File.OpenRead(path); var image = BitmapFrame.Create(file, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        var converted = new System.Windows.Media.Imaging.FormatConvertedBitmap(image, System.Windows.Media.PixelFormats.Bgra32, null, 0);
        var left = Math.Max(0, x - 9); var top = Math.Max(0, y - 9);
        var width = Math.Min(18, converted.PixelWidth - left); var height = Math.Min(18, converted.PixelHeight - top);
        if (width <= 0 || height <= 0) throw new InvalidOperationException("目标坐标超出画面。");
        var pixels = new byte[width * height * 4]; converted.CopyPixels(new System.Windows.Int32Rect(left, top, width, height), pixels, width * 4, 0);
        return SHA256.HashData(pixels);
    }
    private static void Activate(IntPtr handle, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if (GetForegroundWindow() != handle) SetForegroundWindow(handle);
        for (var count = 0; count < 15 && GetForegroundWindow() != handle; count++)
        { if (cancellation.WaitHandle.WaitOne(20)) cancellation.ThrowIfCancellationRequested(); }
        CheckForeground(handle);
    }
    private static void CheckForeground(IntPtr handle)
    { if (GetForegroundWindow() != handle) throw new InvalidOperationException("未获得目标窗口焦点，未向其他应用输入。"); }
    private static void CheckFocused(IntPtr handle)
    {
        var focused = AutomationElement.FocusedElement;
        GetWindowThreadProcessId(handle, out var process);
        if (focused is null || focused.Current.ProcessId != process || focused.Current.IsPassword)
            throw new InvalidOperationException("目标焦点不可验证或为密码控件，未输入。");
    }
    private static void SendKey(IntPtr handle, string key, CancellationToken cancellation)
    {
        var keys = new Dictionary<string, ushort> { ["Enter"] = 13, ["Tab"] = 9, ["Escape"] = 27, ["ArrowDown"] = 40, ["ArrowUp"] = 38, ["Home"] = 36, ["End"] = 35, ["PageDown"] = 34, ["PageUp"] = 33, ["Backspace"] = 8, ["Control+A"] = 65 };
        if (!keys.TryGetValue(key, out var code)) throw new ArgumentException("没有这个按键。");
        cancellation.ThrowIfCancellationRequested(); CheckForeground(handle);
        var control = key == "Control+A";
        try { if (control) KeyInput(17, 0, 0); KeyInput(code, 0, 0); }
        finally { KeyInput(code, 0, 2); if (control) KeyInput(17, 0, 2); }
    }
    [StructLayout(LayoutKind.Sequential)] private readonly struct NativePoint(int x, int y) { public readonly int X = x; public readonly int Y = y; }
    [StructLayout(LayoutKind.Sequential)] private struct Input { public uint Type; public InputData Data; }
    [StructLayout(LayoutKind.Explicit)] private struct InputData { [FieldOffset(0)] public MouseInput Mouse; [FieldOffset(0)] public KeyboardInput Keyboard; }
    [StructLayout(LayoutKind.Sequential)] private struct MouseInput { public int X, Y; public uint MouseData, Flags, Time; public UIntPtr Extra; }
    [StructLayout(LayoutKind.Sequential)] private struct KeyboardInput { public ushort VirtualKey, Scan; public uint Flags, Time; public UIntPtr Extra; }
    private static void Mouse(uint flags, uint data = 0) => Send(new Input { Type = 0, Data = new InputData { Mouse = new MouseInput { Flags = flags, MouseData = data } } });
    private static void KeyInput(ushort key, ushort scan, uint flags) => Send(new Input { Type = 1, Data = new InputData { Keyboard = new KeyboardInput { VirtualKey = key, Scan = scan, Flags = flags } } });
    private static void Send(Input input) { if (SendInput(1, [input], Marshal.SizeOf<Input>()) != 1) throw new IOException("Windows未接受输入；不尝试提权或换目标。"); }
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr handle);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(NativePoint point);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr handle, uint flags);
    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
}
