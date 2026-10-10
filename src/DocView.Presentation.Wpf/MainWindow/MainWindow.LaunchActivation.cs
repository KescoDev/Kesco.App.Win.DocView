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
        // A disabled owner belongs behind its modal dialog. Follow only our actual
        // WPF ownership chain; titles and process names are not identity evidence.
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

    [DllImport("user32.dll", EntryPoint = "GetForegroundWindow")]
    private static extern nint GetLaunchForegroundWindow();
    [DllImport("user32.dll", EntryPoint = "SetForegroundWindow")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetLaunchForegroundWindow(nint handle);
}
