using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace DocView.Presentation.Wpf;

/// <summary>Только оформление исходного диалога: изменяемые окна поиска WinForms скрывают сворачивание и разворачивание, сохраняя изменение размера за границы.</summary>
/// <remarks>Applied during WPF SourceInitialized, on its owning Dispatcher. The HWND is borrowed from Window,
/// never owned/disposed here. Native style changes perform no business work and introduce no WinForms dependency.
/// Fixed source dialogs instead use WPF ResizeMode.NoResize and an explicit client visual size.</remarks>
internal static class LegacyDialogFrame
{
    /// <summary>Однократно задаёт исходное оформление до показа окна; пользовательское изменение размера доступно.</summary>
    internal static void HideResizeButtons(Window window)=>window.SourceInitialized+=(_,_)=>
    {
        var handle=new WindowInteropHelper(window).Handle;const int styleIndex=-16;
        long style=Environment.Is64BitProcess?GetWindowLongPtr(handle,styleIndex).ToInt64():GetWindowLong(handle,styleIndex);
        long updated=style&~(0x00010000L|0x00020000L);
        Marshal.SetLastPInvokeError(0);
        long previous=Environment.Is64BitProcess?SetWindowLongPtr(handle,styleIndex,new IntPtr(updated)).ToInt64():SetWindowLong(handle,styleIndex,(int)updated);
        if(previous==0&&Marshal.GetLastPInvokeError()!=0)throw new Win32Exception(Marshal.GetLastPInvokeError());
        if(!SetWindowPos(handle,IntPtr.Zero,0,0,0,0,0x0037))throw new Win32Exception(Marshal.GetLastWin32Error());
    };
    [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW",SetLastError=true)]
    private static extern IntPtr GetWindowLongPtr(IntPtr handle,int index);
    [DllImport("user32.dll",EntryPoint="GetWindowLongW",SetLastError=true)]
    private static extern int GetWindowLong(IntPtr handle,int index);
    [DllImport("user32.dll",EntryPoint="SetWindowLongPtrW",SetLastError=true)]
    private static extern IntPtr SetWindowLongPtr(IntPtr handle,int index,IntPtr value);
    [DllImport("user32.dll",EntryPoint="SetWindowLongW",SetLastError=true)]
    private static extern int SetWindowLong(IntPtr handle,int index,int value);
    [DllImport("user32.dll",SetLastError=true)]
    [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr handle,IntPtr insertAfter,int x,int y,int width,int height,uint flags);
}
