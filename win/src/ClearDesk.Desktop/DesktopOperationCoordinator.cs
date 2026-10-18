using ClearDesk.Core;

namespace ClearDesk.Desktop;

// Shared by Light, Pro sessions and external API. The controller remains the
// owner of validation/state; this boundary only serializes commits.
internal sealed class DesktopOperationCoordinator(DesktopController controller)
{
    private readonly SemaphoreSlim _gate = new(1);
    internal async Task<ExecutionReport> ExecuteAsync(ActionPlan plan, int revision, CancellationToken cancellation = default,
        string? request = null, Action<string>? progress = null)
    {
        await _gate.WaitAsync(cancellation);
        try { return await controller.ExecuteAsync(plan, revision, cancellation, request, progress); }
        finally { _gate.Release(); }
    }
}
