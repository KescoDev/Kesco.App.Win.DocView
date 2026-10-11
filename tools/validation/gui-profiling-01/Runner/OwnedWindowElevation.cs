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
    internal static int SelfTest()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            System.Windows.Window? view = null;
            try
            {
                view = new System.Windows.Window { Left = -10000, Top = -10000, Width = 120, Height = 80, ShowActivated = false, Title = "Owned elevation validation" };
                view.Show();
                var handle = new System.Windows.Interop.WindowInteropHelper(view).Handle;
                using var process = Process.GetCurrentProcess(); long start = process.StartTime.ToUniversalTime().Ticks;
                bool Topmost() => (GetWindowLong(handle, -20) & 8) != 0;
                if (Topmost()) throw new InvalidOperationException("Unexpected initial topmost style");
                try { using var scope = new OwnedWindowElevation(process, start, handle); if (!Topmost()) throw new InvalidOperationException("Elevation did not apply"); throw new ApplicationException("Injected gesture failure"); }
                catch (ApplicationException) { }
                if (Topmost()) throw new InvalidOperationException("Failure path did not restore style");
                bool rejected = false;
                try { using var invalid = new OwnedWindowElevation(process, start + 1, handle); }
                catch (InvalidOperationException) { rejected = true; }
                if (!rejected || Topmost()) throw new InvalidOperationException("Invalid owner admitted or changed style");
                view.Topmost = true;
                using (var scope = new OwnedWindowElevation(process, start, handle)) if (!scope.OriginalTopmost || !Topmost()) throw new InvalidOperationException("Existing topmost state lost");
                if (!Topmost()) throw new InvalidOperationException("Existing topmost style not preserved");
            }
            catch (Exception error) { failure = error; }
            finally { view?.Close(); System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        if (!thread.Join(15000)) throw new TimeoutException("Owned elevation self-test deadline");
        if (failure is not null) throw new InvalidOperationException("Owned elevation self-test failed", failure);
        Console.WriteLine("PASS actual own HWND style restoration on exception, stale owner rejection and preservation of prior topmost style"); return 0;
    }
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll", SetLastError = true)] static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
}
