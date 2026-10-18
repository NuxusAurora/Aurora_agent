using ClearDesk.Desktop;

internal static class MechanicalThrottleChecks
{
    internal static void Run(Action<bool, string> check)
    {
        for (var lower = 1; lower < 4; lower++)
        {
            var boundary = new MechanicalThrottle(lower); boundary.BeginDrag();
            check(!boundary.DragTo(lower + .49, false) && boundary.Gear == lower, "below the midpoint retains gear " + lower);
            check(!boundary.DragTo(lower + .5, false) && boundary.Gear == lower, "the exact midpoint retains the lower gear " + lower);
            check(boundary.DragTo(lower + .5001, false) && boundary.Gear == lower + 1, "crossing half a detent selects gear " + (lower + 1));
            check(!boundary.DragTo(lower + .5, false) && boundary.Gear == lower + 1, "returning to the exact midpoint retains the upper gear " + (lower + 1));
            check(boundary.DragTo(lower + .4999, false) && boundary.Gear == lower, "crossing the midpoint in reverse selects gear " + lower);
            boundary.EndDrag(false);
        }
        var gate = new MechanicalThrottle(1); var hits = new List<int>(); gate.Engaged += hits.Add; gate.BeginDrag();
        check(!gate.DragTo(1.49, true) && gate.Gear == 1 && gate.Position is > 1 and <= 1.10,
            "a push below half a detent loads the tooth without changing gears");
        check(gate.DragTo(1.51, true) && gate.Gear == 2 && gate.Position < 1.11 && gate.IsMoving && hits.Count == 0,
            "breakover commits the next gear but feedback waits for the actual tooth impact");
        gate.Advance(.044);
        check(hits.Count == 0 && gate.Position < 2, "neither the visual handle nor feedback crosses the tooth before mechanical engagement");
        gate.Advance(.001); var impact = gate.Position; gate.Advance(.03); var recoil = gate.Position;
        check(impact > 2 && recoil < 2 && hits.SequenceEqual([2]), "one engagement cue coincides with the sharp seat before recoil");
        gate.Advance(.04);
        check(!gate.IsMoving && gate.Position == 2 && hits.Count == 1, "the gear settles without retriggering its sound");
        check(!gate.DragTo(1.51, true) && gate.Gear == 2, "reverse travel short of the midpoint retains the current gear");
        check(gate.DragTo(1.49, true) && gate.Gear == 1, "reverse travel beyond the midpoint selects the previous gear");
        gate.EndDrag(true); gate.Advance(.5);
        check(gate.Gear == 1 && gate.Position == 1 && !gate.IsMoving && hits.SequenceEqual([2, 1]), "release stays latched with exactly one reverse impact");
        hits.Clear(); gate.BeginDrag(); gate.DragTo(4, true);
        gate.Advance(.11); var first = gate.Position; gate.Advance(.11); var second = gate.Position; gate.Advance(.12);
        check(first == 2 && second == 3 && gate.Position == 4 && hits.SequenceEqual([2, 3, 4]),
            "a fast multi-gear push engages and signals each intermediate tooth in order");
        gate.EndDrag(true); gate.Select(4, true); gate.Advance(2);
        check(gate.Position == 4 && !gate.IsMoving && hits.Count == 3, "unchanged synchronization never restarts motion or feedback");
        hits.Clear(); gate.Select(2, false); gate.BeginDrag(); gate.DragTo(2.49, true); gate.EndDrag(true); gate.Advance(.1);
        check(gate.Gear == 2 && gate.Position == 2 && hits.Count == 0, "releasing below breakover returns silently to the current tooth");
        gate.Select(4, true); gate.Select(2, false); gate.Advance(1);
        check(gate.Gear == 2 && gate.Position == 2 && hits.Count == 0, "a rejected save rolls back before any impact or feedback");
        gate.Select(3, true); gate.Advance(.045); gate.Select(2, true); gate.Advance(.2);
        check(hits.SequenceEqual([3, 2]) && gate.Position == 2, "reversing during recoil produces a separate physical engagement");
        hits.Clear(); gate.Select(4, true); gate.EngageImmediately(); gate.Advance(1);
        check(gate.Position == 4 && !gate.IsMoving && hits.SequenceEqual([4]), "reduced motion provides a single immediate engagement without a render clock");
        hits.Clear(); gate.Select(1, true); gate.FinishImmediately(); gate.Advance(1);
        check(gate.Position == 1 && !gate.IsMoving && hits.Count == 0, "unload silently releases pending motion and feedback");
        try { gate.Select(0, true); check(false, "removed gear rejected"); }
        catch (ArgumentOutOfRangeException) { check(gate.Gear == 1, "there is no selectable P detent"); }

        var wave = MechanicalClickWave.Create();
        check(System.Text.Encoding.ASCII.GetString(wave, 0, 4) == "RIFF" && BitConverter.ToInt32(wave, 4) == wave.Length - 8
            && System.Text.Encoding.ASCII.GetString(wave, 8, 8) == "WAVEfmt " && BitConverter.ToInt16(wave, 20) == 1,
            "the original mechanical cue is a complete PCM wave rather than a default system beep");
        var rate = BitConverter.ToInt32(wave, 24); var size = BitConverter.ToInt32(wave, 40);
        var pcm = Enumerable.Range(0, size / 2).Select(i => (double)BitConverter.ToInt16(wave, 44 + i * 2) / short.MaxValue).ToArray();
        check(size == wave.Length - 44 && (double)pcm.Length / rate is >= .05 and <= .10 && pcm.Max(Math.Abs) < .8
            && pcm.Take(rate / 1000).Max(Math.Abs) > .1 && pcm.TakeLast(rate / 100).Max(Math.Abs) < .002,
            "the click starts within one millisecond, has headroom and decays within a short latch impulse");
    }
}
