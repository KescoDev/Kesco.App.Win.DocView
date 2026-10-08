using System.ComponentModel;

namespace DocView.Imaging.Contracts;

/// <summary>Numeric Windows filesystem evidence for private worker replies; no message, path or exception graph crosses IPC.</summary>
public static class WorkerFileFailure
{
    /// <summary>Captures the first actual Win32 code in a bounded cause chain, retaining sharing/lock/ACL distinctions.</summary>
    public static int? Capture(Exception error)
    {
        ArgumentNullException.ThrowIfNull(error);
        for (int depth = 0; error is not null && depth < 16; depth++, error = error.InnerException!)
        {
            if (error is Win32Exception { NativeErrorCode: > 0 and <= 65535 } native)
                return unchecked((int)0x80070000) | native.NativeErrorCode;
            if (IsValid(error.HResult)) return error.HResult;
        }
        return null;
    }
    /// <summary>Only failing HRESULT_FROM_WIN32 values are admitted; absent legacy fields remain compatible.</summary>
    public static bool IsValid(int? value) => value is null || ((uint)value.Value & 0xFFFF0000u) == 0x80070000u && (value.Value & 0xFFFF) != 0;
}
