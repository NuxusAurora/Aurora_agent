using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Aurora.Updates;
using ClearDesk.Desktop;

var root = Path.GetFullPath(args[0]); Directory.CreateDirectory(root); var passed = 0;
void Check(bool value, string name) { if (!value) throw new Exception(name); passed++; Console.WriteLine("PASS " + name); }
void Reject(Action action, string name) { try { action(); } catch (Exception error) when (error is InvalidDataException or IOException or OperationCanceledException or ArgumentException) { Check(true, name); return; } throw new Exception(name); }
async Task RejectAsync(Func<Task> action, string name) { try { await action(); } catch (Exception error) when (error is InvalidDataException or IOException or OperationCanceledException or HttpRequestException) { Check(true, name); return; } throw new Exception(name); }
string Hash(string path) { using var data = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(data)); }
var random = new Random(42); var original = new byte[1024 * 1024]; random.NextBytes(original);
var changed = original[..100003].Concat("inserted bytes"u8.ToArray()).Concat(original[100013..]).ToArray();
var old = Path.Combine(root, "old.bin"); var target = Path.Combine(root, "new.bin"); var patch = Path.Combine(root, "change.aud");
File.WriteAllBytes(old, original); File.WriteAllBytes(target, changed); BinaryDelta.Create(old, target, patch);
var rebuilt = Path.Combine(root, "rebuilt.bin"); BinaryDelta.Apply(old, patch, rebuilt, changed.Length, Hash(target));
Check(Hash(rebuilt) == Hash(target), "shifted insert/delete round trip");
Check(new FileInfo(patch).Length < changed.Length * 0.3, "small edit transfers a small fraction of original");
var bad = Path.Combine(root, "bad.aud"); var invalidOutput = Path.Combine(root, "must-not-remain.bin");
void Malformed(Action<BinaryWriter> body)
{
    using var file = File.Create(bad); file.Write(File.ReadAllBytes(patch).AsSpan(0, 88));
    using var compressed = new BrotliStream(file, CompressionLevel.Optimal); using var writer = new BinaryWriter(compressed); body(writer);
}
foreach (var scenario in new[] { "unknown", "negative-offset", "source-overrun", "output-overrun", "truncated", "early-end", "trailing" })
{
    Malformed(writer =>
    {
        switch (scenario)
        {
            case "unknown": writer.Write((byte)9); break;
            case "negative-offset": writer.Write((byte)2); writer.Write(-1L); writer.Write(1); break;
            case "source-overrun": writer.Write((byte)2); writer.Write((long)original.Length); writer.Write(1); break;
            case "output-overrun": writer.Write((byte)1); writer.Write(changed.Length + 1); break;
            case "truncated": writer.Write((byte)1); writer.Write(changed.Length); writer.Write((byte)1); break;
            case "early-end": writer.Write((byte)0); break;
            case "trailing": writer.Write((byte)1); writer.Write(changed.Length); writer.Write(changed); writer.Write((byte)0); writer.Write((byte)8); break;
        }
    });
    Reject(() => BinaryDelta.Apply(old, bad, invalidOutput, changed.Length, Hash(target)), "reject " + scenario);
    Check(!File.Exists(invalidOutput), "clean partial output " + scenario);
}
Reject(() => BinaryDelta.Apply(old, patch, invalidOutput, BinaryDelta.MaximumBytes + 1, Hash(target)), "target size cap");
File.WriteAllBytes(bad, File.ReadAllBytes(patch)[..88].Concat(Enumerable.Repeat((byte)255, 100)).ToArray());
Reject(() => BinaryDelta.Apply(old, bad, invalidOutput, changed.Length, Hash(target)), "bad compressed stream rejected");
using (var cancelled = new CancellationTokenSource()) { cancelled.Cancel(); Reject(() => BinaryDelta.Apply(old, patch, invalidOutput, changed.Length, Hash(target), cancelled.Token), "cancel reconstruction"); }
File.WriteAllBytes(old, new byte[original.Length]);
Reject(() => BinaryDelta.Apply(old, patch, invalidOutput, changed.Length, Hash(target)), "wrong old bytes rejected");
File.WriteAllBytes(old, original);
var zero = Path.Combine(root, "zero.bin"); var zeroPatch = Path.Combine(root, "zero.aud"); File.WriteAllBytes(zero, new byte[200000]);
BinaryDelta.Create(zero, zero, zeroPatch); BinaryDelta.Apply(zero, zeroPatch, Path.Combine(root, "zero-rebuilt.bin"), 200000, Hash(zero)); Check(true, "repeated zero blocks round trip");

