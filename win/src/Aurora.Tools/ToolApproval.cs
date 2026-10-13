using System.Text.Json;

namespace Aurora.Tools;

public sealed record ToolApproval(string UserRequest, string Tool, string Details);

// Caller owns the desktop adapter. No WPF or provider model crosses this boundary.
public interface IDesktopToolAdapter
{
    Task<string> DescribeAsync(string tool, JsonElement arguments, CancellationToken cancellation) => Task.FromResult("");
    void Reset() { }
    Task<string> ExecuteAsync(string tool, JsonElement arguments, CancellationToken cancellation);
}
