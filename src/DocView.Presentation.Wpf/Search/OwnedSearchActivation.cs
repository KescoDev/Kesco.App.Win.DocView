using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

namespace DocView.Presentation.Wpf;

/// <summary>Returns a closing search to its live owner once, unless the user supplied newer input during the drain.</summary>
internal sealed class OwnedSearchActivation(Window child)
{
    private Window? owner;
    private IInputElement? focus;
    private uint inputTick;
    private bool captured, foregroundWasOwned, ownerClosing;

    internal void Capture()
    {
        if (captured) return; captured = true; owner = child.Owner;
        if (owner is null) return;
        focus = FocusManager.GetFocusedElement(owner);
        inputTick = LastInput(); foregroundWasOwned = OwnsForeground(child, GetForegroundWindow());
        owner.Closing += OwnerClosing;
    }

    internal void ReturnAfterClosed()
    {
        if (owner is null) return;
        if (owner.Dispatcher.HasShutdownStarted) { owner.Closing -= OwnerClosing; return; }
        // Allow the awaiting workflow to release its busy state first. One queued
        // action, no retry/timer, no Topmost/AttachThreadInput/SendKeys.
        _ = owner.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () =>
        {
            owner.Closing -= OwnerClosing;
            if (!foregroundWasOwned || inputTick == uint.MaxValue || ownerClosing || !owner.IsVisible || !owner.IsLoaded || !owner.IsEnabled ||
                owner.Dispatcher.HasShutdownStarted || owner.WindowState == WindowState.Minimized) return;
            var foreground = GetForegroundWindow();
            if (!OwnsForeground(owner, foreground) && LastInput() != inputTick) return;
            if (!owner.Activate()) return;
            if (focus is UIElement { IsVisible: true, IsEnabled: true, Focusable: true } element &&
                ReferenceEquals(Window.GetWindow(element), owner)) Keyboard.Focus(element);
        });
    }

    private void OwnerClosing(object? sender, CancelEventArgs args) => ownerClosing = true;
    private static bool OwnsForeground(Window view, IntPtr foreground) =>
        foreground != IntPtr.Zero && (new WindowInteropHelper(view).Handle == foreground ||
            view.OwnedWindows.Cast<Window>().Any(x => OwnsForeground(x, foreground)));
    private static uint LastInput()
    {
        var info = new LastInputInfo { Size = (uint)Marshal.SizeOf<LastInputInfo>() };
        return GetLastInputInfo(ref info) ? info.Tick : uint.MaxValue;
    }
    [StructLayout(LayoutKind.Sequential)] private struct LastInputInfo { internal uint Size; internal uint Tick; }
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LastInputInfo info);
}
