using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Aurora.Updates;

if (args.Length is < 2 or > 10) throw new ArgumentException("Usage: UpdatePack validated-candidate fresh-output [base-exe ... up to 8]");
var candidate = Path.GetFullPath(args[0]); var output = Path.GetFullPath(args[1]);
if (Directory.Exists(output) || File.Exists(output)) throw new IOException("Use a fresh output directory.");
var target = Path.Combine(candidate, "Aurora.exe");
using var receipt = JsonDocument.Parse(File.ReadAllText(Path.Combine(candidate, "candidate.json")));
using var approval = JsonDocument.Parse(File.ReadAllText(Path.Combine(candidate, "validated.json")));
string Hash(string path) { using var file = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(file)); }
var targetHash = Hash(target); var size = new FileInfo(target).Length;
if (targetHash != receipt.RootElement.GetProperty("sha256").GetString() || size != receipt.RootElement.GetProperty("size").GetInt64()
    || targetHash != approval.RootElement.GetProperty("sha256").GetString()
    || receipt.RootElement.GetProperty("input_sha256").GetString() != approval.RootElement.GetProperty("input_sha256").GetString())
    throw new InvalidDataException("Candidate was not validated.");
var info = FileVersionInfo.GetVersionInfo(target);
if (info.ProductName != "Aurora") throw new InvalidDataException("Not an Aurora executable.");
var version = $"{info.FileMajorPart}.{info.FileMinorPart}.{info.FileBuildPart}";
Directory.CreateDirectory(output);
File.Copy(target, Path.Combine(output, "Aurora-win-x64.exe"));
var deltas = new List<object>(); var seen = new HashSet<string>();
foreach (var source in args.Skip(2))
{
    var baseHash = Hash(source).ToLowerInvariant();
    if (!seen.Add(baseHash) || baseHash == targetHash.ToLowerInvariant()) continue;
    var name = $"delta-{baseHash}.aud"; var patch = Path.Combine(output, name);
    var watch = Stopwatch.StartNew();
    BinaryDelta.Create(source, target, patch);
    var patchSize = new FileInfo(patch).Length;
    if (patchSize >= size * 0.9) { File.Delete(patch); Console.WriteLine("Delta omitted: no useful size reduction."); continue; }
    var rebuilt = Path.Combine(output, "rebuild-check.exe");
    BinaryDelta.Apply(source, patch, rebuilt, size, targetHash);
    if (Hash(rebuilt) != targetHash) throw new InvalidDataException("Delta failed reconstruction verification.");
    File.Delete(rebuilt);
    deltas.Add(new { format = BinaryDelta.Format, base_size = new FileInfo(source).Length, base_digest = "sha256:" + baseHash,
        size = patchSize, digest = "sha256:" + Hash(patch).ToLowerInvariant(), download_path = $"updates/windows/{version}/{name}" });
    Console.WriteLine($"Delta: {patchSize} / {size} bytes ({100.0 * patchSize / size:F2}%), {watch.Elapsed.TotalSeconds:F2}s; reconstruction verified.");
}
var manifest = new { tag_name = "v" + version, draft = false, prerelease = false,
    assets = new[] { new { name = "Aurora-win-x64.exe", size, digest = "sha256:" + targetHash.ToLowerInvariant(), download_path = $"updates/windows/{version}/Aurora-win-x64.exe" } }, deltas };
File.WriteAllText(Path.Combine(output, "latest.json"), JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }));
