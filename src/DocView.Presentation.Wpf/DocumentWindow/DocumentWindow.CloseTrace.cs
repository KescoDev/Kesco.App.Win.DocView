using System.Diagnostics;
using System.Windows.Interop;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

internal sealed partial class DocumentWindow
{
    private readonly Guid closeLifecycleId = Guid.NewGuid();
    private readonly long lifecycleStarted = Stopwatch.GetTimestamp();
    private HwndSource? closeTraceSource;
    private long closeTraceHandle;
    internal void TraceClose(string phase, bool cancelled = false)
    {
        try
        {
        using var process = Process.GetCurrentProcess();
        logger.LogDebug(new EventId(1391, "DocumentCloseLifecycle"),
            "Document lifecycle {Phase}: {LifecycleId} {WindowHandle} {ProcessId} {ProcessStartUtcTicks} {SessionId} {MonotonicTicks} {Frequency} {ElapsedMs} {Closing} {AllowClose} {Cancelled}",
            phase, closeLifecycleId, closeTraceHandle, process.Id,
            process.StartTime.ToUniversalTime().Ticks, process.SessionId, Stopwatch.GetTimestamp(), Stopwatch.Frequency,
            Stopwatch.GetElapsedTime(lifecycleStarted).TotalMilliseconds, closing, allowClose, cancelled);
        }
        catch (Exception) { /* Diagnostic failure must never prevent an owned window from closing. */ }
    }
    private void AttachCloseTrace()
    {
        closeTraceSource = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
        closeTraceHandle = closeTraceSource?.Handle.ToInt64() ?? 0;
        closeTraceSource?.AddHook(ObserveCloseMessage); TraceClose("SourceInitialized");
    }
    private IntPtr ObserveCloseMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == 0x0010) TraceClose("WM_CLOSE");
        else if (message == 0x0112 && (wParam.ToInt64() & 0xfff0) == 0xf060) TraceClose("SC_CLOSE");
        return IntPtr.Zero;
    }
}
