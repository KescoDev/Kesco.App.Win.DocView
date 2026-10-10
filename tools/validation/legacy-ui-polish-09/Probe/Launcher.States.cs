using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;

namespace DocView.UiUnification.Probe;

internal static partial class Launcher
{
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);

    private static async Task ObserveSystemButtonStatesAsync(Window window)
    {
        // One representative of the shared action primitive. The only clicked action is Cancel.
        if (window.GetType().Name != "OperatorLanguageWindow" || !window.IsVisible) return;
        var handle = new WindowInteropHelper(window).Handle;
        if (GetForegroundWindow() != handle) return;
        var cancel = Descendants((FrameworkElement)window.Content).OfType<Button>().Single(b => b.IsCancel);
        var point = cancel.PointToScreen(new Point(cancel.ActualWidth / 2, cancel.ActualHeight / 2));
        SetCursorPos((int)point.X, (int)point.Y); await Task.Delay(80);
        if (GetForegroundWindow() != handle || !cancel.IsMouseOver) return;
        Capture(window, "system-button-hover");
        var down = new INPUT { Type = 0, Data = new() { Mouse = new() { Flags = 2 } } };
        var up = new INPUT { Type = 0, Data = new() { Mouse = new() { Flags = 4 } } };
        bool pressed = false;
        try
        {
            if (SendInput(1, [down], Marshal.SizeOf<INPUT>()) != 1) throw new InvalidOperationException("Owned mouse down rejected.");
            await Task.Delay(80); pressed = cancel.IsPressed;
            if (GetForegroundWindow() == handle) Capture(window, "system-button-pressed");
        }
        finally { SendInput(1, [up], Marshal.SizeOf<INPUT>()); }
        File.WriteAllText(Path.Combine(directory, "system-button-states.json"), JsonSerializer.Serialize(new
        { View = window.GetType().Name, NativeHover = true, NativePressed = pressed, Action = "Cancel only", ImplicitStyleReplaced = false }));
        if (!pressed) throw new InvalidOperationException("Owned button did not enter pressed state.");
    }
}
