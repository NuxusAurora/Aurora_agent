namespace ClearDesk.Desktop;

// Discrete gate mechanics only: preload against a tooth, break over, seat, recoil.
// No WPF, task state, preference writes or timers live in this model.
internal sealed class MechanicalThrottle(int initialGear = 3)
{
    private int _gear = Validate(initialGear), _seated = Validate(initialGear), _step;
    private double _position = initialGear, _origin, _elapsed, _preload, _lastPointer;
    private int _direction;
    private bool _dragging;
    internal int Gear => _gear;
    internal double Position => _position;
    internal bool IsMoving { get; private set; }
    private static int Validate(int gear) => gear is >= 1 and <= 4 ? gear : throw new ArgumentOutOfRangeException(nameof(gear));
    internal void Select(int gear, bool animate)
    {
        Validate(gear);
        if (!animate) { _gear = _seated = gear; _position = gear; _preload = 0; IsMoving = false; return; }
        if (_gear == gear) return;
        _gear = gear; _preload = 0; StartStep();
    }
    internal void BeginDrag()
    { _dragging = true; _lastPointer = _gear; _direction = 0; _preload = 0; }
    internal bool DragTo(double pointer, bool animate)
    {
        if (!double.IsFinite(pointer)) throw new ArgumentOutOfRangeException(nameof(pointer));
        if (!_dragging) return false;
        if (Math.Abs(pointer - _lastPointer) >= .035)
        { _direction = Math.Sign(pointer - _lastPointer); _lastPointer = pointer; }
        var next = _gear;
        // Reverse travel has a dead band: crossing a tooth cannot chatter at its midpoint.
        while (next < 4 && pointer >= next + .62) next++;
        while (next > 1 && pointer <= next - .62) next--;
        if (next != _gear) { Select(next, animate); return true; }
        var travel = pointer - _gear;
        var pressure = Math.Min(Math.Abs(travel) / .62, 1);
        _preload = Math.Sign(travel) == _direction ? Math.Sign(travel) * .16 * (1 - Math.Pow(1 - pressure, 3)) : 0;
        if (!IsMoving) _position = Math.Clamp(_gear + _preload, 1, 4);
        return false;
    }
    internal void EndDrag(bool animate)
    {
        _dragging = false; _preload = 0;
        if (!animate) { FinishImmediately(); return; }
        if (!IsMoving && Math.Abs(_position - _gear) > .001) StartStep();
    }
    internal void FinishImmediately()
    { _position = _seated = _gear; _dragging = false; _preload = 0; IsMoving = false; }
    private void StartStep()
    {
        _step = _seated + Math.Sign(_gear - _seated); _origin = _position; _elapsed = 0;
        IsMoving = _step != _seated || Math.Abs(_position - _step) > .001;
    }
    internal void Advance(double seconds)
    {
        if (!double.IsFinite(seconds) || seconds < 0) throw new ArgumentOutOfRangeException(nameof(seconds));
        while (IsMoving && seconds > 0)
        {
            var direction = Math.Sign(_step - _seated);
            var duration = direction == 0 ? .07 : .11;
            var slice = Math.Min(seconds, Math.Max(0, duration - _elapsed));
            _elapsed += slice; seconds -= slice;
            if (direction == 0)
                _position = _origin + (_step - _origin) * (1 - Math.Pow(1 - Math.Min(1, _elapsed / duration), 3));
            else if (_elapsed < .045)
                _position = _origin + (_step + direction * .045 - _origin) * (1 - Math.Pow(1 - _elapsed / .045, 3));
            else
                _position = _step + direction * .045 * Math.Exp(-45 * (_elapsed - .045)) * Math.Cos(100 * (_elapsed - .045));
            if (_elapsed < duration - .0000001) continue;
            _position = _seated = _step; IsMoving = false;
            if (_seated != _gear) StartStep();
            else if (_dragging) _position = Math.Clamp(_gear + _preload, 1, 4);
        }
    }
}
