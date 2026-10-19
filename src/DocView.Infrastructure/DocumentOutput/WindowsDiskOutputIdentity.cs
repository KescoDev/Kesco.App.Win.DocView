using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>Идентичность файла внутри процесса и удаление промежуточного файла по точному дескриптору без вывода владения только из пути.</summary>
internal static class WindowsDiskOutputIdentity
{
    internal readonly record struct Identity(uint Volume, uint High, uint Low);

    internal static Identity Read(SafeFileHandle handle)
    {
        if (!GetFileInformationByHandle(handle, out var info)) throw Failure();
        return new(info.Volume, info.IndexHigh, info.IndexLow);
    }

    internal static void DeleteOwned(string path, Identity expected)
    {
        using var handle = CreateFile(path, 0x80000000 | 0x00010000, 7, IntPtr.Zero, 3, 0x00200000, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            if (Marshal.GetLastWin32Error() is 2 or 3) return;
            throw Failure();
        }
        if (Read(handle) != expected) throw new DiskOutputFilesystemException(DiskOutputIssue.ProtocolViolation);
        var disposition = new Disposition { Delete = 1 };
        if (!SetFileInformationByHandle(handle, 4, ref disposition, 1)) throw Failure();
    }

    private static DiskOutputFilesystemException Failure() => new(Marshal.GetLastWin32Error() switch
    {
        5 => DiskOutputIssue.AccessDenied,
        32 or 33 => DiskOutputIssue.Locked,
        112 or 39 => DiskOutputIssue.DiskFull,
        _ => DiskOutputIssue.DependencyFailure
    });

    [StructLayout(LayoutKind.Sequential)]
    private struct Information
    {
        internal uint Attributes;
        internal System.Runtime.InteropServices.ComTypes.FILETIME Creation, Access, Write;
        internal uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct Disposition { internal byte Delete; }
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out Information information);
    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security,
        uint creation, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetFileInformationByHandle(SafeFileHandle handle, int informationClass,
        ref Disposition information, uint size);
}
