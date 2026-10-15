using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Aurora.Updates;

namespace ClearDesk.Desktop;

internal sealed record ClientDelta(long BaseSize, string BaseSha256, Uri Download, long Size, string Sha256);
internal sealed record ClientRelease(Version Version, Uri Download, long Size, string Sha256, ClientDelta[]? Deltas = null);

// Public release data only; never sends the user's Aurora credentials.
internal sealed class ClientUpdates(HttpClient http, Uri? server = null, Func<string?>? sourceExecutable = null, TimeSpan? deltaTimeout = null)
{
    internal const string AssetName = "Aurora-win-x64.exe";
    internal static readonly Uri DefaultServer = new("https://nuxusaurora.cn/");
    private readonly Uri _server = ValidateServer(server ?? DefaultServer);
    internal Uri LatestRelease => new(_server, "updates/windows/latest.json");
    private static Uri ValidateServer(Uri endpoint)
    {
        if (!endpoint.IsAbsoluteUri || endpoint.UserInfo.Length != 0 || endpoint.Query.Length != 0 || endpoint.Fragment.Length != 0 || endpoint.AbsolutePath != "/"
            || endpoint.Scheme != "https" && !(endpoint.Scheme == "http" && (endpoint.Host == "localhost" || System.Net.IPAddress.TryParse(endpoint.Host, out var ip) && System.Net.IPAddress.IsLoopback(ip))))
            throw new ArgumentException("更新服务器需要HTTPS或本机SSH隧道地址");
        return endpoint;
    }
    internal static Version CurrentVersion => typeof(ClientUpdates).Assembly.GetName().Version ?? new(1, 0, 0);
    internal const long MaximumBytes = BinaryDelta.MaximumBytes;

