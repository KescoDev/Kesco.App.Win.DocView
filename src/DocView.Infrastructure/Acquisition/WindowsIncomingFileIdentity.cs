using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace DocView.Infrastructure;

/// <summary>Идентичность файловой системы Windows не даёт подмене с теми же именем, длиной и временем повторно использовать проверку готовности.</summary>
/// <remarks>Only metadata, no document-byte read. An exclusively locked file gets a nonready identity marker;
/// refresh after unlock captures the real identity. FileInfo metadata and actual read-hold validation still apply.</remarks>
internal static class WindowsIncomingFileIdentity
{
    internal static string TryRead(string path)
    {
        if (!OperatingSystem.IsWindows()) return "UnavailablePlatform";
        try
        {
            using var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return GetFileInformationByHandle(handle, out var facts)
                ? $"{facts.VolumeSerialNumber:X8}:{facts.FileIndexHigh:X8}{facts.FileIndexLow:X8}" : "UnavailableIdentity";
        }
        catch (IOException) { return "BusyIdentity"; }
        catch (UnauthorizedAccessException) { return "DeniedIdentity"; }
    }
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out FileInformation information);
    [StructLayout(LayoutKind.Sequential)]
    private struct FileInformation
    {
        internal uint Attributes;
        internal System.Runtime.InteropServices.ComTypes.FILETIME CreationTime, LastAccessTime, LastWriteTime;
        internal uint VolumeSerialNumber, FileSizeHigh, FileSizeLow, Links, FileIndexHigh, FileIndexLow;
    }
}
