using System.Diagnostics;
using System.Runtime.InteropServices;

// Prevent a foreign topmost terminal overlay from receiving physical test input.
// Change only the exact owned HWND and restore its original extended style on every path.
internal sealed class OwnedWindowElevation : IDisposable
{
    readonly Process owner;
    readonly long start;
    readonly IntPtr window;
    readonly bool changed;
    internal bool OriginalTopmost { get; }
    internal OwnedWindowElevation(Process owner, long start, IntPtr window)
    {
        this.owner = owner; this.start = start; this.window = window;
        OwnedInput.Check(owner, start, window, false);
        OriginalTopmost = (GetWindowLong(window, -20) & 8) != 0;
        changed = !OriginalTopmost;
        if (changed && !SetWindowPos(window, new IntPtr(-1), 0, 0, 0, 0, 0x0213))
            throw new InvalidOperationException("OwnedWindowElevationFailed");
    }
    public void Dispose()
    {
        if (!changed || owner.HasExited || !NativeWindows.IsWindow(window)) return;
        OwnedInput.Check(owner, start, window, false);
        if (!SetWindowPos(window, new IntPtr(-2), 0, 0, 0, 0, 0x0213) || (GetWindowLong(window, -20) & 8) != 0)
            throw new RestoreFailedException("MouseGesture", "OwnedWindowElevationRestoreFailed");
    }
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll", SetLastError = true)] static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
}
