using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace DocView.Presentation.Wpf;

/// <summary>One native notification icon for the owning WPF main HWND; no Forms/global hotkey hook.</summary>
internal sealed class OwnedTrayIcon : IDisposable
{
    private const uint Callback=0x8000+71;
    private readonly Window owner;
    private readonly HwndSource source;
    private Notification data;
    private bool disposed;
    private WindowState restoreState;
    internal OwnedTrayIcon(Window owner)
    {
        owner.Dispatcher.VerifyAccess();this.owner=owner;
        nint hwnd=new WindowInteropHelper(owner).Handle;
        source=HwndSource.FromHwnd(hwnd)??throw new InvalidOperationException("TrayOwnerUnavailable");
        data=new(){Size=(uint)Marshal.SizeOf<Notification>(),Window=hwnd,Id=71,Flags=1|2|4,Message=Callback,
            Icon=LoadIcon(0,(nint)32512),Tip=owner.Title,Info="",InfoTitle=""};
        if(!Shell_NotifyIcon(0,ref data))throw new InvalidOperationException("TrayUnavailable");
        source.AddHook(Handle);owner.Closed+=OwnerClosed;
    }
    internal void Hide()
    {
        owner.Dispatcher.VerifyAccess();if(disposed)throw new ObjectDisposedException(nameof(OwnedTrayIcon));
        restoreState=owner.WindowState==WindowState.Minimized?WindowState.Normal:owner.WindowState;
        owner.Hide();owner.ShowInTaskbar=false;
    }
    internal void Restore()
    {
        owner.Dispatcher.VerifyAccess();if(disposed)return;
        owner.ShowInTaskbar=true;owner.WindowState=restoreState;owner.Show();owner.Activate();
    }
    private nint Handle(nint hwnd,int message,nint wParam,nint lParam,ref bool handled)
    {
        if((uint)message==Callback && (uint)wParam==data.Id && (uint)(long)lParam is 0x202 or 0x205)
        {Restore();handled=true;}return 0;
    }
    private void OwnerClosed(object? sender,EventArgs args)=>Dispose();
    public void Dispose()
    {owner.Dispatcher.VerifyAccess();if(disposed)return;disposed=true;owner.Closed-=OwnerClosed;source.RemoveHook(Handle);_=Shell_NotifyIcon(2,ref data);}
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    private struct Notification
    {
        internal uint Size;internal nint Window;internal uint Id,Flags,Message;internal nint Icon;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)]internal string Tip;
        internal uint State,StateMask;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=256)]internal string Info;
        internal uint Timeout;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=64)]internal string InfoTitle;
        internal uint InfoFlags;internal Guid Guid;internal nint BalloonIcon;
    }
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)]private static extern bool Shell_NotifyIcon(uint message,ref Notification data);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]private static extern nint LoadIcon(nint instance,nint name);
}
