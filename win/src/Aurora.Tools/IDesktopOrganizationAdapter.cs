using System.Text.Json;

namespace Aurora.Tools;

// Platform adapter owns observed candidates, dock transactions and OS readback.
public interface IDesktopOrganizationAdapter
{
    string Describe(string tool, JsonElement arguments);
    Task<string> ExecuteAsync(string tool, JsonElement arguments, CancellationToken cancellation);
    void Reset();
}
