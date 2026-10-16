using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace ClearDesk.Desktop;

// Optional account metadata. Public release downloads remain credential-free.
internal sealed class ClientVersionReporter(Version version) : IDisposable
{
    private readonly CancellationTokenSource _lifetime = new();
    private readonly object _gate = new();
    private bool _disposed;
    private readonly HashSet<GatewaySettings> _pending = [];
    private readonly HashSet<GatewaySettings> _confirmed = [];
    internal void Observe(HttpClient http, GatewaySettings settings)
    {
        lock (_gate)
        {
            if (_disposed || _confirmed.Contains(settings) || !_pending.Add(settings)) return;
            _ = SendAsync(http, settings);
        }
    }
    private async Task SendAsync(HttpClient http, GatewaySettings settings)
    {
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
            deadline.CancelAfter(TimeSpan.FromSeconds(10));
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(settings.Endpoint, "api/v1/aurora/client-version"));
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.Token);
            request.Headers.Add("Origin", settings.Endpoint.GetLeftPart(UriPartial.Authority));
            request.Content = JsonContent.Create(new { version = $"{version.Major}.{version.Minor}.{Math.Max(0, version.Build)}" });
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
            lock (_gate) if (!_disposed && response.IsSuccessStatusCode) _confirmed.Add(settings);
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or ObjectDisposedException) { }
        finally { lock (_gate) _pending.Remove(settings); }
    }
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true; _lifetime.Cancel(); _lifetime.Dispose(); _pending.Clear(); _confirmed.Clear();
        }
    }
}