    internal async Task<ClientRelease?> CheckAsync(CancellationToken cancellation)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, LatestRelease);
        request.Headers.UserAgent.ParseAdd("Aurora/" + CurrentVersion);
        request.Headers.Accept.ParseAdd("application/json");
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellation);
        if (response.StatusCode == HttpStatusCode.NotFound) throw new InvalidOperationException("暂无可用发布版本");
        response.EnsureSuccessStatusCode();
        // Metadata is small; bound it separately from the executable download.
        using var data = new MemoryStream();
        await CopyBoundedAsync(await response.Content.ReadAsStreamAsync(cancellation), data, 1024 * 1024, null, cancellation);
        using var document = JsonDocument.Parse(data.ToArray());
        return ParseRelease(document.RootElement, CurrentVersion, _server);
    }
    internal static ClientRelease? ParseRelease(JsonElement release, Version current, Uri? server = null)
    {
        var tag = release.GetProperty("tag_name").GetString() ?? "";
        if (!Regex.IsMatch(tag, @"^v?\d+\.\d+\.\d+$") || !Version.TryParse(tag.TrimStart('v'), out var version)
            || release.GetProperty("draft").GetBoolean() || release.GetProperty("prerelease").GetBoolean())
            throw new InvalidDataException("发布版本无效");
        if (version <= new Version(current.Major, current.Minor, Math.Max(0, current.Build))) return null;
        var matches = release.GetProperty("assets").EnumerateArray().Where(asset => asset.GetProperty("name").GetString() == AssetName).ToArray();
        if (matches.Length != 1) throw new InvalidDataException("发布版本缺少 Windows 更新包");
        var asset = matches[0];
        var size = asset.GetProperty("size").GetInt64();
        var digest = asset.TryGetProperty("digest", out var value) ? value.GetString() ?? "" : "";
        var path = asset.GetProperty("download_path").GetString() ?? "";
        if (size is <= 0 or > MaximumBytes || !Regex.IsMatch(digest, "^sha256:[0-9a-fA-F]{64}$")
            || path != $"updates/windows/{version}/{AssetName}")
            throw new InvalidDataException("更新包校验信息无效");
        var download = new Uri(ValidateServer(server ?? DefaultServer), path);
        var deltas = new List<ClientDelta>();
        // Optional optimization must never make the required full package unavailable.
        if (release.TryGetProperty("deltas", out var items) && items.ValueKind == JsonValueKind.Array && items.GetArrayLength() <= 8)
            foreach (var item in items.EnumerateArray())
            {
                try
                {
                    var format = item.GetProperty("format").GetString();
                    var baseSize = item.GetProperty("base_size").GetInt64();
                    var baseDigest = item.GetProperty("base_digest").GetString() ?? "";
                    var patchSize = item.GetProperty("size").GetInt64();
                    var patchDigest = item.GetProperty("digest").GetString() ?? "";
                    var patchPath = item.GetProperty("download_path").GetString();
                    if (format != BinaryDelta.Format || baseSize is <= 0 or > MaximumBytes || patchSize <= 0 || patchSize >= size
                        || !Regex.IsMatch(baseDigest, "^sha256:[0-9a-fA-F]{64}$") || !Regex.IsMatch(patchDigest, "^sha256:[0-9a-fA-F]{64}$")
                        || patchPath != $"updates/windows/{version}/delta-{baseDigest[7..].ToLowerInvariant()}.aud") continue;
                    deltas.Add(new(baseSize, baseDigest[7..].ToUpperInvariant(), new(ValidateServer(server ?? DefaultServer), patchPath), patchSize, patchDigest[7..].ToUpperInvariant()));
                }
                catch (Exception error) when (error is KeyNotFoundException or InvalidOperationException or FormatException or ArgumentException or OverflowException) { }
            }
        return new(version, download, size, digest[7..].ToUpperInvariant(), [.. deltas]);
    }
    internal async Task<PreparedClientUpdate> DownloadAsync(ClientRelease release, IProgress<double>? progress, CancellationToken cancellation)
    {
        var prepared = new PreparedClientUpdate(release);
        try
        {
            if (release.Deltas is { Length: > 0 })
            {
                var patch = Path.Combine(prepared.DirectoryPath, "update.aud");
                var applied = false;
                try
                {
                    using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
                    deadline.CancelAfter(deltaTimeout ?? TimeSpan.FromMinutes(2));
                    var sourcePath = sourceExecutable?.Invoke() ?? Environment.ProcessPath;
                    if (sourcePath is not null)
                    {
                        ClientDelta? delta;
                        using (var source = File.OpenRead(sourcePath))
                        {
                            var eligible = release.Deltas.Where(delta => delta.BaseSize == source.Length).ToArray();
                            var hash = eligible.Length == 0 ? "" : Convert.ToHexString(await SHA256.HashDataAsync(source, deadline.Token));
                            delta = eligible.FirstOrDefault(delta => delta.BaseSha256 == hash);
                        }
                        if (delta is not null)
                        {
                            await DownloadFileAsync(delta.Download, delta.Size, patch, progress, deadline.Token);
                            using (var data = File.OpenRead(patch))
                                if (Convert.ToHexString(await SHA256.HashDataAsync(data, deadline.Token)) != delta.Sha256) throw new InvalidDataException("差分包摘要不符");
                            await Task.Run(() => BinaryDelta.Apply(sourcePath, patch, prepared.Executable, release.Size, release.Sha256, deadline.Token), deadline.Token);
                            await Task.Run(() => VerifyExecutable(prepared.Executable, release), deadline.Token);
                            cancellation.ThrowIfCancellationRequested();
                            applied = true; prepared.UsedDelta = true;
                            return prepared;
                        }
                    }
                }
                catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { throw; }
                catch (Exception error) when (error is InvalidDataException or IOException or HttpRequestException or UnauthorizedAccessException or OperationCanceledException or NotSupportedException) { }
                finally
                {
                    File.Delete(patch);
                    if (!applied) File.Delete(prepared.Executable);
                }
                prepared.FellBackToFull = true;
                cancellation.ThrowIfCancellationRequested(); progress?.Report(0);
            }
            await DownloadFileAsync(release.Download, release.Size, prepared.Executable, progress, cancellation);
            cancellation.ThrowIfCancellationRequested();
            VerifyExecutable(prepared.Executable, release);
            return prepared;
        }
        catch { prepared.Dispose(); throw; }
    }
    private async Task DownloadFileAsync(Uri download, long size, string path, IProgress<double>? progress, CancellationToken cancellation)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, download);
        request.Headers.UserAgent.ParseAdd("Aurora/" + CurrentVersion);
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellation);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength is { } length && length != size) throw new InvalidDataException("更新包大小不符");
        await using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
        using var input = await response.Content.ReadAsStreamAsync(cancellation);
        await CopyBoundedAsync(input, output, size, progress, cancellation);
        await output.FlushAsync(cancellation);
        if (output.Length != size) throw new InvalidDataException("更新包不完整");
    }
    private static async Task CopyBoundedAsync(Stream input, Stream output, long maximum, IProgress<double>? progress, CancellationToken cancellation)
    {
        var buffer = new byte[81920]; long total = 0;
        int count;
        while ((count = await input.ReadAsync(buffer, cancellation)) != 0)
        {
            total += count;
            if (total > maximum) throw new InvalidDataException("更新内容超过大小限制");
            await output.WriteAsync(buffer.AsMemory(0, count), cancellation);
            progress?.Report(100.0 * total / maximum);
        }
    }
    internal static void VerifyExecutable(string path, ClientRelease release)
    {
        using var file = File.OpenRead(path);
        if (file.Length != release.Size || Convert.ToHexString(SHA256.HashData(file)) != release.Sha256) throw new InvalidDataException("更新包摘要校验失败");
        file.Position = 0;
        using var reader = new BinaryReader(file);
        if (reader.ReadUInt16() != 0x5A4D) throw new InvalidDataException("更新包不是 Windows 程序");
        file.Position = 0x3C; var offset = reader.ReadInt32();
        if (offset < 64 || offset > file.Length - 6) throw new InvalidDataException("更新包格式无效");
        file.Position = offset;
        if (reader.ReadUInt32() != 0x4550 || reader.ReadUInt16() != 0x8664) throw new InvalidDataException("更新包不是 Windows x64 程序");
        // .NET's apphost marker is zero for a loose executable. Installing that
        // alone would leave old DLLs active, so accept only a real single-file bundle.
        file.Position = 0;
        var prefix = reader.ReadBytes((int)Math.Min(file.Length, 16 * 1024 * 1024));
        var signature = Convert.FromHexString("8B1202B96A612038727B930214D7A03213F5B9E6EFAE3318EE3B2DCE24B36AAE");
        var marker = prefix.AsSpan().IndexOf(signature);
        var header = marker >= 8 ? BitConverter.ToInt64(prefix, marker - 8) : 0;
        if (header <= 0 || header > file.Length - 12) throw new InvalidDataException("更新包必须是完整单文件版本");
        var info = FileVersionInfo.GetVersionInfo(path);
        if (info.ProductName != "Aurora" || info.FileMajorPart != release.Version.Major || info.FileMinorPart != release.Version.Minor || info.FileBuildPart != release.Version.Build)
            throw new InvalidDataException("更新包产品或版本不符");
    }
}

internal sealed class PreparedClientUpdate : IDisposable
{
    internal static string StagingRoot => Path.Combine(Path.GetTempPath(), "AuroraUpdates");
    internal string DirectoryPath { get; } = Path.Combine(StagingRoot, Guid.NewGuid().ToString("N"));
    internal string Executable => Path.Combine(DirectoryPath, "Aurora.exe");
    internal ClientRelease Release { get; }
    internal bool UsedDelta { get; set; }
    internal bool FellBackToFull { get; set; }
    private bool _transferred;
    internal PreparedClientUpdate(ClientRelease release) { Release = release; Directory.CreateDirectory(DirectoryPath); }
    internal void TransferToInstaller() => _transferred = true;
    public void Dispose()
    {
        if (_transferred || !Directory.Exists(DirectoryPath)) return;
        if (Path.GetDirectoryName(Path.GetFullPath(DirectoryPath)) != Path.GetFullPath(StagingRoot)) throw new IOException("更新暂存路径无效");
        Directory.Delete(DirectoryPath, true);
    }
}
