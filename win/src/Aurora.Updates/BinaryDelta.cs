using System.IO.Compression;
using System.Security.Cryptography;

namespace Aurora.Updates;

// Versioned, bounded copy/literal format. No HTTP, UI, or installation dependencies.
public static class BinaryDelta
{
    public const string Format = "aurora-delta-v1";
    public const long MaximumBytes = 512L * 1024 * 1024;
    private const int Block = 65536;
    private static ReadOnlySpan<byte> Magic => "AURD0001"u8;

    public static void Create(string sourcePath, string targetPath, string patchPath, CancellationToken cancellation = default)
    {
        static byte[] Read(string path)
        {
            if (new FileInfo(path).Length is <= 0 or > MaximumBytes) throw new InvalidDataException("Delta input size invalid.");
            return File.ReadAllBytes(path);
        }
        var source = Read(sourcePath); var target = Read(targetPath);
        var index = new Dictionary<uint, List<int>>();
        for (var offset = 0; offset <= source.Length - Block; offset += Block)
        {
            cancellation.ThrowIfCancellationRequested();
            var key = Weak(source.AsSpan(offset, Block));
            if (!index.TryGetValue(key, out var entries)) index[key] = entries = [];
            // Bound collision work. Missing a match affects size, never correctness.
            if (entries.Count < 32) entries.Add(offset);
        }
        using var file = new FileStream(patchPath, FileMode.CreateNew, FileAccess.Write);
        using (var header = new BinaryWriter(file, System.Text.Encoding.UTF8, true))
        {
            header.Write(Magic); header.Write((long)source.Length); header.Write((long)target.Length);
            header.Write(SHA256.HashData(source)); header.Write(SHA256.HashData(target));
        }
        using var compressed = new BrotliStream(file, CompressionLevel.Optimal, true);
        using var writer = new BinaryWriter(compressed);
        void Literal(int start, int length)
        {
            while (length > 0)
            {
                cancellation.ThrowIfCancellationRequested();
                var count = Math.Min(length, 1024 * 1024);
                writer.Write((byte)1); writer.Write(count); writer.Write(target.AsSpan(start, count));
                start += count; length -= count;
            }
        }
        var position = 0; var literalStart = 0;
        var weak = target.Length >= Block ? Weak(target.AsSpan(0, Block)) : 0;
        while (position <= target.Length - Block)
        {
            if ((position & 4095) == 0) cancellation.ThrowIfCancellationRequested();
            var match = -1;
            if (index.TryGetValue(weak, out var candidates))
                foreach (var offset in candidates)
                    if (source.AsSpan(offset, Block).SequenceEqual(target.AsSpan(position, Block))) { match = offset; break; }
            if (match >= 0)
            {
                Literal(literalStart, position - literalStart);
                var length = Block;
                while (match + length <= source.Length - Block && position + length <= target.Length - Block
                    && source.AsSpan(match + length, Block).SequenceEqual(target.AsSpan(position + length, Block)))
                { cancellation.ThrowIfCancellationRequested(); length += Block; }
                while (match + length < source.Length && position + length < target.Length && source[match + length] == target[position + length]) length++;
                writer.Write((byte)2); writer.Write((long)match); writer.Write(length);
                position += length; literalStart = position;
                if (position <= target.Length - Block) weak = Weak(target.AsSpan(position, Block));
            }
            else
            {
                if (position < target.Length - Block) weak = Roll(weak, target[position], target[position + Block]);
                position++;
            }
        }
        Literal(literalStart, target.Length - literalStart); writer.Write((byte)0);
    }

    private static uint Weak(ReadOnlySpan<byte> bytes)
    {
        uint a = 0, b = 0;
        foreach (var value in bytes) { a = (a + value) & 65535; b = (b + a) & 65535; }
        return a | (b << 16);
    }
    private static uint Roll(uint value, byte outgoing, byte incoming)
    {
        var a = ((value & 65535) - outgoing + incoming) & 65535;
        var b = ((value >> 16) - (uint)Block * outgoing + a) & 65535;
        return a | (b << 16);
    }

    public static void Apply(string sourcePath, string patchPath, string outputPath, long expectedSize, string expectedSha256, CancellationToken cancellation = default)
    {
        if (expectedSize is <= 0 or > MaximumBytes) throw new InvalidDataException("Delta target too large.");
        using var source = File.OpenRead(sourcePath);
        using var patch = File.OpenRead(patchPath);
        using var header = new BinaryReader(patch, System.Text.Encoding.UTF8, true);
        if (patch.Length > MaximumBytes || !header.ReadBytes(8).AsSpan().SequenceEqual(Magic)) throw new InvalidDataException("Unknown delta format.");
        var sourceSize = header.ReadInt64(); var targetSize = header.ReadInt64();
        var sourceHash = header.ReadBytes(32); var targetHash = header.ReadBytes(32);
        if (sourceSize is <= 0 or > MaximumBytes || source.Length != sourceSize || targetSize != expectedSize
            || sourceHash.Length != 32 || targetHash.Length != 32 || !targetHash.AsSpan().SequenceEqual(Convert.FromHexString(expectedSha256)))
            throw new InvalidDataException("Delta header does not match release.");
        var buffer = new byte[81920];
        using (var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
        {
            int read;
            while ((read = source.Read(buffer)) != 0) { cancellation.ThrowIfCancellationRequested(); hash.AppendData(buffer, 0, read); }
            if (!hash.GetHashAndReset().AsSpan().SequenceEqual(sourceHash)) throw new InvalidDataException("Delta base changed.");
        }
        using var compressed = new BrotliStream(patch, CompressionMode.Decompress);
        using var reader = new BinaryReader(compressed);
        var created = false;
        try
        {
            using var output = new FileStream(outputPath, FileMode.CreateNew, FileAccess.Write);
            created = true;
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long total = 0; var ended = false;
            for (var commands = 0; commands < 1_000_000; commands++)
            {
                cancellation.ThrowIfCancellationRequested();
                var operation = reader.ReadByte();
                if (operation == 0) { ended = true; break; }
                if (operation is not (1 or 2)) throw new InvalidDataException("Unknown delta command.");
                var offset = operation == 2 ? reader.ReadInt64() : 0;
                var count = reader.ReadInt32();
                if (count <= 0 || count > expectedSize - total || operation == 2 && (offset < 0 || offset > source.Length - count))
                    throw new InvalidDataException("Delta command exceeds bounds.");
                Stream input = operation == 2 ? source : compressed;
                if (operation == 2) source.Position = offset;
                while (count > 0)
                {
                    cancellation.ThrowIfCancellationRequested();
                    var length = Math.Min(count, buffer.Length);
                    input.ReadExactly(buffer.AsSpan(0, length)); output.Write(buffer, 0, length);
                    hash.AppendData(buffer, 0, length); total += length; count -= length;
                }
            }
            if (!ended || total != expectedSize || compressed.ReadByte() != -1 || !hash.GetHashAndReset().AsSpan().SequenceEqual(targetHash))
                throw new InvalidDataException("Delta reconstruction verification failed.");
        }
        catch (InvalidOperationException error) { if (created) File.Delete(outputPath); throw new InvalidDataException("Invalid delta compressed stream.", error); }
        catch { if (created) File.Delete(outputPath); throw; }
    }
}
