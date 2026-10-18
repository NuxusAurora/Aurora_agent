using System.Text.Json;
using ClearDesk.GatewayProtocol;

namespace Aurora.Tools;

// Unassessed still requires a manual decision; it does not mean safe.
public enum ToolRiskLevel { Severe, Unassessed }

internal readonly record struct ToolRiskAssessment(string Message, ToolRiskLevel Level = ToolRiskLevel.Severe);

public sealed record ToolApproval(string UserRequest, string Tool, string Details, string Risk = "", string? Context = null)
{
    public ToolRiskLevel RiskLevel { get; init; } = ToolRiskLevel.Severe;
}

public sealed record ImageInformation(int Width, int Height, string Format);
// The platform owns actual decoding and OS wallpaper changes; tools own file/network policy.
public interface IWallpaperAdapter
{
    ImageInformation Inspect(string path);
    ToolImage Preview(string path);
    string Analyze(string path, string position);
    Task<string> SetAsync(string path, string position, CancellationToken cancellation);
}

// Caller owns the desktop adapter. No WPF or provider model crosses this boundary.
public interface IDesktopToolAdapter
{
    bool VisualToolsAvailable => false;
    Task<string?> VisualSourceAsync(string frame, CancellationToken cancellation) => Task.FromResult<string?>(null);
    Task<string> DescribeAsync(string tool, JsonElement arguments, CancellationToken cancellation) => Task.FromResult("");
    void Reset() { }
    Task<string> ExecuteAsync(string tool, JsonElement arguments, CancellationToken cancellation);
}

// Browser instances and profiles belong to the composition layer, not the runtime.
public interface IBrowserToolAdapter : IDesktopToolAdapter { }
