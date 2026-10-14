using System.Runtime.InteropServices;
using Aurora.Recovery;

namespace ClearDesk.Desktop;

// Settings mutations are independent of WindowsTaskbar's read-only layout watcher.
internal sealed class TaskbarSettings : IRecoveryTarget
{
    [StructLayout(LayoutKind.Sequential)] private struct AppBarData
    { public uint Size; public IntPtr Window; public uint Callback, Edge; public int Left, Top, Right, Bottom; public IntPtr Parameter; }
    [DllImport("shell32.dll")] private static extern UIntPtr SHAppBarMessage(uint message, ref AppBarData data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string className, string? title);
    private static AppBarData Data()
    {
        var window = FindWindow("Shell_TrayWnd", null);
        if (window == IntPtr.Zero) throw new InvalidOperationException("Windows任务栏不可用。");
        return new() { Size = (uint)Marshal.SizeOf<AppBarData>(), Window = window };
    }
    internal static uint ReadState() { var data = Data(); return checked((uint)SHAppBarMessage(4, ref data).ToUInt64()); }
    private static void Write(uint state) { var data = Data(); data.Parameter = new IntPtr(state); SHAppBarMessage(10, ref data); }
    internal static async Task SetAsync(bool enabled, CancellationToken cancellation, RecoveryJournal? recovery = null)
    {
        cancellation.ThrowIfCancellationRequested(); var before = ReadState();
        var next = enabled ? before | 1u : before & ~1u;
        if (before == next) return;
        _ = recovery?.Begin("taskbar:autohide", "任务栏自动隐藏", BitConverter.GetBytes(next), true);
        try
        {
            Write(next);
            for (var attempt = 0; attempt < 20; attempt++)
            {
                cancellation.ThrowIfCancellationRequested();
                if (ReadState() == next) return;
                await Task.Delay(50, cancellation);
            }
            throw new InvalidOperationException("任务栏自动隐藏读回未匹配。");
        }
        catch (Exception error)
        {
            Write(before);
            if (ReadState() != before) throw new InvalidOperationException("任务栏设置未完成，原状态恢复也未确认。", error);
            throw;
        }
    }
    public byte[]? Read(string target) => BitConverter.GetBytes(ReadState());
    public void Restore(string target, byte[]? snapshot)
    {
        if (snapshot is not { Length: 4 }) throw new InvalidOperationException("任务栏恢复快照无效。");
        var state = BitConverter.ToUInt32(snapshot); Write(state);
        if (ReadState() != state) throw new InvalidOperationException("任务栏恢复读回未匹配。");
    }
}
