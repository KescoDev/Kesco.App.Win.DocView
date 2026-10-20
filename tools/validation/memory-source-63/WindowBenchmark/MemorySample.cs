using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using DocView.Infrastructure;

/// <summary>Samples owned processes and system commit without double-counting shared source pages.</summary>
internal static class MemorySample
{
    internal static object Capture(string stage, IEnumerable<ProcessPageRenderer> renderers, long? sourceBytes)
    {
        using var parent = Process.GetCurrentProcess();
        object Read(Process process) { process.Refresh(); return new { PrivateBytes = process.PrivateMemorySize64, WorkingSetBytes = process.WorkingSet64 }; }
        var workers = new List<object>();
        foreach (var renderer in renderers)
        {
            try
            {
                if (typeof(ProcessPageRenderer).GetField("process", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(renderer) is Process child && !child.HasExited)
                    workers.Add(Read(child));
            }
            catch (InvalidOperationException) { }
        }
        var info = new PerformanceInfo { Size = (uint)Marshal.SizeOf<PerformanceInfo>() };
        bool available = GetPerformanceInfo(ref info, info.Size);
        return new { Stage = stage, Parent = Read(parent), Workers = workers, LogicalSharedSourceBytes = sourceBytes,
            SystemCommitBytes = available ? (long?)checked((long)info.CommitTotal * (long)info.PageSize) : null,
            SystemCommitLimitBytes = available ? (long?)checked((long)info.CommitLimit * (long)info.PageSize) : null };
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PerformanceInfo
    {
        public uint Size;
        public nuint CommitTotal, CommitLimit, CommitPeak, PhysicalTotal, PhysicalAvailable, SystemCache,
            KernelTotal, KernelPaged, KernelNonpaged, PageSize;
        public uint HandleCount, ProcessCount, ThreadCount;
    }
    [DllImport("psapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetPerformanceInfo(ref PerformanceInfo info, uint size);
}
