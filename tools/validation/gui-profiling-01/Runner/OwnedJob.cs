using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

sealed class OwnedJob : IDisposable
{
    readonly SafeFileHandle handle = CreateJobObject(IntPtr.Zero, null);
    int unavailableIdentities;
    internal int UnavailableIdentityObservations=>Volatile.Read(ref unavailableIdentities);
    public OwnedJob(Process process)
    {
        if (handle.IsInvalid) throw new Win32Exception();
        var limits = new ExtendedLimits { Basic = new BasicLimits { Flags = 0x2000 } };
        if (!SetInformationJobObject(handle, 9, ref limits, (uint)Marshal.SizeOf<ExtendedLimits>()) || !AssignProcessToJobObject(handle, process.Handle))
        { handle.Dispose(); throw new Win32Exception(); }
    }
    public void Dispose() => handle.Dispose();
    public void Add(Process process)
    { if(!AssignProcessToJobObject(handle,process.Handle)) throw new Win32Exception(); }
    internal object Accounting(){
        var buffer=Marshal.AllocHGlobal(Math.Max(Marshal.SizeOf<AccountingInfo>(),Marshal.SizeOf<ExtendedLimits>()));
        try{
            if(!QueryInformationJobObject(handle,1,buffer,(uint)Marshal.SizeOf<AccountingInfo>(),out _))throw new Win32Exception();var cpu=Marshal.PtrToStructure<AccountingInfo>(buffer);
            if(!QueryInformationJobObject(handle,9,buffer,(uint)Marshal.SizeOf<ExtendedLimits>(),out _))throw new Win32Exception();var memory=Marshal.PtrToStructure<ExtendedLimits>(buffer);
            return new{Available=true,CpuMilliseconds=(cpu.User+cpu.Kernel)/10000d,TotalProcesses=cpu.TotalProcesses,ActiveProcessesAtReceipt=cpu.ActiveProcesses,PeakJobCommittedBytes=(ulong)memory.PeakJob,PeakProcessCommittedBytes=(ulong)memory.PeakProcess,Scope="Own job accounting includes active and terminated assigned processes; startup/IPC/console and runtime included; committed memory is not working set; not codec CPU"};
        }catch(Exception e){return new{Available=false,Reason=e.GetType().Name,Scope="UNKNOWN_JOB_ACCOUNTING"};}finally{Marshal.FreeHGlobal(buffer);}
    }
    public IReadOnlyList<(int Id,long StartUtcTicks)> Snapshot()
    {
        var result=new List<(int,long)>();var buffer=Marshal.AllocHGlobal(65536);
        try{
            if(!QueryInformationJobObject(handle,3,buffer,65536,out _))throw new Win32Exception();
            int count=Marshal.ReadInt32(buffer,4);if(count>4096)throw new InvalidOperationException("OwnedJobCapacity");
            for(int index=0;index<count;index++){
                int id=checked((int)Marshal.ReadIntPtr(buffer,8+index*IntPtr.Size).ToInt64());
                try{
                    using var process=Process.GetProcessById(id);
                    // PID may have exited/recycled after the job query. Confirm membership before collecting identity.
                    if(IsProcessInJob(process.Handle,handle,out bool member)&&member)
                        result.Add((id,process.StartTime.ToUniversalTime().Ticks));
                    else Interlocked.Increment(ref unavailableIdentities);
                }catch(ArgumentException){Interlocked.Increment(ref unavailableIdentities);}catch(Win32Exception){Interlocked.Increment(ref unavailableIdentities);}catch(InvalidOperationException){Interlocked.Increment(ref unavailableIdentities);}
            }
            return result;
        }finally{Marshal.FreeHGlobal(buffer);}
    }
    [StructLayout(LayoutKind.Sequential)] struct BasicLimits { public long ProcessTime, JobTime; public uint Flags; public nuint Minimum, Maximum; public uint Processes; public nuint Affinity; public uint Priority, Scheduling; }
    [StructLayout(LayoutKind.Sequential)] struct Counters { public ulong Read, Write, Other, ReadBytes, WriteBytes, OtherBytes; }
    [StructLayout(LayoutKind.Sequential)] struct AccountingInfo{public long User,Kernel,PeriodUser,PeriodKernel;public uint PageFaults,TotalProcesses,ActiveProcesses,TerminatedForLimits;}
    [StructLayout(LayoutKind.Sequential)] struct ExtendedLimits { public BasicLimits Basic; public Counters IO; public nuint ProcessMemory, JobMemory, PeakProcess, PeakJob; }
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateJobObject(IntPtr attributes, string? name);
    [DllImport("kernel32", SetLastError = true)] static extern bool SetInformationJobObject(SafeFileHandle job, int type, ref ExtendedLimits information, uint length);
    [DllImport("kernel32", SetLastError = true)] static extern bool AssignProcessToJobObject(SafeFileHandle job, IntPtr process);
    [DllImport("kernel32", SetLastError = true)] static extern bool QueryInformationJobObject(SafeFileHandle job,int type,IntPtr information,uint length,out uint returned);
    [DllImport("kernel32", SetLastError = true)] static extern bool IsProcessInJob(IntPtr process,SafeFileHandle job,out bool result);
}
