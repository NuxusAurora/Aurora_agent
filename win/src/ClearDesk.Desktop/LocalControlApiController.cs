using System.IO;
using Aurora.ControlApi;
namespace ClearDesk.Desktop;

internal sealed class LocalControlApiController(string dataRoot, Func<DesktopApiBackend> create)
{
    private readonly ConversationFile<bool> _enabled = new(Path.Combine(dataRoot, "control-api", "enabled.json"), "本机 API 设置", 1024, _ => true);
    private readonly SemaphoreSlim _gate = new(1);
    private DesktopApiBackend? _backend;
    private ControlApiHost? _host;
    private ApiConnectionLease? _connection;
    private int _shutdown;
    internal bool Enabled => _host is not null;
    internal string Endpoint => _host?.Endpoint ?? "";
    internal string? Token => _host?.Token;
    internal string ConnectionPath => _connection?.Path ?? Path.Combine(dataRoot, "control-api", "connection.json");
    internal string Status { get; private set; } = "已关闭";
    internal event Action? Changed;
    internal async Task StartSavedAsync()
    {
        var enabled = _enabled.Load(false);
        if (_enabled.Warning.Length != 0) { Status = "设置无法读取"; Changed?.Invoke(); return; }
        if (enabled) await SetEnabledAsync(true, false);
    }
    internal async Task SetEnabledAsync(bool enabled, bool persist = true)
    {
        await _gate.WaitAsync();
        try
        {
            if (enabled && Volatile.Read(ref _shutdown) != 0) throw new ApiException("closing", "Aurora 正在退出。", 409);
            if (enabled == Enabled) return;
            Status = enabled ? "正在启用" : "正在关闭"; Changed?.Invoke();
            if (enabled)
            {
                var backend = create(); ControlApiHost? host = null; ApiConnectionLease? connection = null;
                try
                {
                    host = await ControlApiHost.StartAsync(backend, clientVersion: ClientUpdates.CurrentVersion.ToString());
                    if (Volatile.Read(ref _shutdown) != 0) throw new OperationCanceledException("Aurora 正在退出。");
                    connection = ApiConnectionLease.Publish(Path.Combine(dataRoot, "control-api"), host);
                    if (persist && !_enabled.TrySave(true)) throw new IOException("设置保存失败。");
                    _backend = backend; _host = host; _connection = connection; Status = "已启用";
                }
                catch
                {
                    connection?.Dispose();
                    try { if (host is not null) await host.DisposeAsync(); }
                    finally { await backend.DisposeAsync(); Status = "启用失败"; }
                    throw;
                }
            }
            else
            {
                if (persist && !_enabled.TrySave(false)) throw new IOException("设置保存失败。");
                await StopCoreAsync(); Status = "已关闭";
            }
        }
        catch { Status = Enabled ? "操作未完成，API 仍开启" : "操作未完成，API 未开启"; throw; }
        finally { _gate.Release(); Changed?.Invoke(); }
    }
    private async Task StopCoreAsync()
    {
        var host = _host; var backend = _backend; var connection = _connection;
        _host = null; _backend = null; _connection = null; connection?.Dispose();
        try { if (host is not null) await host.DisposeAsync(); }
        finally { if (backend is not null) await backend.DisposeAsync(); }
    }
    internal async Task StopAsync()
    {
        Interlocked.Exchange(ref _shutdown, 1);
        await _gate.WaitAsync();
        try { await StopCoreAsync(); Status = "已关闭"; }
        finally { _gate.Release(); Changed?.Invoke(); }
    }
    internal async Task RotateAsync() { if (Enabled) { await SetEnabledAsync(false, false); await SetEnabledAsync(true, false); } }
    internal void Abort()
    {
        Interlocked.Exchange(ref _shutdown, 1);
        _connection?.Dispose();
        try { _host?.RequestStop(); } catch { /* Process exit still revokes the listening socket. */ }
    }
}
