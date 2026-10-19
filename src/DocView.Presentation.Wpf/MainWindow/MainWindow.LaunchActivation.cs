using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private bool ActivateLaunchWindow()
    {
        Dispatcher.VerifyAccess();
        trayIcon?.Restore(); initialTray = false;
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Show();
        Window target = this;
        nint root = new WindowInteropHelper(this).Handle;
        // IFileDialog отключает собственного владельца без изменения IsEnabled WPF или
        // OwnedWindows. Допускаем только включённое видимое всплывающее окно в реальной цепочке владельцев HWND
        // нашего процесса; собственные диалоги должны оставаться над отключённым владельцем.
        if (root != 0 && !IsLaunchWindowEnabled(root))
        {
            nint popup = GetLaunchLastActivePopup(root);
            for (int depth = 0; depth < 8 && popup != 0 && popup != root; depth++)
            {
                if (IsLaunchOwnedPopup(popup, root) && IsLaunchWindowEnabled(popup) && IsLaunchWindowVisible(popup))
                {
                    if (IsLaunchWindowIconic(popup)) _ = ShowLaunchWindow(popup, 9);
                    if (GetLaunchForegroundWindow() != popup) _ = SetLaunchForegroundWindow(popup);
                    return GetLaunchForegroundWindow() == popup;
                }
                nint next = GetLaunchLastActivePopup(popup);
                if (next == popup) break;
                popup = next;
            }
        }
        // Отключённый владелец находится позади своего модального диалога. Следуем только фактической
        // цепочке владения WPF; заголовки и имена процессов не доказывают идентичность.
        while (!target.IsEnabled)
        {
            var child = target.OwnedWindows.Cast<Window>().LastOrDefault(window => window.IsVisible);
            if (child is null) return false;
            target = child;
        }
        if (target.WindowState == WindowState.Minimized) target.WindowState = WindowState.Normal;
        target.Show(); target.Activate();
        nint handle = new WindowInteropHelper(target).Handle;
        if (handle == 0) return false;
        if (GetLaunchForegroundWindow() != handle) _ = SetLaunchForegroundWindow(handle);
        return GetLaunchForegroundWindow() == handle;
    }

    private static bool IsLaunchOwnedPopup(nint popup, nint root)
    {
        _ = GetLaunchWindowProcess(popup, out uint process);
        if (process != Environment.ProcessId) return false;
        for (int depth = 0; depth < 8 && popup != 0; depth++)
        {
            popup = GetLaunchWindowOwner(popup, 4);
            if (popup == root) return true;
        }
        return false;
    }

    [DllImport("user32.dll", EntryPoint = "GetForegroundWindow")]
    private static extern nint GetLaunchForegroundWindow();
    [DllImport("user32.dll", EntryPoint = "SetForegroundWindow")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetLaunchForegroundWindow(nint handle);
    [DllImport("user32.dll", EntryPoint = "GetLastActivePopup")]
    private static extern nint GetLaunchLastActivePopup(nint handle);
    [DllImport("user32.dll", EntryPoint = "GetWindow")]
    private static extern nint GetLaunchWindowOwner(nint handle, uint command);
    [DllImport("user32.dll", EntryPoint = "GetWindowThreadProcessId")]
    private static extern uint GetLaunchWindowProcess(nint handle, out uint process);
    [DllImport("user32.dll", EntryPoint = "IsWindowEnabled")]
    [return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsLaunchWindowEnabled(nint handle);
    [DllImport("user32.dll", EntryPoint = "IsWindowVisible")]
    [return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsLaunchWindowVisible(nint handle);
    [DllImport("user32.dll", EntryPoint = "IsIconic")]
    [return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsLaunchWindowIconic(nint handle);
    [DllImport("user32.dll", EntryPoint = "ShowWindow")]
    [return: MarshalAs(UnmanagedType.Bool)] private static extern bool ShowLaunchWindow(nint handle, int command);
}
