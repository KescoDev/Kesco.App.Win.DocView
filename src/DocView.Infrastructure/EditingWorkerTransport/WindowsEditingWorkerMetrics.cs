using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace DocView.Infrastructure;

/// <summary>Non-sensitive high-water memory and CPU evidence for one completely exited owned imaging worker.</summary>
internal readonly record struct EditingWorkerMetrics(long PeakWorkingSetBytes, long PeakCommittedBytes, long CpuMs);

/// <summary>Reads actual Windows counters once through the transport's retained process handle, without a sampler or timer.</summary>
/// <remarks>EditingWorkerTransport calls this only for Debug diagnostics, after finite exit/cleanup and
/// before disposing its Process. The borrowed handle remains owned by that Process. Unsupported platforms,
/// unavailable counters and denied queries return null; telemetry never changes native output acceptance.
/// Peak working set is resident memory, peak commit is committed process memory; neither is managed-only
/// allocation or a whole-application peak. See the linked native API in document-editor-acceptance.md.</remarks>
internal static class WindowsEditingWorkerMetrics
{
    /// <summary>Returns optional actual exited-worker evidence; the caller owns lifetime and observes native operation errors separately.</summary>
    internal static EditingWorkerMetrics? ReadExited(Process process)
    {
        if (!OperatingSystem.IsWindows()) return null;
        try { return process.HasExited ? ReadWindows(process) : null; }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception or
            NotSupportedException or OverflowException or ObjectDisposedException)
        { return null; }
    }

    [SupportedOSPlatform("windows")]
    private static EditingWorkerMetrics? ReadWindows(Process process)
    {
        var counters = new ProcessMemoryCounters { Size = (uint)Marshal.SizeOf<ProcessMemoryCounters>() };
        if (!GetProcessMemoryInfo(process.SafeHandle, ref counters, counters.Size)) return null;
        long resident = checked((long)counters.PeakWorkingSetSize), commit = checked((long)counters.PeakPagefileUsage);
        long cpu = checked((long)process.TotalProcessorTime.TotalMilliseconds);
        return resident > 0 && commit > 0 && cpu >= 0 ? new(resident, commit, cpu) : null;
    }

    /// <summary>Pointer-sized PROCESS_MEMORY_COUNTERS ABI; unused fields remain present to preserve native alignment on x86/x64.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessMemoryCounters
    {
        internal uint Size, PageFaultCount;
        internal nuint PeakWorkingSetSize, WorkingSetSize, QuotaPeakPagedPoolUsage, QuotaPagedPoolUsage,
            QuotaPeakNonPagedPoolUsage, QuotaNonPagedPoolUsage, PagefileUsage, PeakPagefileUsage;
    }

    [SupportedOSPlatform("windows")]
    [DllImport("kernel32.dll", EntryPoint = "K32GetProcessMemoryInfo", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetProcessMemoryInfo(SafeProcessHandle process, ref ProcessMemoryCounters counters, uint size);
}
