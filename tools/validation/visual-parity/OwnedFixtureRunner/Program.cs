using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

// Only this newly created suspended process and its non-breakaway job tree are owned.
internal static class Program
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };
    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private static readonly List<object> Observations = [];
    private static readonly HashSet<long> ObservedPids = [];
    private static string output = "";
    private static int rootPid;
    private static bool assigned, resumed, forced, timedOut, rootExited, drainCompleted;
    private static bool inventoryComplete = true;
    private static uint? rootExitCode;
    private static string cleanupReason = "None";

    private static int Main(string[] args)
    {
        KernelHandle? job = null, process = null, thread = null;
        Request? request = null;
        string executable = "", sha = "";
        DateTime? rootStarted = null;
        NativeMainPolicy.Validation? native = null;
        NativeMainPolicy.BindingStatus? binding = null;
        try
        {
            if (!Environment.Is64BitProcess) throw new PlatformNotSupportedException("64-bit runner required.");
            if (args.Length != 1) throw new ArgumentException("OwnedFixtureRunner <absolute-root-owned-request.json>");
            request = JsonSerializer.Deserialize<Request>(File.ReadAllText(QaPath(args[0])), Json) ?? throw new InvalidDataException("Missing request.");
            if (request.SchemaVersion != 1 || request.DeadlineSeconds is < 30 or > 180 || request.Arguments is null || request.Arguments.Any(x => x is null || x.Contains('\0')))
                throw new ArgumentException("Schema v1, structured non-null arguments, deadline 30..180 required.");
            output = QaPath(request.OutputDirectory);
            if (Directory.Exists(output) || File.Exists(output)) throw new IOException("New root-owned output directory required.");
            Directory.CreateDirectory(output);
            if (request.TargetKind is not ("Fixture" or "NativeMain")) throw new ArgumentException("Unknown explicit target kind.");
            executable = request.TargetKind == "NativeMain" ? NativeMainPolicy.ValidateExecutable(request.FixtureExecutable) : ValidateExecutable(request.FixtureExecutable);
            if (request.TargetKind == "NativeMain") native = NativeMainPolicy.Validate(executable, request.Arguments,
                request.NativePreflightFile, request.NativePreflightSha256, request.BundleManifestFile, request.BundleManifestSha256);
            if (native is not null && File.Exists(NativeMainPolicy.QaPath(request.PrimaryUiBindingFile ?? ""))) throw new IOException("Primary UI binding must be a new root-owned receipt.");
            if (!Regex.IsMatch(request.FixtureSha256 ?? "", "^[A-Fa-f0-9]{64}$")) throw new ArgumentException("Mandatory exact fixture SHA256 required.");
            // Keep the approved helper image read-open, without write/delete sharing, across creation/execution.
            using var imagePin = new FileStream(executable, FileMode.Open, FileAccess.Read, FileShare.Read);
            sha = Convert.ToHexString(SHA256.HashData(imagePin));
            if (!sha.Equals(request.FixtureSha256, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Fixture SHA256 mismatch.");
            string commandLine = string.Join(" ", new[] { executable }.Concat(request.Arguments).Select(QuoteArgument));
            if (commandLine.Length >= 32767) throw new ArgumentException("Win32 command line exceeds limit.");
            job = CreateJobObjectW(IntPtr.Zero, null);
            RequireHandle(job, "CreateJobObject");
            var limits = new EXTENDED_LIMIT_INFORMATION { Basic = new BASIC_LIMIT_INFORMATION { LimitFlags = 0x2000 } }; // KILL_ON_JOB_CLOSE; no breakaway flags.
            if (!SetInformationJobObject(job, 9, ref limits, (uint)Marshal.SizeOf<EXTENDED_LIMIT_INFORMATION>())) ThrowNative("Set kill-on-close job limit");
            var startup = new STARTUPINFO { Size = (uint)Marshal.SizeOf<STARTUPINFO>(), Flags = 1, ShowWindow = 1 }; // Explicitly authorized real fixture visible; runner has no window.
            if (native is not null) NativeMainPolicy.Recheck(native); // No connection/forwarding/foreground grant.
            if (!CreateProcessW(executable, new StringBuilder(commandLine), IntPtr.Zero, IntPtr.Zero, false, 0x00000004,
                IntPtr.Zero, Path.GetDirectoryName(executable)!, ref startup, out var created)) ThrowNative("Create suspended owned fixture");
            process = new KernelHandle(created.Process); thread = new KernelHandle(created.Thread); rootPid = checked((int)created.ProcessId);
            if (!GetProcessTimes(process, out var creationTime, out _, out _, out _)) ThrowNative("Read owned process start time");
            rootStarted = DateTime.FromFileTimeUtc(creationTime);
            if (!AssignProcessToJobObject(job, process)) ThrowNative("Assign suspended fixture to owned job");
            assigned = true;
            if (!IsProcessInJob(process, job, out bool inJob) || !inJob) throw new InvalidOperationException("Suspended fixture job membership not confirmed.");
            if (native is not null) NativeMainPolicy.Recheck(native, rootPid); // Only this exact newly created suspended PID is excluded.
            uint previousCount = ResumeThread(thread);
            if (previousCount != 1) throw new InvalidOperationException("Expected exactly one suspension before first resume; observed " + previousCount + ".");
            resumed = true;
            thread.Dispose(); thread = null;
            var first = Observe(job, "AfterResume");
            using var self = Process.GetCurrentProcess();
            Write("owner.json", new { SchemaVersion = 1, Purpose = native is null ? "A66_ROOT_OWNED_FIXTURE_TREE" : "A66_ROOT_OWNED_NATIVE_MAIN_TREE", RootCreatedProcess = true,
                request.TargetKind, NativeValidation = native, request.PrimaryUiBindingFile,
                Pid = rootPid, ProcessStartedUtc = rootStarted, Executable = executable, FixtureSha256 = sha,
                request.Arguments, RunnerPid = Environment.ProcessId, RunnerStartedUtc = self.StartTime.ToUniversalTime(),
                JobAssignedBeforeResume = assigned, JobMembershipConfirmedBeforeResume = true, KillOnJobClose = true,
                HandleInheritance = false, BreakawayAllowed = false, Environment = "Inherited unchanged", WorkingDirectory = Path.GetDirectoryName(executable),
                WindowVisibility = "SW_SHOWNORMAL requested; actual HWND/visibility requires fixture ready and desktop observation",
                request.DeadlineSeconds, DeadlineStarts = "Runner entry before startup", ElapsedMs = Clock.ElapsedMilliseconds,
                ActiveJobProcesses = first.ActiveProcesses, ActiveJobPids = first.Pids, OutputDirectory = output });

            while (Clock.Elapsed < TimeSpan.FromSeconds(request.DeadlineSeconds))
            {
                uint wait = WaitForSingleObject(process, 100);
                if (wait == 0) { rootExited = true; ReadExitCode(process); break; }
                if (wait != 0x102) ThrowNative("Wait owned fixture");
                Observe(job, "Running");
            }
            if (!rootExited)
            {
                timedOut = true; ForceJob(job, "RootDeadlineExpired");
            }
            else
            {
                // Natural fixture exit does not prove child decoder/export workers have exited.
                var drain = Stopwatch.StartNew();
                while (drain.Elapsed < TimeSpan.FromSeconds(5) && Clock.Elapsed < TimeSpan.FromSeconds(request.DeadlineSeconds))
                {
                    if (Observe(job, "NaturalRootExitDrain").ActiveProcesses == 0) { drainCompleted = true; break; }
                    Thread.Sleep(50);
                }
                if (!drainCompleted)
                {
                    if (Clock.Elapsed >= TimeSpan.FromSeconds(request.DeadlineSeconds)) timedOut = true;
                    ForceJob(job, timedOut ? "TreeDeadlineExpiredDuringDrain" : "ChildrenRemainAfterFiveSecondDrain");
                }
            }
            if (forced) BoundedCleanupObservation(job, process);
            var final = Observe(job, "BeforeJobClose");
            if (native is not null) binding = NativeMainPolicy.CheckBinding(request.PrimaryUiBindingFile!, rootPid, rootStarted!.Value, native);
            bool complete = rootExited && rootExitCode == 0 && drainCompleted && !forced && !timedOut && final.ActiveProcesses == 0 && inventoryComplete && (binding?.Valid ?? true);
            WriteResult(complete ? "OWNED_TREE_EXITED_REQUIRES_REVIEW" : "INCOMPLETE_OR_FAILED", null, final);
            return complete ? 0 : 2;
        }
        catch (Exception error)
        {
            if (process is not null && !process.IsInvalid)
            {
                if (assigned && job is not null && !job.IsInvalid)
                {
                    try { ForceJob(job, "StartupOrSupervisorFailure"); BoundedCleanupObservation(job, process); } catch (Exception cleanup) { Observations.Add(new { Phase = "CleanupFailure", Error = cleanup.ToString() }); }
                }
                else
                {
                    // Assignment failure: this is still our exact newly created, never-resumed process handle.
                    forced = true; cleanupReason = "TerminateOnlyOwnUnassignedSuspendedProcess";
                    bool terminated = TerminateProcess(process, 79); uint terminationError = (uint)Marshal.GetLastWin32Error();
                    uint wait = WaitForSingleObject(process, 1000);
                    Observations.Add(new { Phase = "OwnSuspendedProcessCleanup", Terminated = terminated, Error = terminationError, Wait = wait });
                }
            }
            if (output.Length != 0 && Directory.Exists(output)) WriteResult("INCOMPLETE_OR_FAILED", error.ToString(), null);
            return 2;
        }
        finally
        {
            // Last job handle close guarantees termination of only the contained newly-owned tree,
            // including when the runner itself is externally terminated by its root coordinator.
            thread?.Dispose(); process?.Dispose(); job?.Dispose();
        }

        void WriteResult(string status, string? error, JobState? final)
        {
            Write("result.json", new { SchemaVersion = 1, Status = status, Error = error, RootPid = rootPid,
                RootProcessStartedUtc = rootStarted, Executable = executable, FixtureSha256 = sha, Arguments = request?.Arguments,
                TargetKind = request?.TargetKind, NativeValidation = native, PrimaryUiBinding = binding,
                JobAssignedBeforeResume = assigned, Resumed = resumed, KillOnJobClose = true, RootNaturalExitObserved = rootExited,
                RootExitCode = rootExitCode, TimedOut = timedOut, CleanupForced = forced, CleanupReason = cleanupReason,
                NaturalTreeDrainCompleted = drainCompleted, FinalJob = final, ObservedJobPids = ObservedPids.Order().ToArray(),
                PidInventoryComplete = inventoryComplete, Observations, ElapsedMs = Clock.ElapsedMilliseconds,
                BehavioralAcceptance = "OPEN; lifecycle evidence is not GUI/native pipeline PASS", FinishedUtc = DateTime.UtcNow });
        }
    }

    private static void BoundedCleanupObservation(KernelHandle job, KernelHandle process)
    {
        var cleanup = Stopwatch.StartNew();
        while (cleanup.Elapsed < TimeSpan.FromSeconds(2))
        {
            if (Observe(job, "AfterForcedCleanup").ActiveProcesses == 0) break;
            Thread.Sleep(50);
        }
        if (WaitForSingleObject(process, 0) == 0) ReadExitCode(process);
    }
    private static void ReadExitCode(KernelHandle process)
    {
        if (!GetExitCodeProcess(process, out uint exitCode)) ThrowNative("Read owned root exit code");
        rootExitCode = exitCode;
    }
    private static void ForceJob(KernelHandle job, string reason)
    {
        forced = true; cleanupReason = reason;
        if (!TerminateJobObject(job, 78)) ThrowNative("Terminate only owned job tree");
        Observations.Add(new { Phase = "TerminateOwnedJob", Reason = reason, ElapsedMs = Clock.ElapsedMilliseconds });
    }
    private static JobState Observe(KernelHandle job, string phase)
    {
        if (!QueryInformationJobObject(job, 1, out ACCOUNTING accounting, (uint)Marshal.SizeOf<ACCOUNTING>(), IntPtr.Zero)) ThrowNative("Query owned job accounting");
        long[] pids = [];
        // More than 4096 simultaneous fixture processes is diagnostic failure, never foreign enumeration.
        int bytes = 8 + 4096 * IntPtr.Size;
        IntPtr buffer = Marshal.AllocHGlobal(bytes);
        try
        {
            if (QueryInformationJobObjectRaw(job, 3, buffer, (uint)bytes, IntPtr.Zero))
            {
                uint count = unchecked((uint)Marshal.ReadInt32(buffer, 4));
                if (count > 4096) throw new InvalidDataException("Owned job PID inventory exceeds bound.");
                pids = Enumerable.Range(0, (int)count).Select(i => Marshal.ReadIntPtr(buffer, 8 + i * IntPtr.Size).ToInt64()).ToArray();
                foreach (long pid in pids) ObservedPids.Add(pid);
            }
            else { inventoryComplete = false; Observations.Add(new { Phase = "PidInventoryUnavailable", Error = Marshal.GetLastWin32Error(), ElapsedMs = Clock.ElapsedMilliseconds }); }
        }
        finally { Marshal.FreeHGlobal(buffer); }
        var state = new JobState(accounting.TotalProcesses, accounting.ActiveProcesses, accounting.TotalTerminatedProcesses, pids, pids.Where(pid => pid != rootPid).ToArray());
        // Retain changed lifecycle states rather than unbounded per-tick duplicates.
        string signature = phase + ":" + accounting.TotalProcesses + ":" + accounting.ActiveProcesses + ":" + string.Join(",", pids);
        if (signature != lastSignature) { Observations.Add(new { Phase = phase, ElapsedMs = Clock.ElapsedMilliseconds, Job = state }); lastSignature = signature; }
        return state;
    }
    private static string lastSignature = "";
    private static string QaPath(string path)
    {
        if (!Path.IsPathFullyQualified(path)) throw new ArgumentException("Absolute root-owned QA paths required.");
        string full = Path.GetFullPath(path);
        if (!Regex.IsMatch(full, @"^C:\\Dev\\StandRecovery-[^\\]+\\", RegexOptions.IgnoreCase)) throw new ArgumentException("Only C:\\Dev\\StandRecovery-* QA paths allowed.");
        RejectReparseAncestors(full);
        return full;
    }
    private static string ValidateExecutable(string path)
    {
        if (!Path.IsPathFullyQualified(path)) throw new ArgumentException("Absolute fixture executable required.");
        string full = Path.GetFullPath(path);
        RejectReparseAncestors(full);
        string name = Path.GetFileName(full);
        if (name.Equals("FixtureHost.exe", StringComparison.OrdinalIgnoreCase))
        {
            for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
                if (d.Name == "OwnedFixtureRunner")
                {
                    string allowed = Path.Combine(d.Parent!.FullName, "FixtureHost", "bin") + Path.DirectorySeparatorChar;
                    if (full.StartsWith(allowed, StringComparison.OrdinalIgnoreCase)) return full;
                    break;
                }
            throw new ArgumentException("FixtureHost must be the sibling diagnostic project's bin executable.");
        }
        if (!Regex.IsMatch(name, "^Legacy[A-Za-z0-9]*Fixture(?:[-v0-9]*)?\\.exe$", RegexOptions.IgnoreCase)) throw new ArgumentException("Only explicitly allowed FixtureHost.exe or Legacy*Fixture.exe helper images.");
        return QaPath(full);
    }
    private static void RejectReparseAncestors(string path)
    {
        for (string? current = path; !string.IsNullOrEmpty(current); current = Path.GetDirectoryName(current))
            if ((Directory.Exists(current) || File.Exists(current)) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new ArgumentException("Reparse paths are not accepted for owned launch or evidence.");
    }
    private static string QuoteArgument(string value)
    {
        // Win32 CRT quoting: backslashes preceding a quote/end-of-argument are doubled.
        var result = new StringBuilder("\""); int slashes = 0;
        foreach (char c in value)
        {
            if (c == '\\') { slashes++; continue; }
            if (c == '"') { result.Append('\\', slashes * 2 + 1).Append('"'); slashes = 0; continue; }
            result.Append('\\', slashes).Append(c); slashes = 0;
        }
        return result.Append('\\', slashes * 2).Append('"').ToString();
    }
    private static void Write(string name, object data)
    {
        string destination = Path.Combine(output, name), temp = destination + ".new";
        File.WriteAllText(temp, JsonSerializer.Serialize(data, Json)); File.Move(temp, destination);
    }
    private static void RequireHandle(KernelHandle handle, string action) { if (handle.IsInvalid) ThrowNative(action); }
    private static void ThrowNative(string action) => throw new Win32Exception(Marshal.GetLastWin32Error(), action);
    private sealed record Request(int SchemaVersion, string FixtureExecutable, string FixtureSha256, string[] Arguments, string OutputDirectory, int DeadlineSeconds = 150,
        string TargetKind = "Fixture", string? NativePreflightFile = null, string? NativePreflightSha256 = null, string? BundleManifestFile = null, string? BundleManifestSha256 = null, string? PrimaryUiBindingFile = null);
    private sealed record JobState(uint TotalProcesses, uint ActiveProcesses, uint TotalTerminatedProcesses, long[] Pids, long[] ActiveChildrenPids);
    private sealed class KernelHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        public KernelHandle() : base(true) { }
        public KernelHandle(IntPtr value) : base(true) { SetHandle(value); }
        protected override bool ReleaseHandle() => CloseHandle(handle);
    }
    [StructLayout(LayoutKind.Sequential)] private struct BASIC_LIMIT_INFORMATION { public long ProcessTime, JobTime; public uint LimitFlags; public UIntPtr MinWorkingSet, MaxWorkingSet; public uint ActiveProcessLimit; public UIntPtr Affinity; public uint PriorityClass, SchedulingClass; }
    [StructLayout(LayoutKind.Sequential)] private struct IO_COUNTERS { public ulong ReadOps, WriteOps, OtherOps, ReadBytes, WriteBytes, OtherBytes; }
    [StructLayout(LayoutKind.Sequential)] private struct EXTENDED_LIMIT_INFORMATION { public BASIC_LIMIT_INFORMATION Basic; public IO_COUNTERS Io; public UIntPtr ProcessMemory, JobMemory, PeakProcessMemory, PeakJobMemory; }
    [StructLayout(LayoutKind.Sequential)] private struct ACCOUNTING { public long TotalUserTime, TotalKernelTime, PeriodUserTime, PeriodKernelTime; public uint PageFaults, TotalProcesses, ActiveProcesses, TotalTerminatedProcesses; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] private struct STARTUPINFO { public uint Size; public string? Reserved, Desktop, Title; public uint X, Y, XSize, YSize, XChars, YChars, FillAttribute, Flags; public ushort ShowWindow, ReservedSize; public IntPtr ReservedData, Input, Output, Error; }
    [StructLayout(LayoutKind.Sequential)] private struct PROCESS_INFORMATION { public IntPtr Process, Thread; public uint ProcessId, ThreadId; }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern KernelHandle CreateJobObjectW(IntPtr attributes, string? name);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetInformationJobObject(KernelHandle job, int infoClass, ref EXTENDED_LIMIT_INFORMATION info, uint length);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool CreateProcessW(string application, StringBuilder commandLine, IntPtr processAttributes, IntPtr threadAttributes, bool inheritHandles, uint flags, IntPtr environment, string currentDirectory, ref STARTUPINFO startup, out PROCESS_INFORMATION information);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool AssignProcessToJobObject(KernelHandle job, KernelHandle process);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool IsProcessInJob(KernelHandle process, KernelHandle job, out bool result);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern uint ResumeThread(KernelHandle thread);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern uint WaitForSingleObject(KernelHandle handle, uint milliseconds);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool TerminateProcess(KernelHandle process, uint code);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool TerminateJobObject(KernelHandle job, uint code);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetProcessTimes(KernelHandle process, out long creation, out long exit, out long kernel, out long user);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetExitCodeProcess(KernelHandle process, out uint code);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool QueryInformationJobObject(KernelHandle job, int infoClass, out ACCOUNTING info, uint length, IntPtr returnLength);
    [DllImport("kernel32.dll", EntryPoint = "QueryInformationJobObject", SetLastError = true)] private static extern bool QueryInformationJobObjectRaw(KernelHandle job, int infoClass, IntPtr info, uint length, IntPtr returnLength);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool CloseHandle(IntPtr handle);
}
