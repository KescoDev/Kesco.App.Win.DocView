using System.Diagnostics;
using System.Runtime.InteropServices;

// External WM_NULL response probe: measures message-pump response, not render/input latency.
// A slow SQL/SMB operation alone is not evidence of a blocked Dispatcher.
sealed class UiResponsivenessProbe : IDisposable
{
    readonly CancellationTokenSource stop = new();
    readonly Task worker;
    readonly List<Sample> samples = [];
    public UiResponsivenessProbe(Process owner)
    {
        worker = Task.Run(async () =>
        {
            while (!stop.IsCancellationRequested)
            {
                if (owner.HasExited) break;
                owner.Refresh();
                var hwnd = owner.MainWindowHandle;
                if (hwnd != IntPtr.Zero)
                {
                    long start = Stopwatch.GetTimestamp();
                    bool replied = SendMessageTimeout(hwnd, 0, UIntPtr.Zero, IntPtr.Zero, 0x2, 250, out _) != IntPtr.Zero;
                    samples.Add(new(start, Stopwatch.GetElapsedTime(start).TotalMilliseconds, replied));
                }
                try { await Task.Delay(100, stop.Token); } catch (OperationCanceledException) { break; }
            }
        });
    }
    public IReadOnlyList<Sample> Samples => samples;
    public void Dispose() { stop.Cancel(); worker.GetAwaiter().GetResult(); stop.Dispose(); }
    public sealed record Sample(long StartTicks, double Milliseconds, bool Replied);
    [DllImport("user32.dll", SetLastError = true)]
    static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint message, UIntPtr wparam, IntPtr lparam, uint flags, uint timeout, out UIntPtr result);
}
