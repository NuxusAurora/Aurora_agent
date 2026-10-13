using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows.Automation;
using System.Windows.Media.Imaging;
using Aurora.Tools;

namespace ClearDesk.Desktop;

// Called on a worker thread. Owns only observed UIA identities and local screenshots.
internal sealed partial class NativeDesktopTools(string workspace, int? ownerProcess = null) : IDesktopToolAdapter
{
    private readonly int _ownerProcess = ownerProcess ?? Environment.ProcessId;
    private sealed record Observed(AutomationElement Element, IntPtr Window, int Process, DateTimeOffset Expires, string Name, string WindowName);
    private readonly Dictionary<string, Observed> _observed = new(StringComparer.Ordinal);
    public void Reset() { _observed.Clear(); _frames.Clear(); }
    public Task<string> DescribeAsync(string tool, JsonElement arguments, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if (arguments.TryGetProperty("frame", out var frame))
        { var observedFrame = Frame(frame.GetString()!); return Task.FromResult($"目标窗口：{observedFrame.Title}\n窗口句柄：{observedFrame.Window.ToInt64()}；进程：{observedFrame.Process}\n观测截图：{observedFrame.Path}\n坐标按截图归一化为0至1000。\n"); }
        if (tool is not ("invoke_control" or "set_control_value")) return Task.FromResult("");
        var id = arguments.GetProperty("element").GetString()!;
        if (!_observed.TryGetValue(id, out var observed) || observed.Expires < DateTimeOffset.UtcNow) throw new InvalidOperationException("控件身份已失效，请重新读取窗口。");
        return Task.FromResult($"目标窗口：{observed.WindowName}\n窗口句柄：{observed.Window.ToInt64()}；进程：{observed.Process}\n控件：{observed.Name}\n\n");
    }
    public Task<string> ExecuteAsync(string tool, JsonElement arguments, CancellationToken cancellation) => Task.Run(() =>
    {
        cancellation.ThrowIfCancellationRequested();
        try
        {
            return tool switch
            {
                "list_windows" => Windows(cancellation),
                "inspect_window" => Inspect(new IntPtr(arguments.GetProperty("window").GetInt32()), arguments, cancellation),
                "invoke_control" or "set_control_value" => Control(tool, arguments, cancellation),
                "capture_window" => Capture(new IntPtr(arguments.GetProperty("window").GetInt32()), cancellation),
                "observe_window" or "click_window" or "type_window" or "key_window" or "scroll_window" or "drag_window" or "verify_window" or "verify_visual" => Visual(tool, arguments, cancellation),
                _ => throw new InvalidOperationException("桌面适配器不接受这个工具。")
            };
        }
        catch (Exception error) when (error is ElementNotAvailableException or ElementNotEnabledException or COMException)
        { throw new InvalidOperationException("Windows控件已失效、被禁用或没有开放此自动化能力。", error); }
    }, cancellation);
    internal static string OpenUrl(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") || uri.UserInfo.Length > 0)
            throw new ArgumentException("浏览器只接受无凭据的HTTP/HTTPS地址。");
        using var process = Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        return JsonSerializer.Serialize(new { url = uri.AbsoluteUri, launch_requested = true, page_load_verified = false });
    }
    private string Windows(CancellationToken cancellation)
    {
        var windows = new List<object>(); var budget = 0;
        EnumWindows((handle, _) =>
        {
            if (cancellation.IsCancellationRequested || windows.Count >= 100 || budget >= 11000) return false;
            if (!IsWindowVisible(handle) || GetWindowTextLength(handle) == 0) return true;
            var title = new StringBuilder(257); GetWindowText(handle, title, title.Capacity);
            GetWindowThreadProcessId(handle, out var process);
            if (process == Environment.ProcessId || process == _ownerProcess) return true;
            var item = new { window = handle.ToInt64(), process_id = process, title = title.ToString() };
            budget += JsonSerializer.Serialize(item).Length; windows.Add(item); return true;
        }, IntPtr.Zero);
        cancellation.ThrowIfCancellationRequested();
        return JsonSerializer.Serialize(new { windows, truncated = windows.Count >= 100 || budget >= 11000 });
    }
    private string Inspect(IntPtr handle, JsonElement arguments, CancellationToken cancellation)
    {
        var window = Window(handle); _observed.Clear();
        var depth = arguments.TryGetProperty("max_depth", out var value) ? value.GetInt32() : 5;
        var queue = new Queue<(AutomationElement Element, int Depth)>(); queue.Enqueue((window, 0));
        var elements = new List<object>(); var budget = 0; var truncated = false;
        while (queue.Count > 0)
        {
            cancellation.ThrowIfCancellationRequested();
            if (elements.Count >= 100 || budget > 10000) { truncated = true; break; }
            var current = queue.Dequeue(); var info = current.Element.Current;
            var id = Guid.NewGuid().ToString("N");
            var name = info.Name[..Math.Min(160, info.Name.Length)];
            var invoke = !info.IsPassword && current.Element.TryGetCurrentPattern(InvokePattern.Pattern, out _);
            var set = !info.IsPassword && current.Element.TryGetCurrentPattern(ValuePattern.Pattern, out var pattern) && !((ValuePattern)pattern).Current.IsReadOnly;
            var text = !info.IsPassword && current.Element.TryGetCurrentPattern(ValuePattern.Pattern, out var textPattern) ? ((ValuePattern)textPattern).Current.Value : "";
            _observed[id] = new(current.Element, handle, info.ProcessId, DateTimeOffset.UtcNow.AddMinutes(2), info.Name, window.Current.Name);
            var item = new { element = id, name, automation_id = info.AutomationId[..Math.Min(160, info.AutomationId.Length)],
                type = info.ControlType.ProgrammaticName, depth = current.Depth, enabled = info.IsEnabled, offscreen = info.IsOffscreen,
                invoke, set_value = set, password = info.IsPassword, value = text[..Math.Min(200, text.Length)] };
            elements.Add(item); budget += JsonSerializer.Serialize(item).Length;
            if (current.Depth >= depth) continue;
            var child = TreeWalker.ControlViewWalker.GetFirstChild(current.Element); var count = 0;
            while (child is not null && count++ < 100 && queue.Count < 200)
            { cancellation.ThrowIfCancellationRequested(); queue.Enqueue((child, current.Depth + 1)); child = TreeWalker.ControlViewWalker.GetNextSibling(child); }
            if (child is not null) truncated = true;
        }
        return JsonSerializer.Serialize(new { window = handle.ToInt64(), elements, truncated = truncated || queue.Count > 0, expires_seconds = 120 });
    }
    private string Control(string tool, JsonElement arguments, CancellationToken cancellation)
    {
        var id = arguments.GetProperty("element").GetString()!;
        if (!_observed.Remove(id, out var observed) || observed.Expires < DateTimeOffset.UtcNow)
            throw new InvalidOperationException("控件身份已过期或使用过，请重新读取窗口。");
        var window = Window(observed.Window);
        GetWindowThreadProcessId(observed.Window, out var process);
        var info = observed.Element.Current;
        if (process != observed.Process || info.ProcessId != observed.Process || info.Name != observed.Name ||
            !info.IsEnabled || info.IsOffscreen || info.IsPassword || !BelongsTo(observed.Element, window))
            throw new InvalidOperationException("控件窗口、内容或状态已改变，请重新读取后操作。");
        cancellation.ThrowIfCancellationRequested();
        if (tool == "invoke_control")
        {
            if (!observed.Element.TryGetCurrentPattern(InvokePattern.Pattern, out var pattern)) throw new InvalidOperationException("此控件不支持Invoke。");
            ((InvokePattern)pattern).Invoke();
            return JsonSerializer.Serialize(new { element = id, invoked = true, effect_verified = false, verification_target = "window:" + observed.Window.ToInt64() });
        }
        if (!observed.Element.TryGetCurrentPattern(ValuePattern.Pattern, out var value) || ((ValuePattern)value).Current.IsReadOnly)
            throw new InvalidOperationException("此控件不支持写入Value。");
        var text = arguments.GetProperty("value").GetString()!;
        ((ValuePattern)value).SetValue(text);
        if (((ValuePattern)value).Current.Value != text) throw new IOException("控件输入读回不一致，未报告成功。");
        return JsonSerializer.Serialize(new { element = id, value_set = true, verified = true });
    }
    private static bool BelongsTo(AutomationElement element, AutomationElement window)
    {
        for (var count = 0; element is not null && count < 32; count++)
        {
            if (Automation.Compare(element, window)) return true;
            element = TreeWalker.RawViewWalker.GetParent(element);
        }
        return false;
    }
    private AutomationElement Window(IntPtr handle)
    {
        if (!IsWindow(handle) || !IsWindowVisible(handle) || IsIconic(handle)) throw new InvalidOperationException("窗口不存在、已隐藏或最小化。");
        GetWindowThreadProcessId(handle, out var process);
        if (process == Environment.ProcessId || process == _ownerProcess) throw new InvalidOperationException("桌面工具不操作Aurora自己的确认或配置窗口。");
        return AutomationElement.FromHandle(handle);
    }
    private string Capture(IntPtr handle, CancellationToken cancellation)
    {
        Window(handle);
        if (!GetWindowRect(handle, out var rect)) throw new IOException("无法读取窗口范围。");
        var x = Math.Max(rect.Left, GetSystemMetrics(76)); var y = Math.Max(rect.Top, GetSystemMetrics(77));
        var width = Math.Min(rect.Right, GetSystemMetrics(76) + GetSystemMetrics(78)) - x;
        var height = Math.Min(rect.Bottom, GetSystemMetrics(77) + GetSystemMetrics(79)) - y;
        if (width <= 0 || height <= 0 || (long)width * height > 20_000_000) throw new IOException("截图范围无效或过大。");
        var desktop = GetDC(IntPtr.Zero); var memory = CreateCompatibleDC(desktop); var bitmap = CreateCompatibleBitmap(desktop, width, height);
        IntPtr previous = IntPtr.Zero;
        try
        {
            if (desktop == IntPtr.Zero || memory == IntPtr.Zero || bitmap == IntPtr.Zero) throw new IOException("无法分配截图资源。");
            previous = SelectObject(memory, bitmap); cancellation.ThrowIfCancellationRequested();
            if (!BitBlt(memory, 0, 0, width, height, desktop, x, y, 0x00CC0020 | 0x40000000)) throw new IOException("无法读取屏幕像素。");
            var source = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(bitmap, IntPtr.Zero, System.Windows.Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(source));
            var folder = Path.Combine(workspace, "captures"); NativeToolRuntime.ValidateArtifactPath(workspace, folder); Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, "window-" + Guid.NewGuid().ToString("N") + ".png");
            NativeToolRuntime.ValidateArtifactPath(workspace, path);
            cancellation.ThrowIfCancellationRequested(); using (var file = new FileStream(path, FileMode.CreateNew)) encoder.Save(file);
            return JsonSerializer.Serialize(new { path, width, height, on_screen_pixels = true, model_can_see_image = false });
        }
        finally
        {
            if (previous != IntPtr.Zero) SelectObject(memory, previous);
            if (bitmap != IntPtr.Zero) DeleteObject(bitmap); if (memory != IntPtr.Zero) DeleteDC(memory); if (desktop != IntPtr.Zero) ReleaseDC(IntPtr.Zero, desktop);
        }
    }
    private delegate bool EnumCallback(IntPtr handle, IntPtr parameter);
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumCallback callback, IntPtr parameter);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr handle);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr handle);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr handle);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextLength(IntPtr handle);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr handle, StringBuilder text, int maximum);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr handle, out int process);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr handle, out Rect rect);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr handle);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr handle, IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int width, int height);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr resource);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr target, int x, int y, int width, int height, IntPtr source, int sourceX, int sourceY, int operation);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr resource);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
}
