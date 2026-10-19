using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace DocView.Presentation.Wpf;

/// <summary>Один системный значок уведомления основного HWND WPF без Forms и общего перехвата клавиш.</summary>
internal sealed class OwnedTrayIcon : IDisposable
{
    private const uint Callback=0x8000+71;
    private readonly Window owner;
    private readonly HwndSource source;
    private Notification data;
    private bool disposed;
    private WindowState restoreState;
    private readonly Action exit;
    internal OwnedTrayIcon(Window owner, Action? exit = null)
    {
        owner.Dispatcher.VerifyAccess();this.owner=owner; this.exit = exit ?? owner.Close;
        restoreState = owner.WindowState == WindowState.Minimized ? WindowState.Normal : owner.WindowState;
        nint hwnd=new WindowInteropHelper(owner).Handle;
        source=HwndSource.FromHwnd(hwnd)??throw new InvalidOperationException("TrayOwnerUnavailable");
        data=new(){Size=(uint)Marshal.SizeOf<Notification>(),Window=hwnd,Id=71,Flags=1|2|4,Message=Callback,
            Icon=LegacyApplicationIcon.CreateNative(),Tip=owner.Title,Info="",InfoTitle=""};
        if(!Shell_NotifyIcon(0,ref data)){LegacyApplicationIcon.DestroyIcon(data.Icon);throw new InvalidOperationException("TrayUnavailable");}
        source.AddHook(Handle);owner.Closed+=OwnerClosed;owner.StateChanged+=StateChanged;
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
        if((uint)message==Callback && (uint)wParam==data.Id)
        {
            if((uint)(long)lParam==0x202){Restore();handled=true;}
            else if((uint)(long)lParam==0x205)
            {
                var menu = new System.Windows.Controls.ContextMenu { Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint };
                var restore = new System.Windows.Controls.MenuItem { Header = "Восстановить" }; restore.Click += (_, _) => Restore(); menu.Items.Add(restore);
                var quit = new System.Windows.Controls.MenuItem { Header = "Выход из программы" }; quit.Click += (_, _) => { Restore(); exit(); }; menu.Items.Add(quit);
                owner.Activate(); menu.IsOpen = true; handled = true;
            }
        }
        return 0;
    }
    private void OwnerClosed(object? sender,EventArgs args)=>Dispose();
    private void StateChanged(object? sender, EventArgs args)
    { if(owner.WindowState != WindowState.Minimized) restoreState = owner.WindowState; }
    public void Dispose()
    {owner.Dispatcher.VerifyAccess();if(disposed)return;disposed=true;owner.Closed-=OwnerClosed;owner.StateChanged-=StateChanged;source.RemoveHook(Handle);_=Shell_NotifyIcon(2,ref data);LegacyApplicationIcon.DestroyIcon(data.Icon);}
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
