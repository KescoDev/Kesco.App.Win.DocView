using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>Допуск удаления без изменения различает совместный доступ 32/33 цели и фактический отказ ACL 5 до перезаписи.</summary>
internal static class WindowsNetworkOutputTargetGuard
{
    internal static SafeFileHandle Open(string path)
    {
        var handle = CreateFileW(path, 0x00010000 | 0x00000080, 7, IntPtr.Zero, 3, 0x00200000, IntPtr.Zero);
        if (!handle.IsInvalid) return handle;
        int code = Marshal.GetLastWin32Error(); handle.Dispose();
        throw new DiskOutputFilesystemException(code switch { 32 or 33 => DiskOutputIssue.Locked, 5 => DiskOutputIssue.AccessDenied, 2 or 3 => DiskOutputIssue.DestinationUnavailable, _ => DiskOutputIssue.DependencyFailure }) { NativeErrorCode = code };
    }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
}
