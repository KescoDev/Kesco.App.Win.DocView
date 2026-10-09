using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using Condition = System.Windows.Automation.Condition;

namespace DocView.UiAutomation;

/// <summary>Targets one explicit HWND/PID, preferring UIA patterns and validating native input before dispatch.</summary>
/// <remarks>
/// Only executables beneath this checkout/legacy or a receipt-validated sibling stand publication are eligible.
/// No windows, automation elements, processes, streams or GDI handles are retained between commands.
/// Keyboard/mouse actions require foreground ownership; point actions additionally reject an occluding window.
/// UIA calls run synchronously in this disposable tool process, bounded by the launcher deadline.
/// </remarks>
internal static class WindowDriver
{
    private static string CheckoutRoot
    {
        get
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "AGENTS.md"))) directory = directory.Parent;
            return directory?.FullName ?? throw new InvalidOperationException("Run the built tool inside the DocView checkout.");
        }
    }

    /// <summary>Rejects unrelated applications before reading their UI or injecting input.</summary>
    internal static bool IsAllowed(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            string path = Path.GetFullPath(process.MainModule?.FileName ?? "");
            string root = CheckoutRoot;
            string baseline = Path.Combine(Directory.GetParent(root)!.FullName, "docView_old");
            return new[] { root, baseline }.Any(x => path.StartsWith(x.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                || IsStandPublication(path, root);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return false; }
    }

    /// <summary>Allows only the main executable of a known x64 test publication in the dedicated sibling publish directory.</summary>
    /// <remarks>No arbitrary external path is accepted. The bounded receipt, exact file identity/size and ordinary directory
    /// protect the test scope; this is not a signature/trust decision for production distribution.</remarks>
    private static bool IsStandPublication(string executable, string checkout)
    {
        try
        {
            var folder = new DirectoryInfo(Path.GetDirectoryName(executable)!);
            string publishRoot = Path.Combine(Directory.GetParent(checkout)!.FullName, "publish");
            string executableName = Path.GetFileName(executable);
            if (!(executableName.Equals("DocView.exe", StringComparison.OrdinalIgnoreCase)
                    || executableName.Equals("DocView.Presentation.Wpf.exe", StringComparison.OrdinalIgnoreCase))
                || !string.Equals(folder.Parent?.FullName, publishRoot, StringComparison.OrdinalIgnoreCase)
                || !folder.Name.StartsWith("DocView-win-x64-", StringComparison.Ordinal)
                || folder.Attributes.HasFlag(FileAttributes.ReparsePoint)
                || new DirectoryInfo(publishRoot).Attributes.HasFlag(FileAttributes.ReparsePoint)) return false;
            string receipt = Path.Combine(folder.FullName, "publish-receipt.json");
            if (new FileInfo(receipt).Length > 4096) return false;
            using var stream = File.OpenRead(receipt);
            using var document = System.Text.Json.JsonDocument.Parse(stream, new() { MaxDepth = 4 });
            var facts = document.RootElement;
            return facts.GetProperty("RuntimeIdentifier").GetString() == "win-x64"
                && (facts.GetProperty("MainSelfContained").GetBoolean()
                    || (facts.TryGetProperty("PrivateSharedRuntime", out var shared) && shared.GetBoolean()
                        && File.Exists(Path.Combine(folder.FullName, "Runtime", "docview-private-runtime.json"))))
                && facts.GetProperty("MainSingleFile").GetBoolean()
                && facts.GetProperty("MainExecutable").GetString() == executableName
                && facts.GetProperty("MainBytes").GetInt64() == new FileInfo(executable).Length;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException
            or InvalidOperationException or KeyNotFoundException or ArgumentException)
        { return false; }
    }

    /// <summary>Runs a single request. Returned descriptions omit textbox values and supplied input text.</summary>
    internal static object Execute(Request request)
    {
        if (request.Action == "list")
        {
            var windows = new List<object>();
            NativeMethods.EnumWindows((window, _) =>
            {
                NativeMethods.GetWindowThreadProcessId(window, out uint id);
                if (NativeMethods.IsWindowVisible(window) && IsAllowed((int)id))
                {
                    var element = AutomationElement.FromHandle(window);
                    windows.Add(new { ProcessId = id, WindowHandle = window.ToInt64(), Title = element.Current.Name });
                }
                return true;
            }, IntPtr.Zero);
            return windows;
        }
        IntPtr handle = Resolve(request);
        var root = AutomationElement.FromHandle(handle);
        if (request.Action == "inspect")
        {
            var controls = new List<object>();
            var queue = new Queue<(AutomationElement Element, int Depth)>();
            queue.Enqueue((root, 0));
            while (queue.Count > 0 && controls.Count < 500)
            {
                var item = queue.Dequeue();
                var state = item.Element.Current;
                controls.Add(new { state.AutomationId, state.Name, ControlType = state.ControlType.ProgrammaticName, state.IsEnabled, state.IsOffscreen, Bounds = state.BoundingRectangle.ToString(System.Globalization.CultureInfo.InvariantCulture), item.Depth });
                if (item.Depth >= 6) continue;
                var child = TreeWalker.ControlViewWalker.GetFirstChild(item.Element);
                while (child is not null && queue.Count < 500)
                {
                    queue.Enqueue((child, item.Depth + 1));
                    child = TreeWalker.ControlViewWalker.GetNextSibling(child);
                }
            }
            return new { ProcessId = request.ProcessId, WindowHandle = handle.ToInt64(), Controls = controls, Limit = 500 };
        }
        if (request.Action == "screenshot")
        {
            string file = Capture(handle, request.OutputPath ?? throw new ArgumentException("OutputPath is required."));
            return new { Action = request.Action, File = file, WindowHandle = handle.ToInt64() };
        }
        // Semantic UIA patterns address an element of the verified HWND directly; they do not
        // inject global input and do not require Windows foreground-stealing permission.
        if (request.Action == "key" && (request.AutomationId is not null || request.Name is not null)) Find(root, request).SetFocus();
        if (request.Action is not ("invoke" or "toggle" or "select" or "close" or "set-text")) Focus(handle, request.ProcessId);
        switch (request.Action)
        {
            case "close":
                // WindowPattern.Close acknowledged the background owner request
                // without raising Closing while an owned WPF dialog stayed open.
                // A standard WM_CLOSE addresses the already validated HWND; it
                // still lets application guards/asynchronous cleanup handle close.
                // Dispatch acknowledgement is not proof that the window closed.
                if (!NativeMethods.PostMessage(handle, 0x0010, IntPtr.Zero, IntPtr.Zero))
                    throw new InvalidOperationException("Windows rejected the scoped close request.");
                break;
            case "focus": break;
            case "invoke":
                var button = Find(root, request);
                if (!button.TryGetCurrentPattern(InvokePattern.Pattern, out object invoke)) throw new InvalidOperationException("Control has no InvokePattern.");
                ((InvokePattern)invoke).Invoke();
                break;
            case "toggle":
                var toggle = Find(root, request);
                if (!toggle.TryGetCurrentPattern(TogglePattern.Pattern, out object togglePattern)) throw new InvalidOperationException("Control has no TogglePattern.");
                ((TogglePattern)togglePattern).Toggle();
                break;
            case "select":
                var item = Find(root, request);
                if (!item.TryGetCurrentPattern(SelectionItemPattern.Pattern, out object selection)) throw new InvalidOperationException("Control has no SelectionItemPattern.");
                ((SelectionItemPattern)selection).Select();
                break;
            case "set-text":
                var input = Find(root, request);
                if (input.Current.IsPassword) throw new InvalidOperationException("Do not supply credentials through this diagnostic tool.");
                if (!input.TryGetCurrentPattern(ValuePattern.Pattern, out object value)) throw new InvalidOperationException("Control has no ValuePattern.");
                ((ValuePattern)value).SetValue(request.Text ?? "");
                break;
            case "key":
                if (request.AutomationId is not null || request.Name is not null) Find(root, request).SetFocus();
                RequireForeground(request.ProcessId);
                SendKey(request.Key ?? throw new ArgumentException("Key is required."));
                break;
            case "move":
            case "click":
                Move(handle, request.ProcessId, request.X, request.Y);
                if (request.Action == "click") NativeMethods.Send(NativeMethods.Mouse(2), NativeMethods.Mouse(4));
                break;
            case "drag":
                if (request.Key is not null && !string.Equals(request.Key, "CTRL", StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("Drag supports only the optional CTRL modifier.");
                Move(handle, request.ProcessId, request.X, request.Y);
                try
                {
                    if (request.Key is not null) NativeMethods.Send(NativeMethods.Key(0x11));
                    NativeMethods.Send(NativeMethods.Mouse(2));
                    for (int i = 1; i <= 20; i++)
                    {
                        Move(handle, request.ProcessId, request.X + (request.EndX - request.X) * i / 20, request.Y + (request.EndY - request.Y) * i / 20);
                        Thread.Sleep(20); // Dedicated automation process; never an application UI thread.
                    }
                }
                finally
                {
                    try { NativeMethods.Send(NativeMethods.Mouse(4)); }
                    finally { if (request.Key is not null) NativeMethods.Send(NativeMethods.Key(0x11, true)); }
                }
                break;
            default: throw new ArgumentException("Unsupported action.");
        }
        return new { request.Action, request.ProcessId, WindowHandle = handle.ToInt64(), Success = true, CoordinateFallback = request.Action is "move" or "click" or "drag" };
    }

    /// <summary>Resolves a requested child dialog or the main window, checking HWND ownership before UIA access.</summary>
    internal static IntPtr Resolve(Request request)
    {
        if (!IsAllowed(request.ProcessId)) throw new InvalidOperationException("Target executable is outside the two DocView workspaces.");
        using var process = Process.GetProcessById(request.ProcessId);
        IntPtr handle = request.WindowHandle == 0 ? process.MainWindowHandle : new IntPtr(request.WindowHandle);
        if (request.WindowHandle == 0)
        {
            // WPF tooltips can temporarily become Process.MainWindowHandle. Prefer the application's stable UIA identity;
            // dialogs still require an explicit HWND. Other allowed executables retain their existing resolution path.
            NativeMethods.EnumWindows((candidate, _) =>
            {
                NativeMethods.GetWindowThreadProcessId(candidate, out uint candidateOwner);
                if (candidateOwner != request.ProcessId || !NativeMethods.IsWindowVisible(candidate)) return true;
                try
                {
                    if (AutomationElement.FromHandle(candidate).Current.AutomationId == "DocView.MainWindow")
                    { handle = candidate; return false; }
                }
                catch (ElementNotAvailableException) { }
                return true;
            }, IntPtr.Zero);
        }
        NativeMethods.GetWindowThreadProcessId(handle, out uint owner);
        if (handle == IntPtr.Zero || owner != request.ProcessId || !NativeMethods.IsWindowVisible(handle))
            throw new InvalidOperationException("Target must be a visible window owned by the specified process.");
        return handle;
    }

    /// <summary>Requires one semantic match in the requested physical window; owned child windows are independent scopes.</summary>
    internal static AutomationElement Find(AutomationElement root, Request request)
    {
        if (string.IsNullOrEmpty(request.AutomationId) && string.IsNullOrEmpty(request.Name)) throw new ArgumentException("AutomationId or Name is required.");
        var conditions = new List<Condition>();
        if (!string.IsNullOrEmpty(request.AutomationId)) conditions.Add(new PropertyCondition(AutomationElement.AutomationIdProperty, request.AutomationId));
        if (!string.IsNullOrEmpty(request.Name)) conditions.Add(new PropertyCondition(AutomationElement.NameProperty, request.Name));
        // Native common dialogs can assign the same ID/name to a ComboBox and its inner Edit.
        if (request.ControlType is { } kind) conditions.Add(new PropertyCondition(AutomationElement.ControlTypeProperty, kind switch
        {
            "Edit" => ControlType.Edit,
            "ComboBox" => ControlType.ComboBox,
            "Button" => ControlType.Button,
            "ListItem" => ControlType.ListItem,
            _ => throw new ArgumentException("Unsupported control type selector.")
        }));
        Condition condition = conditions.Count == 1 ? conditions[0] : new AndCondition(conditions.ToArray());
        var matches = root.FindAll(TreeScope.Descendants, condition).Cast<AutomationElement>()
            .Where(element => IsInWindow(element, root)).ToArray();
        if (matches.Length != 1) throw new InvalidOperationException($"Selector matched {matches.Length} controls; expected exactly one.");
        if (!matches[0].Current.IsEnabled) throw new InvalidOperationException("Control is disabled.");
        return matches[0];
    }

    /// <summary>UIA nests owned top-level WPF windows below their owner; stop at the first Window so shared IDs never cross that boundary.</summary>
    private static bool IsInWindow(AutomationElement element, AutomationElement root)
    {
        AutomationElement? current = element;
        for (int depth = 0; current is not null && depth < 64; depth++)
        {
            if (current.Equals(root)) return true;
            if (current.Current.ControlType == ControlType.Window) return false;
            current = TreeWalker.ControlViewWalker.GetParent(current);
        }
        return false;
    }

    /// <summary>Requests activation of the exact owned HWND, preserving its visual state and refusing foreign foreground input.</summary>
    /// <remarks>The disposable launcher owns the provider deadline. Only an enabled non-modal target may use
    /// minimize/restore after an activation refusal; no foreground-lock settings or other input queues change.</remarks>
    internal static void Focus(IntPtr window, int processId)
    {
        NativeMethods.GetWindowThreadProcessId(NativeMethods.GetForegroundWindow(), out uint foregroundOwner);
        if (foregroundOwner == processId && NativeMethods.GetForegroundWindow() == window) return;
        if (NativeMethods.IsIconic(window)) NativeMethods.ShowWindow(window, 9);
        // UIA asks the verified owned window to activate through its provider. A native
        // SetForegroundWindow request alone is often denied after a common-dialog transition.
        // This remains bounded by the launcher; native input still requires the exact PID below.
        try { AutomationElement.FromHandle(window).SetFocus(); }
        catch (Exception error) when (error is ElementNotAvailableException or ElementNotEnabledException or InvalidOperationException) { }
        NativeMethods.SetForegroundWindow(window);
        // Activation crosses process input queues; a successful request is not necessarily visible immediately.
        var deadline = Stopwatch.StartNew();
        while (deadline.ElapsedMilliseconds < 1000)
        {
            NativeMethods.GetWindowThreadProcessId(NativeMethods.GetForegroundWindow(), out uint owner);
            if (owner == processId) return;
            Thread.Sleep(20); // Dedicated automation process, not the application's Dispatcher.
        }
        // Windows may deny a background helper's activation after an owned menu transition.
        // Ask only the verified, enabled target provider to restore its own visual state.
        // This neither changes foreground-lock settings nor attaches unrelated input queues.
        var target = AutomationElement.FromHandle(window);
        if (target.Current.IsEnabled && target.TryGetCurrentPattern(WindowPattern.Pattern, out object pattern))
        {
            var ownedWindow = (WindowPattern)pattern;
            var prior = ownedWindow.Current.WindowVisualState;
            if (!ownedWindow.Current.IsModal)
            {
                ownedWindow.SetWindowVisualState(WindowVisualState.Minimized);
                ownedWindow.SetWindowVisualState(prior == WindowVisualState.Minimized ? WindowVisualState.Normal : prior);
                NativeMethods.SetForegroundWindow(window);
                deadline.Restart();
                while (deadline.ElapsedMilliseconds < 1000)
                {
                    NativeMethods.GetWindowThreadProcessId(NativeMethods.GetForegroundWindow(), out uint owner);
                    if (owner == processId) return;
                    Thread.Sleep(20);
                }
            }
        }
        RequireForeground(processId);
    }

    private static void RequireForeground(int processId)
    {
        NativeMethods.GetWindowThreadProcessId(NativeMethods.GetForegroundWindow(), out uint owner);
        if (owner != processId) throw new InvalidOperationException($"Target PID {processId} did not acquire foreground PID {owner}; no input sent.");
    }

    private static void Move(IntPtr window, int processId, int x, int y)
    {
        RequireForeground(processId);
        if (!NativeMethods.GetWindowRect(window, out var bounds) || x < 0 || y < 0 || x >= bounds.Right - bounds.Left || y >= bounds.Bottom - bounds.Top)
            throw new ArgumentOutOfRangeException(nameof(x), "Coordinates must be inside the target window.");
        var point = new NativeMethods.Point { X = bounds.Left + x, Y = bounds.Top + y };
        NativeMethods.GetWindowThreadProcessId(NativeMethods.WindowFromPoint(point), out uint owner);
        if (owner != processId) throw new InvalidOperationException("Another process covers this point; no mouse action sent.");
        if (!NativeMethods.SetCursorPos(point.X, point.Y)) throw new InvalidOperationException("Mouse move failed.");
    }

    /// <summary>Injects a restricted key chord and releases every modifier even when Windows rejects input.</summary>
    private static void SendKey(string chord)
    {
        ushort Parse(string key) => key.ToUpperInvariant() switch
        {
            "CTRL" => 0x11,
            "SHIFT" => 0x10,
            "ALT" => 0x12,
            "ENTER" => 0x0D,
            "TAB" => 9,
            "ESC" => 0x1B,
            "SPACE" => 0x20,
            "BACKSPACE" => 8,
            "DELETE" => 0x2E,
            "LEFT" => 0x25,
            "UP" => 0x26,
            "RIGHT" => 0x27,
            "DOWN" => 0x28,
            "HOME" => 0x24,
            "END" => 0x23,
            "F4" => 0x73,
            "F10" => 0x79,
            _ when key.Length == 1 && char.IsAsciiLetterOrDigit(key[0]) => char.ToUpperInvariant(key[0]),
            _ => throw new ArgumentException("Unsupported key chord.")
        };
        var keys = chord.Split('+').Select(Parse).ToArray();
        if (keys.Length is < 1 or > 4) throw new ArgumentException("A chord requires one to four keys.");
        try { foreach (var key in keys) NativeMethods.Send(NativeMethods.Key(key)); }
        finally { foreach (var key in keys.Reverse()) NativeMethods.Send(NativeMethods.Key(key, true)); }
    }

    /// <summary>Captures only the HWND via PrintWindow. Owns all temporary DCs, HBITMAP and the output stream.</summary>
    /// <remarks>32 million pixels is a deliberate memory bound. GPU/protected windows may render blank and require manual assessment.</remarks>
    private static string Capture(IntPtr window, string outputPath)
    {
        if (NativeMethods.IsIconic(window)) throw new InvalidOperationException("Restore the target window before capture.");
        if (!NativeMethods.GetWindowRect(window, out var rect)) throw new InvalidOperationException("Cannot read window bounds.");
        int width = rect.Right - rect.Left, height = rect.Bottom - rect.Top;
        if (width <= 0 || height <= 0 || (long)width * height > 32_000_000) throw new InvalidOperationException("Window capture exceeds the configured size limit.");
        string path = Path.GetFullPath(outputPath);
        if (!path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Screenshot output must be PNG.");
        IntPtr source = NativeMethods.GetWindowDC(window), target = IntPtr.Zero, bitmap = IntPtr.Zero, previous = IntPtr.Zero;
        try
        {
            if (source == IntPtr.Zero) throw new InvalidOperationException("Window DC unavailable.");
            target = NativeMethods.CreateCompatibleDC(source);
            bitmap = NativeMethods.CreateCompatibleBitmap(source, width, height);
            if (target == IntPtr.Zero || bitmap == IntPtr.Zero) throw new InvalidOperationException("Capture allocation failed.");
            previous = NativeMethods.SelectObject(target, bitmap);
            if (!NativeMethods.PrintWindow(window, target, 2)) throw new InvalidOperationException("PrintWindow failed.");
            var image = Imaging.CreateBitmapSourceFromHBitmap(bitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            encoder.Save(stream);
            return path;
        }
        finally
        {
            if (previous != IntPtr.Zero) NativeMethods.SelectObject(target, previous);
            if (bitmap != IntPtr.Zero) NativeMethods.DeleteObject(bitmap);
            if (target != IntPtr.Zero) NativeMethods.DeleteDC(target);
            if (source != IntPtr.Zero) NativeMethods.ReleaseDC(window, source);
        }
    }
}
