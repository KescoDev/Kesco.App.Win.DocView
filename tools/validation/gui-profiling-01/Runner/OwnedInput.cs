using System.Diagnostics;
using System.Runtime.InteropServices;

static class OwnedInput
{
    internal static void Check(Process owner,long start,IntPtr hwnd,bool foreground)
    {
        if(owner.HasExited||owner.StartTime.ToUniversalTime().Ticks!=start||owner.SessionId!=Process.GetCurrentProcess().SessionId)throw new InvalidOperationException("InputOwnerIdentityLost");
        NativeWindows.GetWindowThreadProcessId(hwnd,out uint id);
        if(!NativeWindows.IsWindow(hwnd)||id!=owner.Id||(foreground&&NativeWindows.Foreground()!=hwnd))throw new InvalidOperationException("InputForegroundOrWindowLost");
    }
}
