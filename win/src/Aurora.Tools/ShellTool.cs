using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace Aurora.Tools;

internal static class ShellTool
{
    internal static async Task<string> RunAsync(string directory, JsonElement arguments, CancellationToken cancellation)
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
            job.Attach(process); process.StandardInput.Close();
            var stdout = DrainAsync(process.StandardOutput, timeout.Token);
            var stderr = DrainAsync(process.StandardError, timeout.Token);
            await process.WaitForExitAsync(timeout.Token);
            var output = await stdout; var error = await stderr;
            timeout.Token.ThrowIfCancellationRequested();
            if (process.ExitCode != 0) throw new IOException($"PowerShell退出码{process.ExitCode}。stdout：{output.Text}；stderr：{error.Text}");
            return JsonSerializer.Serialize(new { exit_code = process.ExitCode, stdout = output.Text, stderr = error.Text, truncated = output.Truncated || error.Truncated });
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        { throw new TimeoutException("PowerShell超时，进程树已停止；已完成的外部操作可能保留。"); }
        finally
        {
            job.Dispose();
            if (!process.HasExited) { process.Kill(true); await process.WaitForExitAsync(CancellationToken.None); }
        }
    }
    private static async Task<(string Text, bool Truncated)> DrainAsync(StreamReader reader, CancellationToken cancellation)
    {
        var builder = new StringBuilder(); var buffer = new char[1024]; var truncated = false; int count;
        while ((count = await reader.ReadAsync(buffer.AsMemory(), cancellation)) > 0)
        {
            var available = Math.Max(0, 2000 - builder.Length);
            builder.Append(buffer, 0, Math.Min(available, count)); truncated |= count > available;
        }
        return (builder.ToString(), truncated);
    }
}
