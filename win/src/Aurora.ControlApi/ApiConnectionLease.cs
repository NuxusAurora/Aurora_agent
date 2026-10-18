using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;

namespace Aurora.ControlApi;

// This file is deliberately separate from model/account credentials. The
// caller must place it under the application's protected data root.
public sealed class ApiConnectionLease : IDisposable
{
    private readonly FileStream _lease;
    private readonly string _instance;
    public string Path { get; }
    private ApiConnectionLease(string path, string instance, FileStream lease)
    { Path = path; _instance = instance; _lease = lease; }
    public static ApiConnectionLease Publish(string directory, ControlApiHost host)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Windows only.");
        directory = System.IO.Path.GetFullPath(directory);
        Directory.CreateDirectory(directory);
        if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0) throw new IOException("API 连接目录不能是链接。");
        var user = WindowsIdentity.GetCurrent().User ?? throw new UnauthorizedAccessException();
        var acl = new DirectorySecurity(); acl.SetAccessRuleProtection(true, false); acl.SetOwner(user);
        foreach (var sid in new[] { user, new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null) })
            acl.AddAccessRule(new(sid, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        new DirectoryInfo(directory).SetAccessControl(acl);
        var lease = File.Open(System.IO.Path.Combine(directory, "instance.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        var path = System.IO.Path.Combine(directory, "connection.json");
        var temporary = System.IO.Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            var data = ApiJson.Element(new { version = 1, endpoint = host.Endpoint, token = host.Token, instance_id = host.InstanceId, pid = Environment.ProcessId });
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { var bytes = Encoding.UTF8.GetBytes(data.GetRawText()); stream.Write(bytes); stream.Flush(true); }
            File.Move(temporary, path, true);
            return new(path, host.InstanceId, lease);
        }
        catch { lease.Dispose(); if (File.Exists(temporary)) File.Delete(temporary); throw; }
    }
    public void Dispose()
    {
        try
        {
            if (File.Exists(Path) && new FileInfo(Path).Length < 8192)
            {
                using var document = JsonDocument.Parse(File.ReadAllText(Path));
                if (document.RootElement.ValueKind == JsonValueKind.Object &&
                    document.RootElement.TryGetProperty("instance_id", out var id) && id.ValueKind == JsonValueKind.String &&
                    id.GetString() == _instance) File.Delete(Path);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { }
        finally { _lease.Dispose(); }
    }
}
