using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace DocViewValidation
{
    /// <summary>Reads the actual exit code from an already retained Framework Process handle after its signal.</summary>
    /// <remarks>Framework Process can cache STILL_ACTIVE while observing a process that is exiting.
    /// Caller keeps the Process alive and owns disposal; this method neither opens a PID nor terminates it.</remarks>
    public static class FrameworkProcessExit
    {
        [DllImport("kernel32.dll", SetLastError = true)] private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetExitCodeProcess(IntPtr handle, out uint code);
        public static int Read(Process process)
        {
            IntPtr handle = process.Handle;
            if (WaitForSingleObject(handle, 0) != 0) throw new InvalidOperationException("Retained process exit is not signaled");
            uint code;
            if (!GetExitCodeProcess(handle, out code)) throw Native.Error("GetExitCodeProcess", Marshal.GetLastWin32Error(), 0);
            GC.KeepAlive(process);
            return unchecked((int)code);
        }
    }
    /// <summary>Exact retained instance with only query and synchronization rights; no PID-based cleanup.</summary>
    public sealed class RetainedProcess : IDisposable
    {
        public const uint Access = 0x00101000; // SYNCHRONIZE | PROCESS_QUERY_LIMITED_INFORMATION
        private readonly SafeWaitHandle handle;
        public int Id { get; private set; }
        public long StartTimeUtcTicks { get; private set; }
        public string Executable { get; private set; }
        public bool IdentityKnown { get; private set; }
        public string FailedApi { get; private set; }
        public int IdentityErrorCode { get; private set; }
        internal SafeWaitHandle Handle { get { return handle; } }
        public RetainedProcess(int id)
        {
            Id = id;
            handle = Native.OpenProcess(Access, false, id);
            if (handle.IsInvalid) { int code = Marshal.GetLastWin32Error(); handle.Dispose(); throw Native.Error("OpenProcess", code, Access); }
            try
            {
                long created, exited, kernel, user;
                if (!Native.GetProcessTimes(handle, out created, out exited, out kernel, out user)) throw Native.Error("GetProcessTimes", Marshal.GetLastWin32Error(), Access);
                StartTimeUtcTicks = DateTime.FromFileTimeUtc(created).Ticks;
                int size = 32768;
                var path = new StringBuilder(size);
                if (!Native.QueryFullProcessImageName(handle, 0, path, ref size)) throw Native.Error("QueryFullProcessImageName", Marshal.GetLastWin32Error(), Access);
                Executable = path.ToString();
                if (String.IsNullOrWhiteSpace(Executable)) throw new InvalidOperationException("Empty process identity");
                IdentityKnown = true;
            }
            catch (Win32Exception error)
            {
                // An exiting process may lose its image metadata before the retained handle signals.
                // One finite wait proves actual exit; a live unreadable process still throws unchanged.
                if (Native.WaitForSingleObject(handle, 1000) != 0) { handle.Dispose(); throw; }
                FailedApi = error.Data["Api"] as string;
                IdentityErrorCode = error.NativeErrorCode;
            }
            catch { handle.Dispose(); throw; }
        }
        public bool Wait(int milliseconds)
        {
            if (milliseconds < 0) throw new ArgumentOutOfRangeException("milliseconds");
            uint result = Native.WaitForSingleObject(handle, (uint)milliseconds);
            if (result == 0) return true;
            if (result == 258) return false;
            throw Native.Error("WaitForSingleObject", Marshal.GetLastWin32Error(), Access);
        }
        public bool HasExited { get { return Wait(0); } }
        public int ExitCode
        {
            get
            {
                if (!HasExited) throw new InvalidOperationException("Process is still live");
                uint code;
                if (!Native.GetExitCodeProcess(handle, out code)) throw Native.Error("GetExitCodeProcess", Marshal.GetLastWin32Error(), Access);
                return unchecked((int)code);
            }
        }
        public void Dispose() { handle.Dispose(); }
    }

    /// <summary>Kernel ownership of one admitted launcher and every descendant, including children never seen by polling.</summary>
    /// <remarks>The launcher must wait at the admission barrier until assigned. Breakaway is disabled.
    /// The caller owns the job until active count reaches zero; forced termination is cleanup, never normal success.</remarks>
    public sealed class OwnedProcessScope : IDisposable
    {
        private readonly SafeWaitHandle job;
        public OwnedProcessScope()
        {
            job = Native.CreateJobObject(IntPtr.Zero, null);
            if (job.IsInvalid) throw Native.Error("CreateJobObject", Marshal.GetLastWin32Error(), 0);
            var limits = new Native.ExtendedLimits();
            limits.Basic.LimitFlags = 0x2000; // KILL_ON_JOB_CLOSE, no breakaway flags
            int size = Marshal.SizeOf(typeof(Native.ExtendedLimits));
            IntPtr buffer = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.StructureToPtr(limits, buffer, false);
                if (!Native.SetInformationJobObject(job, 9, buffer, size)) throw Native.Error("SetInformationJobObject", Marshal.GetLastWin32Error(), 0);
            }
            catch { job.Dispose(); throw; }
            finally { Marshal.FreeHGlobal(buffer); }
        }
        public void Admit(Process launcher)
        {
            // Process.Start owns this retained full-access handle. Discovered children never use Process.Handle.
            if (!Native.AssignProcessToJobObject(job, launcher.Handle)) throw Native.Error("AssignProcessToJobObject", Marshal.GetLastWin32Error(), 0);
        }
        public bool Contains(RetainedProcess process)
        {
            bool member;
            if (!Native.IsProcessInJob(process.Handle, job, out member)) throw Native.Error("IsProcessInJob", Marshal.GetLastWin32Error(), RetainedProcess.Access);
            return member;
        }
        public int[] Members()
        {
            const int capacity = 4096;
            int size = 8 + IntPtr.Size * capacity;
            IntPtr buffer = Marshal.AllocHGlobal(size);
            try
            {
                for (int attempt = 0; attempt < 4; attempt++)
                {
                    if (!Native.QueryInformationJobObject(job, 3, buffer, size, IntPtr.Zero)) throw Native.Error("QueryJobProcessIds", Marshal.GetLastWin32Error(), 0);
                    int total = Marshal.ReadInt32(buffer), count = Marshal.ReadInt32(buffer, 4);
                    if (total < 0 || total > capacity || count < 0 || count > capacity)
                        throw new InvalidOperationException("Job inventory exceeded bounded capacity");
                    // Fast child churn can change membership during enumeration. Never return a partial list.
                    if (total != count)
                    {
                        if (attempt == 3) throw new InvalidOperationException("Job inventory remained incomplete: assigned=" + total + ", returned=" + count);
                        System.Threading.Thread.Sleep(1);
                        continue;
                    }
                    var result = new int[count];
                    for (int i = 0; i < count; i++) result[i] = checked((int)Marshal.ReadIntPtr(buffer, 8 + i * IntPtr.Size).ToInt64());
                    return result;
                }
                throw new InvalidOperationException("Job inventory unavailable");
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }
        public uint ActiveCount
        {
            get
            {
                int size = Marshal.SizeOf(typeof(Native.Accounting));
                IntPtr buffer = Marshal.AllocHGlobal(size);
                try
                {
                    if (!Native.QueryInformationJobObject(job, 1, buffer, size, IntPtr.Zero)) throw Native.Error("QueryJobAccounting", Marshal.GetLastWin32Error(), 0);
                    return ((Native.Accounting)Marshal.PtrToStructure(buffer, typeof(Native.Accounting))).ActiveProcesses;
                }
                finally { Marshal.FreeHGlobal(buffer); }
            }
        }
        public void Terminate()
        {
            if (!Native.TerminateJobObject(job, 1)) throw Native.Error("TerminateJobObject", Marshal.GetLastWin32Error(), 0);
        }
        public void Dispose() { job.Dispose(); }
    }

    internal static class Native
    {
        internal static Win32Exception Error(string api, int code, uint access)
        {
            var error = new Win32Exception(code);
            error.Data["Api"] = api; error.Data["RequestedAccess"] = access;
            return error;
        }
        [StructLayout(LayoutKind.Sequential)] internal struct BasicLimits
        {
            public long PerProcessUserTime, PerJobUserTime;
            public uint LimitFlags;
            public UIntPtr MinimumWorkingSet, MaximumWorkingSet;
            public uint ActiveProcessLimit;
            public UIntPtr Affinity;
            public uint PriorityClass, SchedulingClass;
        }
        [StructLayout(LayoutKind.Sequential)] internal struct IoCounters { public ulong ReadOperations, WriteOperations, OtherOperations, ReadBytes, WriteBytes, OtherBytes; }
        [StructLayout(LayoutKind.Sequential)] internal struct ExtendedLimits
        {
            public BasicLimits Basic; public IoCounters Io;
            public UIntPtr ProcessMemory, JobMemory, PeakProcessMemory, PeakJobMemory;
        }
        [StructLayout(LayoutKind.Sequential)] internal struct Accounting
        {
            public long TotalUser, TotalKernel, PeriodUser, PeriodKernel;
            public uint PageFaults, TotalProcesses, ActiveProcesses, TerminatedProcesses;
        }
        [DllImport("kernel32.dll", SetLastError = true)] internal static extern SafeWaitHandle OpenProcess(uint access, bool inherit, int id);
        [DllImport("kernel32.dll", SetLastError = true)] internal static extern bool GetProcessTimes(SafeWaitHandle handle, out long created, out long exited, out long kernel, out long user);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] internal static extern bool QueryFullProcessImageName(SafeWaitHandle handle, int flags, StringBuilder path, ref int size);
        [DllImport("kernel32.dll", SetLastError = true)] internal static extern uint WaitForSingleObject(SafeWaitHandle handle, uint milliseconds);
        [DllImport("kernel32.dll", SetLastError = true)] internal static extern bool GetExitCodeProcess(SafeWaitHandle handle, out uint code);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] internal static extern SafeWaitHandle CreateJobObject(IntPtr attributes, string name);
        [DllImport("kernel32.dll", SetLastError = true)] internal static extern bool SetInformationJobObject(SafeWaitHandle job, int information, IntPtr data, int length);
        [DllImport("kernel32.dll", SetLastError = true)] internal static extern bool QueryInformationJobObject(SafeWaitHandle job, int information, IntPtr data, int length, IntPtr returnedLength);
        [DllImport("kernel32.dll", SetLastError = true)] internal static extern bool AssignProcessToJobObject(SafeWaitHandle job, IntPtr process);
        [DllImport("kernel32.dll", SetLastError = true)] internal static extern bool IsProcessInJob(SafeWaitHandle process, SafeWaitHandle job, out bool result);
        [DllImport("kernel32.dll", SetLastError = true)] internal static extern bool TerminateJobObject(SafeWaitHandle job, uint code);
    }
}
