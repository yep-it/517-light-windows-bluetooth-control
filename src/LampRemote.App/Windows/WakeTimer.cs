using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace LampRemote.Windows;

/// <summary>Wakes a sleeping PC for the daily off time.</summary>
sealed partial class WakeTimer : IDisposable
{
    readonly SafeWaitHandle timer = CreateWaitableTimer(IntPtr.Zero, true, null);
    DateTimeOffset? wakeAt;

    public void Set(DateTimeOffset? at)
    {
        if (at == wakeAt) return;
        wakeAt = at;
        if (at is not { } due) { CancelWaitableTimer(timer); return; }
        long time = due.UtcDateTime.ToFileTimeUtc();
        SetWaitableTimer(timer, ref time, 0, IntPtr.Zero, IntPtr.Zero, resume: true);
    }

    /// <summary>False if the Windows power settings forbid timers to wake the PC.</summary>
    public static bool WakingAllowed()
    {
        Guid sleep = new("238C9FA8-0AAD-41ED-83F4-97BE242C8F20"), wakeTimers = new("BD3B718A-0680-4D9D-8AB2-E1D2B4AC806D");
        if (PowerGetActiveScheme(IntPtr.Zero, out IntPtr scheme) != 0) return true;
        try { return PowerReadACValueIndex(IntPtr.Zero, scheme, ref sleep, ref wakeTimers, out uint value) != 0 || value == 1; }
        finally { Marshal.FreeHGlobal(scheme); } // the same as LocalFree
    }

    public void Dispose() => timer.Dispose();

    [LibraryImport("kernel32.dll", EntryPoint = "CreateWaitableTimerW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeWaitHandle CreateWaitableTimer(IntPtr security, [MarshalAs(UnmanagedType.Bool)] bool manualReset, string? name);
    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWaitableTimer(SafeWaitHandle timer, ref long due, int period, IntPtr routine, IntPtr argument, [MarshalAs(UnmanagedType.Bool)] bool resume);
    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CancelWaitableTimer(SafeWaitHandle timer);
    [LibraryImport("powrprof.dll")]
    private static partial uint PowerGetActiveScheme(IntPtr root, out IntPtr scheme);
    [LibraryImport("powrprof.dll")]
    private static partial uint PowerReadACValueIndex(IntPtr root, IntPtr scheme, ref Guid group, ref Guid setting, out uint value);
}
