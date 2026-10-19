using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace DocView.Infrastructure;

/// <summary>Задание Windows во владении средства отрисовки: ограничивает выделенную память декодера и завершает его при закрытии владельца.</summary>
/// <remarks>Fault/resource isolation only; this is not a security sandbox or an authorization boundary.</remarks>
internal sealed class DecoderJob : IDisposable
{
    private readonly SafeFileHandle handle;
    internal DecoderJob(System.Diagnostics.Process process)
    {
        handle = CreateJobObjectW(IntPtr.Zero, null);
        if (handle.IsInvalid) throw new InvalidOperationException("Cannot create decoder job.");
        var limits = new ExtendedLimits { Basic = new BasicLimits { Flags = 0x2000 | 0x200 | 0x8, ActiveProcessLimit = 1 }, JobMemoryLimit = (UIntPtr)(512UL * 1024 * 1024) };
        if (!SetInformationJobObject(handle, 9, ref limits, (uint)Marshal.SizeOf<ExtendedLimits>()) || !AssignProcessToJobObject(handle, process.Handle))
        { handle.Dispose(); throw new InvalidOperationException("Cannot restrict decoder process."); }
    }
    public void Dispose() => handle.Dispose();
    [StructLayout(LayoutKind.Sequential)] private struct BasicLimits { public long PerProcessTime, PerJobTime; public uint Flags; public UIntPtr MinWorkingSet, MaxWorkingSet; public uint ActiveProcessLimit; public UIntPtr Affinity; public uint PriorityClass, SchedulingClass; }
    [StructLayout(LayoutKind.Sequential)] private struct IoCounters { public ulong ReadOperations, WriteOperations, OtherOperations, ReadBytes, WriteBytes, OtherBytes; }
    [StructLayout(LayoutKind.Sequential)] private struct ExtendedLimits { public BasicLimits Basic; public IoCounters Io; public UIntPtr ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemory, PeakJobMemory; }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern SafeFileHandle CreateJobObjectW(IntPtr attributes, string? name);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetInformationJobObject(SafeFileHandle job, int infoClass, ref ExtendedLimits information, uint length);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool AssignProcessToJobObject(SafeFileHandle job, IntPtr process);
}
