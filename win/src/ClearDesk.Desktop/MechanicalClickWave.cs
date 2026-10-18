using System.IO;
using System.Text;

namespace ClearDesk.Desktop;

// Original, deterministic PCM: a sharp tooth impact, a lower latch hit, and a
// very short metal resonance. No files, downloads or audio work at engagement.
internal static class MechanicalClickWave
{
    internal static byte[] Create()
    {
        const int rate = 48000, samples = 3840; // 80 ms, mono, 16-bit PCM
        using var stream = new MemoryStream(44 + samples * 2);
        using var writer = new BinaryWriter(stream, Encoding.ASCII, true);
        writer.Write(Encoding.ASCII.GetBytes("RIFF")); writer.Write(36 + samples * 2);
        writer.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); writer.Write(16);
        writer.Write((short)1); writer.Write((short)1); writer.Write(rate); writer.Write(rate * 2);
        writer.Write((short)2); writer.Write((short)16); writer.Write(Encoding.ASCII.GetBytes("data")); writer.Write(samples * 2);
        uint noiseState = 0xA0715; double low = 0;
        for (var i = 0; i < samples; i++)
        {
            var t = i / (double)rate;
            noiseState = unchecked(noiseState * 1664525 + 1013904223);
            var noise = (noiseState >> 8) / 8388607.5 - 1; low += .22 * (noise - low);
            var attack = Math.Min(1, t / .0002);
            var tooth = (.44 * (noise - low) + .12 * Math.Sin(2 * Math.PI * 1900 * t)) * Math.Exp(-t / .004);
            var latchTime = t - .012;
            var latch = latchTime < 0 ? 0 : .24 * Math.Sin(2 * Math.PI * 240 * latchTime) * Math.Exp(-latchTime / .007);
            var ring = .09 * Math.Sin(2 * Math.PI * 3100 * t) * Math.Exp(-t / .011);
            writer.Write((short)(Math.Clamp((tooth + latch + ring) * attack, -.8, .8) * short.MaxValue));
        }
        return stream.ToArray();
    }
}
