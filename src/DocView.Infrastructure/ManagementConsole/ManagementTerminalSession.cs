using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace DocView.Infrastructure;

/// <summary>Attaches only the auxiliary process to its parent's console, or creates its own terminal.</summary>
[SupportedOSPlatform("windows")]
public sealed class ManagementTerminalSession : IDisposable
{
    private bool attached;
    /// <summary>Redirected standard streams remain usable; no WPF or resident window is created.</summary>
    public ManagementTerminalSession(bool dedicatedWindow = false)
    {
        if (dedicatedWindow)
        {
            // The observer owns a terminal even when its GUI inherited redirected handles.
            // Detaching this child never detaches or cancels the resident process.
            if (GetConsoleWindow() != IntPtr.Zero) FreeConsole();
            attached = AllocConsole();
            if (!attached) throw new IOException("ManagementTerminalAllocationFailed");
            Console.SetIn(new StreamReader(Console.OpenStandardInput()));
            Console.SetOut(new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true });
            Console.SetError(new StreamWriter(Console.OpenStandardError()) { AutoFlush = true });
            return;
        }
        if (GetConsoleWindow() != IntPtr.Zero) return;
        var output = GetStdHandle(-11);
        if (output != IntPtr.Zero && output != new IntPtr(-1) && GetFileType(output) is 1 or 3) return;
        attached = dedicatedWindow ? AllocConsole() : AttachConsole(unchecked((uint)-1)) || AllocConsole();
    }
    /// <inheritdoc />
    public void Dispose() { if (attached) { FreeConsole(); attached = false; } }
    [DllImport("kernel32.dll")] private static extern IntPtr GetConsoleWindow();
    [DllImport("kernel32.dll")] private static extern IntPtr GetStdHandle(int id);
    [DllImport("kernel32.dll")] private static extern uint GetFileType(IntPtr handle);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool AttachConsole(uint processId);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool AllocConsole();
    [DllImport("kernel32.dll")] private static extern bool FreeConsole();
}
