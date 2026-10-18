namespace ClearDesk.Desktop;

// Discrete gate mechanics only: preload against a tooth, break over, seat, recoil.
// No WPF, task state, preference writes or timers live in this model.
internal sealed class MechanicalThrottle(int initialGear = 3)
{
    private int _gear = Validate(initialGear), _seated = Validate(initialGear), _step;
    private double _position = initialGear, _origin, _elapsed, _preload, _lastPointer;
    private int _direction, _stepDirection;
    private bool _dragging, _impacted;
    internal event Action<int>? Engaged;
    internal const double Breakover = .92;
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
        while (next < 4 && pointer >= next + Breakover) next++;
        while (next > 1 && pointer <= next - Breakover) next--;
        if (next != _gear) { Select(next, animate); return true; }
        var travel = pointer - _gear;
        var pressure = Math.Min(Math.Abs(travel) / Breakover, 1);
        _preload = Math.Sign(travel) == _direction ? Math.Sign(travel) * .10 * (1 - Math.Exp(-4 * pressure)) : 0;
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
    internal void EngageImmediately()
    {
        var changed = _seated != _gear; FinishImmediately();
        if (changed) Engaged?.Invoke(_gear);
    }
    private void StartStep()
    {
        _stepDirection = Math.Sign(_gear - _seated);
        _step = _seated + _stepDirection; _origin = _position; _elapsed = 0; _impacted = false;
        IsMoving = _step != _seated || Math.Abs(_position - _step) > .001;
    }
    internal void Advance(double seconds)
    {
        if (!double.IsFinite(seconds) || seconds < 0) throw new ArgumentOutOfRangeException(nameof(seconds));
        while (IsMoving && seconds > 0)
        {
            var direction = _stepDirection;
            var duration = direction == 0 ? .07 : .11;
            var slice = Math.Min(seconds, Math.Max(0, duration - _elapsed));
            _elapsed += slice; seconds -= slice;
            if (direction == 0)
                _position = _origin + (_step - _origin) * (1 - Math.Pow(1 - Math.Min(1, _elapsed / duration), 3));
            else if (_elapsed < .045)
                _position = _origin + (_step - _origin) * Math.Pow(_elapsed / .045, 3);
            else
                _position = _step + direction * .045 * Math.Exp(-45 * (_elapsed - .045)) * Math.Cos(100 * (_elapsed - .045));
            if (direction != 0 && !_impacted && _elapsed >= .045)
            { _impacted = true; _seated = _step; Engaged?.Invoke(_step); }
            if (_elapsed < duration - .0000001) continue;
            _position = _seated = _step; IsMoving = false;
            if (_seated != _gear) StartStep();
            else if (_dragging) _position = Math.Clamp(_gear + _preload, 1, 4);
        }
    }
}
