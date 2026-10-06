using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

namespace DocView.BrowserEvaluation.Supervision;

/// <summary>Independent finite supervisor for only this experiment; kill-on-close job owns all native browser descendants.</summary>
/// <remarks>No global process names are killed. Native runtime creation starts only after job admission gate.
/// 100 ms process samples report simultaneous working/private memory; TCP metadata sampling never reads content.
/// First-run means fresh profile/process, not purged OS disk cache. No machine policies are modified.</remarks>
internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        if (args.Length != 4 || !Regex.IsMatch(args[1], "^[a-z0-9-]{1,40}$") || !Regex.IsMatch(args[2], "^[a-z0-9-]{1,40}$") ||
            !int.TryParse(args[3], out int count) || count is < 1 or > 3) return 2;
        string root = FindRoot(); string output = Path.Combine(root, ".local", "runs", args[1]);
        if (Directory.Exists(output)) return 2;
        Directory.CreateDirectory(output);
        using var job = new OwnedJob();
        var startInfo = new ProcessStartInfo(Path.Combine(root, ".local", "publish-webview", "Evaluation.Harness.exe"))
        { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = root };
        foreach (string arg in args) startInfo.ArgumentList.Add(arg);
        // The harness does not accept machine/user browser overrides from this parent's environment.
        foreach (string key in startInfo.Environment.Keys.Where(k => k.StartsWith("WEBVIEW2_", StringComparison.OrdinalIgnoreCase)).ToArray()) startInfo.Environment.Remove(key);
        using var child = Process.Start(startInfo) ?? throw new InvalidOperationException("LaunchFailed");
        try { job.Assign(child); }
        catch { child.Kill(entireProcessTree: true); await child.WaitForExitAsync(); throw; }
        await File.WriteAllTextAsync(Path.Combine(output, "gate"), "owned");
        long peakWorking = 0, peakPrivate = 0; int maxProcesses = 0, samples = 0, loopback = 0, other = 0;
        bool deadline = false; var seen = new HashSet<int>(); var watch = Stopwatch.StartNew();
        TimeSpan budget = TimeSpan.FromSeconds(args[0] == "hang" ? 8 : 60);
        while (!child.HasExited && watch.Elapsed < budget)
        {
            int[] members = job.Members(); long working = 0, memory = 0;
            foreach (int pid in members)
            {
                seen.Add(pid);
                try { using var process = Process.GetProcessById(pid); working += process.WorkingSet64; memory += process.PrivateMemorySize64; }
                catch (Exception error) when (error is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
            }
            peakWorking = Math.Max(peakWorking, working); peakPrivate = Math.Max(peakPrivate, memory); maxProcesses = Math.Max(maxProcesses, members.Length); samples++;
            var tcp = TcpObservation.Count(members); loopback += tcp.Loopback; other += tcp.Other;
            await Task.Delay(100);
        }
        if (!child.HasExited) { deadline = true; job.Terminate(); }
        await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
        // Close remaining descendants by ownership, including a renderer that outlives the host's clean exit.
        int remainingBeforeCleanup = job.Members().Length;
        job.Terminate();
        var drain = Stopwatch.StartNew();
        while (job.Members().Length != 0 && drain.Elapsed < TimeSpan.FromSeconds(5)) await Task.Delay(50);
        bool clean = job.Members().Length == 0;
        var result = new
        {
            scenario = args[0],
            views = count,
            childExit = child.ExitCode,
            deadline,
            clean,
            remainingBeforeCleanup,
            elapsedMs = watch.Elapsed.TotalMilliseconds,
            peakWorkingBytes = peakWorking,
            peakPrivateBytes = peakPrivate,
            maxProcesses,
            distinctProcesses = seen.Count,
            samples,
            loopbackTcpRowSamples = loopback,
            nonLoopbackTcpRowSamples = other,
            tcpSampleMeaning = "Repeated IPv4 row counts for current job members; no traffic bodies, TLS inspection or telemetry classification"
        };
        await File.WriteAllTextAsync(Path.Combine(output, "supervisor.json"), JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine(JsonSerializer.Serialize(result));
        return clean && (args[0] == "hang" ? deadline : !deadline && child.ExitCode == 0) ? 0 : child.ExitCode == 3 && clean ? 3 : 1;
    }
    private static string FindRoot()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Core", "Evaluation.Core.csproj"))) return dir.FullName;
        throw new InvalidOperationException("ExperimentRootMissing");
    }
}

