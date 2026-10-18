using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace Aurora.Tools;

internal sealed class ShellCommandException(string output) : IOException("命令未成功完成，请先观测实际结果再修正。")
{ public string Output { get; } = output; }

internal static class ShellTool
{
    internal static async Task<string> RunAsync(string directory, JsonElement arguments, CancellationToken cancellation, string? standardInput = null)
    {
        if (!OperatingSystem.IsWindows()) throw new InvalidOperationException("此版本终端工具仅支持Windows PowerShell。");
        if (!Directory.Exists(directory)) throw new DirectoryNotFoundException("终端工作目录不存在。");
        var seconds = arguments.TryGetProperty("timeout_seconds", out var duration) ? duration.GetInt32() : 60;
        var script = "$ErrorActionPreference = 'Stop'; [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false); $OutputEncoding = [Console]::OutputEncoding;\n" + arguments.GetProperty("script").GetString();
        var start = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe"))
        {
            WorkingDirectory = directory, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var argument in new[] { "-NoLogo", "-NoProfile", "-NonInteractive", "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes(script)) }) start.ArgumentList.Add(argument);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation); timeout.CancelAfter(TimeSpan.FromSeconds(seconds));
        using var process = new Process { StartInfo = start };
        using var job = new ShellJob();
        if (!process.Start()) throw new InvalidOperationException("无法启动PowerShell。");
        try
        {
            job.Attach(process);
            var stdout = DrainAsync(process.StandardOutput, CancellationToken.None);
            var stderr = DrainAsync(process.StandardError, CancellationToken.None);
            if (standardInput is not null) await process.StandardInput.WriteAsync(standardInput.AsMemory(), timeout.Token);
            process.StandardInput.Close();
            var timedOut = false;
            try { await process.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
            {
                timedOut = true; job.Dispose();
                if (!process.HasExited) process.Kill(true);
                await process.WaitForExitAsync(CancellationToken.None);
            }
            job.Dispose(); // Close descendants' inherited pipes before draining to EOF.
            var output = await stdout; var error = await stderr;
            cancellation.ThrowIfCancellationRequested();
            var payload = Result(timedOut ? null : process.ExitCode, timedOut, output, error);
            if (timedOut || process.ExitCode != 0) throw new ShellCommandException(payload);
            return payload;
        }
        finally
        {
            job.Dispose();
            if (!process.HasExited) { process.Kill(true); await process.WaitForExitAsync(CancellationToken.None); }
        }
    }
    private static string Result(int? exitCode, bool timedOut, (string Text, bool Truncated) output, (string Text, bool Truncated) error)
    {
        var maximum = 6000;
        static string Clip(string value, int maximum) => value.Length <= maximum ? value :
            value[..(maximum / 2)] + "\n…[中间输出已省略]…\n" + value[^(maximum / 2)..];
        var options = new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        while (true)
        {
            var payload = JsonSerializer.Serialize(new { exit_code = exitCode, timed_out = timedOut, stdout = Clip(output.Text, maximum), stderr = Clip(error.Text, maximum),
                truncated = output.Truncated || error.Truncated || output.Text.Length > maximum || error.Text.Length > maximum,
                effects_may_remain = timedOut || exitCode != 0 }, options);
            if (payload.Length <= 16000) return payload;
            maximum = Math.Max(64, maximum * 3 / 4);
        }
    }
    private static async Task<(string Text, bool Truncated)> DrainAsync(StreamReader reader, CancellationToken cancellation)
    {
        var head = new StringBuilder(); var tail = new StringBuilder(); var buffer = new char[1024]; var truncated = false; int count;
        while ((count = await reader.ReadAsync(buffer.AsMemory(), cancellation)) > 0)
        {
            var first = Math.Min(Math.Max(0, 3000 - head.Length), count);
            head.Append(buffer, 0, first); tail.Append(buffer, first, count - first);
            if (tail.Length > 3000) { tail.Remove(0, tail.Length - 3000); truncated = true; }
        }
        return (head + (truncated ? "\n…[中间输出已省略]…\n" : "") + tail, truncated);
    }
}
