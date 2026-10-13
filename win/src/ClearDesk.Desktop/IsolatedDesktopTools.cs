using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Runtime.InteropServices;
using Aurora.Tools;
using ClearDesk.GatewayProtocol;

namespace ClearDesk.Desktop;

// Aurora's own worker isolates potentially hung third-party UIA providers.
// No CLI model, browser extension, plugin service, or temporary script is used.
internal sealed class IsolatedDesktopTools(string workspace, TimeSpan? deadline = null, Func<string, string>? launchUrl = null) : IDesktopToolAdapter
{
    private Process? _worker;
    private bool _mouseInput, _controlInput;
    private byte _keyInput;
    public bool VisualToolsAvailable => true;
    public async Task<string?> VisualSourceAsync(string frame, CancellationToken cancellation) =>
        await SendAsync("visual_source", "verify_visual", JsonSerializer.SerializeToElement(new { frame, expected = "source", observed = "source" }), cancellation);
    internal int? WorkerId => _worker is { HasExited: false } ? _worker.Id : null;
    public Task<string> DescribeAsync(string tool, JsonElement arguments, CancellationToken cancellation) =>
        tool is "invoke_control" or "set_control_value" || NativeToolCatalog.IsVisual(tool) ? SendAsync("describe", tool, arguments, cancellation) : Task.FromResult("");
    public Task<string> ExecuteAsync(string tool, JsonElement arguments, CancellationToken cancellation) => tool == "open_url"
        ? Task.Run(() =>
        {
            cancellation.ThrowIfCancellationRequested();
            // User applications belong to the main app's launch adapter, not the
            // disposable UIA worker whose process tree is killed at request end.
            return (launchUrl ?? NativeDesktopTools.OpenUrl)(arguments.GetProperty("url").GetString()!);
        }, cancellation)
        : SendAsync("execute", tool, arguments, cancellation);
    private async Task<string> SendAsync(string operation, string tool, JsonElement arguments, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(deadline ?? TimeSpan.FromSeconds(20));
        try
        {
            if (_worker is null || _worker.HasExited)
            {
                Reset();
                var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "Aurora.exe"))
                {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true,
                    StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8
                };
                start.ArgumentList.Add("--native-tools-worker"); start.ArgumentList.Add(workspace); start.ArgumentList.Add(Environment.ProcessId.ToString());
                _worker = Process.Start(start) ?? throw new InvalidOperationException("无法启动Aurora桌面工具进程。");
            }
            AllowSetForegroundWindow(_worker.Id);
            var input = JsonSerializer.Serialize(new { operation, tool, arguments });
            await _worker.StandardInput.WriteLineAsync(input.AsMemory(), timeout.Token); await _worker.StandardInput.FlushAsync(timeout.Token);
            string? output;
            while (true)
            {
                output = await _worker.StandardOutput.ReadLineAsync(timeout.Token);
                if (output is null || output.Length > 131072) break;
                using var notification = JsonDocument.Parse(output);
                if (!notification.RootElement.TryGetProperty("input_lease", out var lease)) break;
                var key = lease.GetProperty("key").GetString()!;
                var keys = new Dictionary<string, byte> { [""] = 0, ["Enter"] = 13, ["Tab"] = 9, ["Escape"] = 27, ["ArrowDown"] = 40, ["ArrowUp"] = 38, ["Home"] = 36, ["End"] = 35, ["PageDown"] = 34, ["PageUp"] = 33, ["Backspace"] = 8, ["Control+A"] = 65 };
                if (!keys.TryGetValue(key, out _keyInput)) throw new InvalidDataException("工具进程返回无效输入租约。");
                _mouseInput = lease.GetProperty("mouse").GetBoolean(); _controlInput = key == "Control+A";
                await _worker.StandardInput.WriteLineAsync("input-ack".AsMemory(), timeout.Token); await _worker.StandardInput.FlushAsync(timeout.Token);
            }
            if (output is null || output.Length > 131072) throw new IOException("桌面工具进程没有返回有效结果。");
            using var json = JsonDocument.Parse(output);
            if (!json.RootElement.GetProperty("success").GetBoolean()) throw new InvalidOperationException(json.RootElement.GetProperty("output").GetString());
            _mouseInput = _controlInput = false; _keyInput = 0;
            return json.RootElement.GetProperty("output").GetString()!;
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        { Reset(); throw new TimeoutException("Windows工具超时，独立工具进程已结束；已发起的外部操作可能保留。"); }
        catch { Reset(); throw; }
    }
    public void Reset()
    {
        var worker = _worker; _worker = null;
        var mouse = _mouseInput; var control = _controlInput; var key = _keyInput;
        _mouseInput = _controlInput = false; _keyInput = 0;
        if (worker is null) return;
        try { if (!worker.HasExited) { worker.Kill(true); worker.WaitForExit(2000); } }
        finally
        {
            // The acknowledged lease is released AFTER termination, so a late down cannot follow it.
            if (mouse) mouse_event(4 | 16, 0, 0, 0, UIntPtr.Zero);
            if (key != 0) keybd_event(key, 0, 2, UIntPtr.Zero);
            if (control) keybd_event(17, 0, 2, UIntPtr.Zero);
            worker.Dispose();
        }
    }
    internal static void Serve(string workspace, int owner)
    {
        // GUI executables receive these explicit inherited pipe handles from the parent.
        using var input = new StreamReader(Console.OpenStandardInput(), Encoding.UTF8);
        using var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
        var tools = new NativeDesktopTools(workspace, owner)
        {
            InputLease = (mouse, key) =>
            {
                output.WriteLine(JsonSerializer.Serialize(new { input_lease = new { mouse, key } }));
                if (input.ReadLine() != "input-ack") throw new IOException("输入租约未确认，未继续输入。");
            }
        }; string? line;
        while ((line = input.ReadLine()) is not null)
        {
            bool success; string result;
            try
            {
                if (line.Length > 100000) throw new InvalidDataException("工具进程参数过长。");
                using var json = JsonDocument.Parse(line);
                var root = json.RootElement; var tool = root.GetProperty("tool").GetString()!; var arguments = root.GetProperty("arguments");
                if (tool == "probe_hang" && Path.GetFileName(workspace) == "worker-timeout-fixture")
                { Directory.CreateDirectory(workspace); File.WriteAllText(Path.Combine(workspace, "entered.txt"), "entered"); Thread.Sleep(60000); }
                NativeToolCatalog.Arguments(new("worker", tool, arguments.GetRawText()));
                result = root.GetProperty("operation").GetString() == "visual_source"
                    ? tools.VisualSourceAsync(arguments.GetProperty("frame").GetString()!, default).GetAwaiter().GetResult() ?? throw new InvalidOperationException("窗口画面已失效。")
                    : root.GetProperty("operation").GetString() == "describe"
                    ? tools.DescribeAsync(tool, arguments, default).GetAwaiter().GetResult()
                    : tools.ExecuteAsync(tool, arguments, default).GetAwaiter().GetResult();
                if (result.Length > 16384) throw new InvalidDataException("工具进程结果超出限制。");
                success = true;
            }
            catch (Exception error)
            {
                result = error is IOException or InvalidDataException or InvalidOperationException or ArgumentException or System.ComponentModel.Win32Exception
                    ? error.Message[..Math.Min(500, error.Message.Length)] : "Windows工具进程未能完成操作。";
                success = false;
            }
            output.WriteLine(JsonSerializer.Serialize(new { success, output = result }));
        }
    }
    [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(int process);
    [DllImport("user32.dll")] private static extern void mouse_event(uint flags, uint x, uint y, uint data, UIntPtr extra);
    [DllImport("user32.dll")] private static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);
}
