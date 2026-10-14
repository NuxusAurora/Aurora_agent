namespace ClearDesk.Desktop;

// Local presentation timing only; never reads or changes conversation state.
internal sealed class IdleHintSchedule(TimeProvider? time = null)
{
    internal static readonly TimeSpan IdleDelay = TimeSpan.FromMinutes(5);
    internal static readonly TimeSpan DisplayDuration = TimeSpan.FromSeconds(12);
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private long _lastActivity = (time ?? TimeProvider.System).GetTimestamp();
    private long _shownAt;
    private bool _shownThisIdle;
    private int _nextHint;
    internal string? Current { get; private set; }

    internal void Activity()
    {
        _lastActivity = _time.GetTimestamp();
        _shownThisIdle = false;
        Current = null;
    }

    internal string? Poll(bool available)
    {
        if (!available) { Activity(); return null; }
        if (Current is not null && _time.GetElapsedTime(_shownAt) >= DisplayDuration) Current = null;
        if (_shownThisIdle || _time.GetElapsedTime(_lastActivity) < IdleDelay) return Current;
        _shownThisIdle = true;
        _shownAt = _time.GetTimestamp();
        Current = _nextHint switch
        {
            0 => "新开对话更省 Token",
            1 => "我可以创建全新小组件",
            _ => "小提示不会消耗 Token"
        };
        _nextHint = (_nextHint + 1) % 3;
        return Current;
    }
}