if (args.Length > 1)
{
    var bundle = Path.GetFullPath(args[1]); var baseExe = Path.Combine(root, "base.exe"); File.Copy(bundle, baseExe);
    using (var file = new FileStream(baseExe, FileMode.Open, FileAccess.ReadWrite)) { file.Position = file.Length / 2; var value = file.ReadByte(); file.Position--; file.WriteByte((byte)(value ^ 1)); }
    var realPatch = Path.Combine(root, "real.aud"); BinaryDelta.Create(baseExe, bundle, realPatch);
    var realSize = new FileInfo(bundle).Length; var realHash = Hash(bundle); var baseHash = Hash(baseExe);
    var versionInfo = FileVersionInfo.GetVersionInfo(bundle); var version = new Version(versionInfo.FileMajorPart, versionInfo.FileMinorPart, versionInfo.FileBuildPart);
    var server = new Uri("https://updates.invalid/");
    var delta = new ClientDelta(new FileInfo(baseExe).Length, baseHash, new(server, $"updates/windows/{version}/delta-{baseHash.ToLowerInvariant()}.aud"), new FileInfo(realPatch).Length, Hash(realPatch));
    var release = new ClientRelease(version, new(server, $"updates/windows/{version}/Aurora-win-x64.exe"), realSize, realHash, [delta]);
    Check(delta.Size < realSize / 10, "real EXE small change delta reduction");
    var mode = "good"; CancellationTokenSource? activeCancellation = null;
    using var handler = new Handler(async (request, cancellation) =>
    {
        if (request.RequestUri!.AbsolutePath.EndsWith(".aud"))
        {
            if (mode == "cancel") { activeCancellation!.Cancel(); cancellation.ThrowIfCancellationRequested(); }
            if (mode == "missing") return new(HttpStatusCode.NotFound);
            if (mode == "redirect") return new(HttpStatusCode.Redirect) { Headers = { Location = new Uri("https://evil.invalid/") } };
            if (mode == "stall") await Task.Delay(Timeout.InfiniteTimeSpan, cancellation);
            if (mode == "network") throw new HttpRequestException("fixture network failure");
            if (mode is "corrupt" or "truncated" or "rebuild-failure")
            {
                var bytes = File.ReadAllBytes(realPatch);
                if (mode == "corrupt") bytes[^1] ^= 1; else if (mode == "rebuild-failure") bytes[16] ^= 1; else bytes = bytes[..(bytes.Length / 2)];
                return new(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
            }
        }
        await Task.CompletedTask;
        return new(HttpStatusCode.OK) { Content = new StreamContent(File.OpenRead(request.RequestUri.AbsolutePath.EndsWith(".aud") ? realPatch : bundle)) };
    });
    using var http = new HttpClient(handler); var updates = new ClientUpdates(http, server, () => baseExe);
    foreach (var scenario in new[] { "good", "missing", "redirect", "network", "corrupt", "truncated", "rebuild-failure", "bad-header", "base-mismatch", "stall" })
    {
        mode = scenario; handler.Paths.Clear(); var selected = release;
        if (scenario == "bad-header") selected = release with { Sha256 = new string('0', 64) }; // Both patch and full must reject wrong target digest.
        if (scenario == "base-mismatch") selected = release with { Deltas = [delta with { BaseSha256 = new string('0', 64) }] };
        if (scenario == "rebuild-failure") { var bytes = File.ReadAllBytes(realPatch); bytes[16] ^= 1; selected = release with { Deltas = [delta with { Sha256 = Convert.ToHexString(SHA256.HashData(bytes)) }] }; }
        if (scenario == "bad-header") { await RejectAsync(() => updates.DownloadAsync(selected, null, default), "bad reconstruction and bad full target cannot install"); Check(handler.Paths.Count(path => path.EndsWith(".exe")) == 1, "bad reconstruction attempts full exactly once"); continue; }
        string stage;
        var activeUpdates = scenario == "stall" ? new ClientUpdates(http, server, () => baseExe, TimeSpan.FromSeconds(3)) : updates;
        using (var download = await activeUpdates.DownloadAsync(selected, null, default))
        {
            stage = download.DirectoryPath; Check(Hash(download.Executable) == realHash, "correct staged output " + scenario);
            Check(download.UsedDelta == (scenario == "good") && handler.Paths.Count(path => path.EndsWith(".exe")) == (scenario == "good" ? 0 : 1), "delta/full request selection " + scenario);
        }
        Check(!Directory.Exists(stage), "staging disposed " + scenario);
        if (scenario == "stall") Check(handler.Paths.Any(path => path.EndsWith(".aud")), "timeout test reached the stalled HTTP download");
    }
    mode = "cancel"; handler.Paths.Clear(); using (activeCancellation = new CancellationTokenSource())
        await RejectAsync(() => updates.DownloadAsync(release, null, activeCancellation.Token), "cancelled delta stays cancelled");
    Check(!handler.Paths.Any(path => path.EndsWith(".exe")), "cancellation never starts full download");
    object Metadata(object? optional) => new { tag_name = "v9.0.0", draft = false, prerelease = false,
        assets = new[] { new { name = ClientUpdates.AssetName, size = realSize, digest = "sha256:" + realHash, download_path = "updates/windows/9.0.0/Aurora-win-x64.exe" } }, deltas = optional };
    foreach (var optional in new object?[] { null, "bad", new[] { new { format = "unknown" } }, new[] { new { format = BinaryDelta.Format, base_size = 1, base_digest = "sha256:" + baseHash, size = 1, digest = "sha256:" + realHash, download_path = "https://evil.invalid/x" } } })
    {
        using var document = JsonDocument.Parse(JsonSerializer.Serialize(Metadata(optional)));
        var parsed = ClientUpdates.ParseRelease(document.RootElement, new(1, 0, 0), server);
        Check(parsed is not null && parsed.Deltas!.Length == 0, "invalid optional delta preserves full release");
    }
    using (var document = JsonDocument.Parse(JsonSerializer.Serialize(Metadata(new[] { new { format = BinaryDelta.Format, base_size = delta.BaseSize,
        base_digest = "sha256:" + baseHash, size = delta.Size, digest = "sha256:" + delta.Sha256,
        download_path = $"updates/windows/9.0.0/delta-{baseHash.ToLowerInvariant()}.aud" } }))))
        Check(ClientUpdates.ParseRelease(document.RootElement, new(1, 0, 0), server)?.Deltas is { Length: 1 }, "valid optional delta parsed on same origin");
    File.WriteAllText(Path.Combine(root, "real-size.json"), JsonSerializer.Serialize(new { full_bytes = realSize, delta_bytes = delta.Size, percent = 100.0 * delta.Size / realSize }));
}
File.WriteAllText(Path.Combine(root, "checks.json"), JsonSerializer.Serialize(new { passed }));
Console.WriteLine($"Passed {passed} update checks.");

sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> reply) : HttpMessageHandler
{
    public List<string> Paths { get; } = [];
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
    { Paths.Add(request.RequestUri!.AbsolutePath); return reply(request, cancellation); }
}
