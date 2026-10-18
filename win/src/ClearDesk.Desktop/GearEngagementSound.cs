using System.Runtime.InteropServices;

namespace ClearDesk.Desktop;

// Owns the pinned, preloaded wave for the entire async native playback lifetime.
// This cue uses the app audio session and never falls back to the Windows beep.
internal sealed class GearEngagementSound : IDisposable
{
    private GCHandle _wave = GCHandle.Alloc(MechanicalClickWave.Create(), GCHandleType.Pinned);
    private bool _played;
    internal bool Play()
    {
        if (!_wave.IsAllocated) return false;
        var result = PlaySound(_wave.AddrOfPinnedObject(), IntPtr.Zero, 0x0004 | 0x0001 | 0x0002); // MEMORY | ASYNC | NODEFAULT
        _played |= result;
        return result;
    }
    public void Dispose()
    {
        if (!_wave.IsAllocated) return;
        if (_played) PlaySound(IntPtr.Zero, IntPtr.Zero, 0);
        _wave.Free();
    }
    [DllImport("winmm.dll", EntryPoint = "PlaySoundW", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PlaySound(IntPtr sound, IntPtr module, uint flags);
}
