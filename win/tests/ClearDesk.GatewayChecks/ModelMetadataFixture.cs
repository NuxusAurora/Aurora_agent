using System.Net;
using System.Net.Http.Json;

// Paid completions are fixture-owned; metadata is independently discoverable like the real provider.
internal static class ModelMetadataFixture
{
    public static HttpResponseMessage Reply(long context = 1048576, long output = 16384) => new(HttpStatusCode.OK)
    {
        Content = JsonContent.Create(new { data = new[] { new { id = "deepseek-flash", context_window = context, max_output_tokens = output } } })
    };
    public static bool IsRequest(HttpRequestMessage request) => request.Method == HttpMethod.Get && request.RequestUri!.AbsolutePath.EndsWith("/models", StringComparison.Ordinal);
}
