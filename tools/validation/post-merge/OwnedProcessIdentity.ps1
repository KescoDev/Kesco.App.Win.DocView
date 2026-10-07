<#
.SYNOPSIS
Reads retained process identity through kernel queries without PowerShell property adaptation.
.DESCRIPTION
The caller owns and retains the process handle. A live unreadable identity throws;
only a separately observed actual exit may exempt a short-lived descendant.
No process is terminated, no handle is transferred, and no raw exception text is logged.
#>
if(-not ('DocViewValidation.OwnedProcessIdentity' -as [type])){
    Add-Type -TypeDefinition @'
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
namespace DocViewValidation
{
    /// <summary>Immutable identity facts from a caller-retained native process instance.</summary>
    public sealed class OwnedProcessIdentity
    {
        public int Id { get; private set; }
        public long StartTimeUtcTicks { get; private set; }
        public string Executable { get; private set; }

        // Kernel queries do not enumerate a child's module list before its loader is ready.
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetProcessTimes(IntPtr handle, out long created, out long exited, out long kernel, out long user);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool QueryFullProcessImageName(IntPtr handle, int flags, StringBuilder path, ref int capacity);

        /// <summary>Reads creation time and image path from the retained handle; the caller owns process and handle.</summary>
        /// <remarks>Unreadable live state fails closed. No module enumeration or PowerShell getter adaptation is involved.</remarks>
        public static OwnedProcessIdentity Read(Process process)
        {
            IntPtr retainedHandle = process.Handle;
            long created, exited, kernel, user;
            if (!GetProcessTimes(retainedHandle, out created, out exited, out kernel, out user))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            long started = DateTime.FromFileTimeUtc(created).Ticks;
            int capacity = 32768;
            var path = new StringBuilder(capacity);
            if (!QueryFullProcessImageName(retainedHandle, 0, path, ref capacity))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            string executable = path.ToString();
            if (retainedHandle == IntPtr.Zero || started <= 0 || String.IsNullOrWhiteSpace(executable))
                throw new InvalidOperationException();
            return new OwnedProcessIdentity { Id = process.Id, StartTimeUtcTicks = started, Executable = executable };
        }
    }
}
'@
}
