using System.Diagnostics;
using System.Runtime.InteropServices;
sealed class AdditionalMemory
{
    private long peakWorking, peakPrivate; private readonly HashSet<int> children = [];
    public long PeakWorking => peakWorking;
    public static List<Process> Children()
    {
        var result = new List<Process>();
        foreach (var process in Process.GetProcessesByName("DocView.Imaging.Worker"))
        {
            try { if (NtQueryInformationProcess(process.Handle, 0, out var info, Marshal.SizeOf<Basic>(), out _) == 0 && info.Parent.ToInt64() == Environment.ProcessId) { result.Add(process); continue; } }
            catch { }
            process.Dispose();
        }
        return result;
    }
    public static int[] ChildIds()
    {
        var processes = Children();
        try { return processes.Select(process => process.Id).ToArray(); }
        finally { foreach (var process in processes) process.Dispose(); }
    }
    public void Sample()
    {
        using var own = Process.GetCurrentProcess(); long working = own.WorkingSet64, committed = own.PrivateMemorySize64;
        foreach (var process in Children()) using (process) try { children.Add(process.Id); working += process.WorkingSet64; committed += process.PrivateMemorySize64; } catch { }
        peakWorking = Math.Max(peakWorking, working); peakPrivate = Math.Max(peakPrivate, committed);
    }
    public object Snapshot() => new { MaximumConcurrentOwnedWorkingSetBytes = peakWorking, MaximumConcurrentOwnedPrivateBytes = peakPrivate, ObservedWorkerIds = children.Order().ToArray(), SamplingMs = 250 };
    [StructLayout(LayoutKind.Sequential)] private struct Basic { public IntPtr Reserved, Peb, Reserved2, Reserved3, Pid, Parent; }
    [DllImport("ntdll.dll")] private static extern int NtQueryInformationProcess(IntPtr process, int information, out Basic result, int length, out int returned);
}