/// <summary>One native job, maximum 32 processes/1 GiB committed memory, closed only by this supervisor.</summary>
internal sealed class OwnedJob : IDisposable
{
    private readonly SafeFileHandle handle;
    internal OwnedJob()
    {
        handle = CreateJobObject(IntPtr.Zero, null); if (handle.IsInvalid) throw new System.ComponentModel.Win32Exception();
        var info = new ExtendedLimits(); info.Basic.Flags = 0x2000 | 0x8 | 0x200; info.Basic.ActiveProcessLimit = 32; info.JobMemory = 1024u * 1024u * 1024u;
        int size = Marshal.SizeOf<ExtendedLimits>(); IntPtr buffer = Marshal.AllocHGlobal(size);
        try { Marshal.StructureToPtr(info, buffer, false); if (!SetInformationJobObject(handle, 9, buffer, (uint)size)) throw new System.ComponentModel.Win32Exception(); }
        catch { handle.Dispose(); throw; }
        finally { Marshal.FreeHGlobal(buffer); }
    }
    internal void Assign(Process process) { if (!AssignProcessToJobObject(handle, process.Handle)) throw new System.ComponentModel.Win32Exception(); }
    internal int[] Members()
    {
        const int bytes = 8 + 32 * 8; IntPtr buffer = Marshal.AllocHGlobal(bytes);
        try
        {
            if (!QueryInformationJobObject(handle, 3, buffer, bytes, IntPtr.Zero)) throw new System.ComponentModel.Win32Exception();
            int count = Marshal.ReadInt32(buffer, 4); if (count is < 0 or > 32) throw new InvalidOperationException("JobBound");
            return Enumerable.Range(0, count).Select(i => checked((int)Marshal.ReadInt64(buffer, 8 + 8 * i))).ToArray();
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }
    internal void Terminate() { if (!TerminateJobObject(handle, 1)) throw new System.ComponentModel.Win32Exception(); }
    public void Dispose() => handle.Dispose();
    [StructLayout(LayoutKind.Sequential)] private struct BasicLimits { public long ProcessTime, JobTime; public uint Flags; public nuint Minimum, Maximum; public uint ActiveProcessLimit; public nuint Affinity; public uint Priority, Scheduling; }
    [StructLayout(LayoutKind.Sequential)] private struct IoCounters { public ulong ReadOps, WriteOps, OtherOps, ReadBytes, WriteBytes, OtherBytes; }
    [StructLayout(LayoutKind.Sequential)] private struct ExtendedLimits { public BasicLimits Basic; public IoCounters Io; public nuint ProcessMemory, JobMemory, PeakProcess, PeakJob; }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern SafeFileHandle CreateJobObject(IntPtr attributes, string? name);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetInformationJobObject(SafeFileHandle job, int type, IntPtr info, uint size);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool AssignProcessToJobObject(SafeFileHandle job, IntPtr process);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool QueryInformationJobObject(SafeFileHandle job, int type, IntPtr info, int size, IntPtr length);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool TerminateJobObject(SafeFileHandle job, uint code);
}

/// <summary>Short IPv4 process-owned endpoint metadata observation; absent rows do not prove zero telemetry.</summary>
internal static class TcpObservation
{
    internal static (int Loopback, int Other) Count(int[] processes)
    {
        int size = 0; uint first = GetExtendedTcpTable(IntPtr.Zero, ref size, false, 2, 5, 0);
        if (first != 122 || size is < 4 or > 16 * 1024 * 1024) return (0, 0);
        IntPtr buffer = Marshal.AllocHGlobal(size);
        try
        {
            if (GetExtendedTcpTable(buffer, ref size, false, 2, 5, 0) != 0) return (0, 0);
            int rows = Marshal.ReadInt32(buffer), loopback = 0, other = 0;
            if (rows < 0 || 4L + rows * 24L > size) return (0, 0);
            for (int i = 0; i < rows; i++)
            {
                int offset = 4 + i * 24;
                if (!processes.Contains(Marshal.ReadInt32(buffer, offset + 20))) continue;
                uint remote = unchecked((uint)Marshal.ReadInt32(buffer, offset + 12));
                if (remote == 0) continue;
                if ((remote & 0xff) == 127) loopback++; else other++;
            }
            return (loopback, other);
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }
    [DllImport("iphlpapi.dll")] private static extern uint GetExtendedTcpTable(IntPtr table, ref int size, bool order, int family, int tableClass, uint reserved);
}
