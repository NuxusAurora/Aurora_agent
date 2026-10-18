using ClearDesk.Desktop;

internal static class MechanicalThrottleChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var gate = new MechanicalThrottle(1); gate.BeginDrag();
        check(!gate.DragTo(1.5, true) && gate.Gear == 1 && gate.Position is > 1 and <= 1.16,
            "pushing against a detent compresses a short stroke without changing gears");
        check(gate.DragTo(1.63, true) && gate.Gear == 2 && gate.Position < 1.2 && gate.IsMoving,
            "crossing the tooth commits the next gear before its short seating stroke");
        gate.Advance(.045); var impact = gate.Position; gate.Advance(.03); var recoil = gate.Position;
        check(impact > 2 && recoil < 2, "gear engagement has a sharp seat followed by a small mechanical recoil");
        gate.Advance(.04);
        check(!gate.IsMoving && Math.Abs(gate.Position - 2) < .001, "the tooth seats within a short impulse instead of floating behind the pointer");
        check(!gate.DragTo(1.5, true) && gate.Gear == 2, "reverse hysteresis prevents a newly engaged gear from chattering");
        check(gate.DragTo(1.37, true) && gate.Gear == 1, "deliberately pushing through the reverse tooth selects the previous gear");
        gate.EndDrag(true); gate.Advance(.5);
        check(gate.Gear == 1 && gate.Position == 1 && !gate.IsMoving, "releasing the handle remains latched in its gear");
        gate.BeginDrag(); gate.DragTo(4, true);
        gate.Advance(.11); var first = gate.Position; gate.Advance(.11); var second = gate.Position; gate.Advance(.12);
        check(Math.Abs(first - 2) < .001 && Math.Abs(second - 3) < .001 && gate.Position == 4,
            "a rapid multi-gear push seats each intermediate tooth");
        gate.EndDrag(true); gate.Select(4, true); gate.Advance(2);
        check(gate.Position == 4 && !gate.IsMoving, "idle synchronization never parks the lever or restarts motion");
        gate.Select(2, false); gate.BeginDrag(); gate.DragTo(2.4, true); gate.EndDrag(true); gate.Advance(.1);
        check(gate.Gear == 2 && gate.Position == 2, "releasing below the threshold returns to the current tooth");
        gate.Select(4, true); gate.FinishImmediately();
        check(gate.Position == 4 && !gate.IsMoving, "unload or reduced motion releases the seating animation");
        try { gate.Select(0, true); check(false, "removed gear rejected"); }
        catch (ArgumentOutOfRangeException) { check(gate.Gear == 4, "there is no selectable P detent"); }
    }
}
