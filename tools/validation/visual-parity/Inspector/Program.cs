using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text.Json;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Capturing;
using FlaUI.UIA2;
using FlaUI.UIA3;

// Read-only diagnostic tool: never invokes patterns, injects input, changes focus or closes a target.
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length is not (3 or 4)) throw new ArgumentException("Usage: Inspector <pid> <UIA2|UIA3> <new-output-directory> [owned-hwnd-decimal]");
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        int observerAwareness = GetAwarenessFromDpiAwarenessContext(GetThreadDpiAwarenessContext());
        if (observerAwareness != 2) throw new InvalidOperationException("Per-monitor-aware inspector required for unambiguous physical coordinate observation.");
        int pid = int.Parse(args[0]); string backend = args[1], output = Path.GetFullPath(args[2]);
        if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any()) throw new IOException("Fresh output required.");
        Directory.CreateDirectory(output);
        using var process = Process.GetProcessById(pid);
        var handle = args.Length == 4 ? new IntPtr(long.Parse(args[3])) : process.MainWindowHandle;
        var initial = Observe(handle, pid);
        using FlaUI.Core.AutomationBase automation = backend switch { "UIA2" => new UIA2Automation(), "UIA3" => new UIA3Automation(), _ => throw new ArgumentException("Unknown backend.") };
        var window = automation.FromHandle(handle);
        if (window.Properties.ProcessId.Value != pid) throw new InvalidOperationException("Target identity changed.");
        var bounds = initial.ClientScreen;
        var rows = new List<object>(); var watch = Stopwatch.StartNew();
        string Safe(Func<string> read) { try { return read(); } catch { return "<unsupported>"; } }
        void Visit(AutomationElement element, int? parent, int depth)
        {
            if (rows.Count >= 2000 || depth > 24 || watch.Elapsed > TimeSpan.FromSeconds(20)) throw new InvalidOperationException("Diagnostic tree budget exceeded.");
            int index = rows.Count; var rect = element.BoundingRectangle;
            rows.Add(new { Index = index, Parent = parent, Depth = depth, AutomationId = Safe(() => element.AutomationId),
                Name = Safe(() => element.Name), ClassName = Safe(() => element.ClassName), ControlType = Safe(() => element.ControlType.ToString()),
                Enabled = Safe(() => element.IsEnabled.ToString()), Offscreen = Safe(() => element.IsOffscreen.ToString()),
                BoundsPx = new { X = rect.Left - bounds.Left, Y = rect.Top - bounds.Top, Width = rect.Width, Height = rect.Height } });
            foreach (var child in element.FindAllChildren()) Visit(child, index, depth + 1);
        }
        Visit(window, null, 0);
        // Actual desktop/compositor capture at native physical pixel size; no RenderTargetBitmap or resizing.
        // UIA traversal may take seconds. Never bind its stale target/bounds to later unrelated desktop pixels.
        void RequireStable()
        { if (Observe(handle, pid) != initial) throw new InvalidOperationException("Target window/client bounds, origin, DPI or identity changed during collection; no passport is published."); }
        RequireStable();
        using var clientCapture = Capture.Rectangle(bounds);
        RequireStable();
        using var wholeCapture = Capture.Rectangle(initial.WindowScreen);
        RequireStable();
        clientCapture.ToFile(Path.Combine(output, "client.png"));
        wholeCapture.ToFile(Path.Combine(output, "window.png"));
        var dpi = initial.WindowDpi;
        var receipt = new { Tool = "FlaUI read-only inspector", Backend = backend, FlaUI = "5.0.0", Pid = pid,
            ProcessStartedUtc = process.StartTime.ToUniversalTime(), ProcessName = process.ProcessName, WindowHandle = handle.ToInt64(),
            ClientPx = new { Width = bounds.Width, Height = bounds.Height }, TargetWindowDpi = dpi, TargetWindowDpiScale = dpi / 96d,
            TargetWindowDpiAwareness = initial.Awareness, ObserverDpiAwareness = observerAwareness,
            CaptureIdentityAndBoundsRevalidatedBeforeAndAfter = true, WindowScreenPx = initial.WindowScreen,
            PhysicalMonitorDpi = (uint?)null, PhysicalMonitorDpiStatus = "UNKNOWN", PhysicalMonitorDpiEvidence = (string?)null,
            CoordinateSpaces = new { Capture = "Native desktop screen pixels", Client = "ClientToScreen/GetClientRect observed by per-monitor-aware inspector", Uia = "UIA screen physical bounding rectangles translated by client origin" },
            Capture = "Physical desktop pixels; target must be unobscured; no resampling", FontProperties = "UIA does not expose complete WPF/WinForms font/layout properties; supplement runtime/source passport",
            ObservedUtc = DateTime.UtcNow, Nodes = rows };
        File.WriteAllText(Path.Combine(output, "passport.json"), JsonSerializer.Serialize(receipt, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine(JsonSerializer.Serialize(new { Pid = pid, Backend = backend, Nodes = rows.Count, TargetWindowDpi = dpi, PhysicalMonitorDpiStatus = "UNKNOWN", bounds.Width, bounds.Height })); return 0;
    }
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [DllImport("user32.dll")] private static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr handle, out RECT value);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr handle, ref POINT value);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr handle);
    [DllImport("user32.dll")] private static extern IntPtr GetWindowDpiAwarenessContext(IntPtr handle);
    [DllImport("user32.dll")] private static extern int GetAwarenessFromDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool GetCursorPos(out POINT point);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32.dll")] private static extern IntPtr GetThreadDpiAwarenessContext();
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out RECT rectangle);
    private sealed record CaptureState(Rectangle ClientScreen, Rectangle WindowScreen, uint WindowDpi, int Awareness);
    private static CaptureState Observe(IntPtr handle, int pid)
    {
        GetWindowThreadProcessId(handle, out uint owner);
        if (handle == IntPtr.Zero || owner != pid) throw new InvalidOperationException("Exact target HWND/PID changed or is unavailable.");
        if (!GetCursorPos(out _)) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), "Interactive desktop unavailable; physical capture is NOT_RUN.");
        if (GetForegroundWindow() != handle) throw new InvalidOperationException("Exact target is no longer foreground; no input or activation is injected.");
        if (!GetClientRect(handle, out var client) || client.Right <= 0 || client.Bottom <= 0 || !GetWindowRect(handle, out var outer) || outer.Right <= outer.Left || outer.Bottom <= outer.Top)
            throw new InvalidOperationException("Valid client and window bounds required.");
        var origin = new POINT(); if (!ClientToScreen(handle, ref origin)) throw new InvalidOperationException("Client screen origin unavailable.");
        return new(new Rectangle(origin.X, origin.Y, client.Right, client.Bottom), Rectangle.FromLTRB(outer.Left, outer.Top, outer.Right, outer.Bottom),
            GetDpiForWindow(handle), GetAwarenessFromDpiAwarenessContext(GetWindowDpiAwarenessContext(handle)));
    }
}
