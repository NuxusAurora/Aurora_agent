using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace ClearDesk.Desktop;

// App owns process handoff. MainWindow only requests these explicit operations.
internal static class ApplicationLifecycle
{
    internal static ProcessStartInfo RestartCommand(string executable, int previousId)
    {
        if (!File.Exists(executable)) throw new FileNotFoundException("找不到 Aurora 程序");
        var start = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(executable)! };
        start.ArgumentList.Add("--app-restart"); start.ArgumentList.Add(previousId.ToString());
        return start;
    }
    internal static void Restart()
    {
        using var process = Process.Start(RestartCommand(Environment.ProcessPath!, Environment.ProcessId)) ?? throw new IOException("无法启动 Aurora");
    }
    internal static async Task InstallAsync(PreparedClientUpdate update, CancellationToken cancellation)
    {
        var target = Environment.ProcessPath ?? throw new IOException("无法确定程序位置");
        if (!string.Equals(Path.GetFileName(target), "Aurora.exe", StringComparison.OrdinalIgnoreCase)) throw new IOException("请从 Aurora.exe 运行更新");
        ClientUpdates.VerifyExecutable(update.Executable, update.Release);
        var plan = Path.Combine(update.DirectoryPath, "install.json");
        File.WriteAllText(plan, JsonSerializer.Serialize(new { target = Path.GetFullPath(target), candidate = update.Executable, sha256 = update.Release.Sha256, previousId = Environment.ProcessId }));
        var script = Path.Combine(update.DirectoryPath, "install.ps1");
        using var resource = typeof(ApplicationLifecycle).Assembly.GetManifestResourceStream("Aurora.ClientUpdateInstaller") ?? throw new IOException("更新安装器缺失");
        using (var output = File.Create(script)) resource.CopyTo(output);
        var powershell = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe");
        var start = new ProcessStartInfo(powershell) { UseShellExecute = false, CreateNoWindow = true };
        foreach (var arg in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", script, "-Plan", plan }) start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new IOException("无法启动更新安装器");
        try
        {
            var ready = Path.Combine(update.DirectoryPath, "ready");
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            deadline.CancelAfter(TimeSpan.FromSeconds(15));
            while (!File.Exists(ready))
            {
                if (process.HasExited) throw new IOException("更新安装器启动失败");
                await Task.Delay(50, deadline.Token);
            }
            cancellation.ThrowIfCancellationRequested();
            update.TransferToInstaller();
        }
        catch
        {
            // The existing process has not been asked to close, so the helper has
            // not reached replacement. Stop only this helper before releasing staging.
            if (!process.HasExited) { process.Kill(); await process.WaitForExitAsync(); }
            throw;
        }
    }
}
