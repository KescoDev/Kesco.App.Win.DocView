using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using DocView.Presentation.Core;

internal static class PhysicalResizeProof
{
    internal static async Task CheckAsync(Window window, FrameworkElement surface, ColumnDefinition column, List<string> checks, string name = "Editor")
    {
        var type = surface.GetType();
        var splitter = (GridSplitter)type.GetField("thumbnailSplitter", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(surface)!;
        var viewport = type.GetField("viewport", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(surface) as EditorViewportLoadCoordinator;
        window.Left = 20; window.Top = 20;
        var handle = new WindowInteropHelper(window).Handle;
        window.Activate();
        Native.SetForegroundWindow(handle);
        await Task.Delay(150);
        EnsureOwned(handle);
        await Settle();
        for (int iteration = 0; iteration < 3; iteration++)
        {
            double before = column.Width.Value;
            await Drag(70, null, async () =>
            {
                if (!splitter.IsDragging || column.Width.Value != before || viewport?.IsWorking == true)
                    throw new InvalidOperationException(name + "ResizeWorkDuringMouseHold");
                await Task.CompletedTask;
            });
            await Settle();
            if (column.Width.Value <= before + 20) throw new InvalidOperationException(name + "ResizeDidNotCommit");
        }
        checks.Add(name + "PhysicalMouseHoldThreeCommits");
        double original = column.Width.Value;
        await Drag(-70, () => Key(handle, 0x1B), null);
        await Settle();
        if (column.Width.Value != original || splitter.IsDragging) throw new InvalidOperationException(name + "ResizeEscapeDidNotCancel");
        checks.Add(name + "PhysicalResizeEscape");
        await Drag(-70, () => System.Windows.Input.Mouse.Capture(null), null);
        await Settle();
        if (column.Width.Value != original || splitter.IsDragging) throw new InvalidOperationException(name + "ResizeLostCaptureDidNotCancel");
        checks.Add(name + "PhysicalResizeLostCapture");
        splitter.Focus(); Key(handle, 0x25); await Settle();
        if (column.Width.Value == original) throw new InvalidOperationException(name + "ResizeKeyboardUnavailable");
        checks.Add(name + "ResizeKeyboardAfterCancellation");

        async Task Settle()
        {
            var timer = Stopwatch.StartNew();
            while (viewport?.IsWorking == true || timer.ElapsedMilliseconds < 100)
            { if (timer.Elapsed.TotalSeconds > 30) throw new TimeoutException("ResizeViewportDidNotDrain"); await Task.Delay(30); }
        }
        async Task Drag(int delta, Action? cancel, Func<Task>? held)
        {
            var start = splitter.PointToScreen(new Point(splitter.ActualWidth / 2, Math.Min(160, splitter.ActualHeight / 2)));
            bool pressed = false;
            await Task.Run(async () =>
            {
                try
                {
                    EnsureOwned(handle); Native.SetCursorPos((int)start.X, (int)start.Y); Mouse(handle, 2); pressed = true;
                    await Task.Delay(80);
                    for (int step = 1; step <= 3; step++)
                    {
                        EnsureOwned(handle); Native.SetCursorPos((int)start.X + delta * step / 3, (int)start.Y);
                        await Task.Delay(100);
                    }
                    if (held is not null) await (await window.Dispatcher.InvokeAsync(held));
                    await Task.Delay(250); // Deliberate hold: any silence debounce would fire here.
                    if (held is not null) await (await window.Dispatcher.InvokeAsync(held));
                    if (cancel is not null) await window.Dispatcher.InvokeAsync(cancel);
                }
                finally
                {
                    // Stop input if ownership was lost; never inject into a foreign foreground window.
                    if (pressed && Native.GetForegroundWindow() == handle) Mouse(handle, 4);
                }
            });
        }
    }

    private static void EnsureOwned(IntPtr handle)
    {
        Native.GetWindowThreadProcessId(handle, out uint process);
        if (process != Environment.ProcessId || Native.GetForegroundWindow() != handle)
            throw new InvalidOperationException("OWNED_PHYSICAL_INPUT_UNAVAILABLE");
    }
    private static void Mouse(IntPtr handle, uint flags)
    { EnsureOwned(handle); Send(new Input { Type = 0, Data = new InputUnion { Mouse = new MouseInput { Flags = flags } } }); }
    private static void Key(IntPtr handle, ushort key)
    {
        EnsureOwned(handle);
        Send(new Input { Type = 1, Data = new InputUnion { Keyboard = new KeyboardInput { Key = key } } });
        Send(new Input { Type = 1, Data = new InputUnion { Keyboard = new KeyboardInput { Key = key, Flags = 2 } } });
    }
    private static void Send(Input input)
    { if (Native.SendInput(1, [input], Marshal.SizeOf<Input>()) != 1) throw new InvalidOperationException("OWNED_SENDINPUT_FAILED"); }
    [StructLayout(LayoutKind.Sequential)] private struct Input { internal uint Type; internal InputUnion Data; }
    [StructLayout(LayoutKind.Explicit, Size = 32)] private struct InputUnion
    { [FieldOffset(0)] internal MouseInput Mouse; [FieldOffset(0)] internal KeyboardInput Keyboard; }
    [StructLayout(LayoutKind.Sequential)] private struct MouseInput
    { internal int X, Y; internal uint Data, Flags, Time; internal UIntPtr Extra; }
    [StructLayout(LayoutKind.Sequential)] private struct KeyboardInput
    { internal ushort Key, Scan; internal uint Flags, Time; internal UIntPtr Extra; }
    private static class Native
    {
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
        [DllImport("user32.dll")] internal static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll", SetLastError = true)] internal static extern uint SendInput(uint count, Input[] inputs, int size);
    }
}
