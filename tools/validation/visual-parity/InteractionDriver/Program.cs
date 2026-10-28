using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Capturing;
using FlaUI.UIA3;

// A root coordinator attests only its own diagnostic fixtures. This executable never launches a target.
internal static class Program
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };
    private static readonly List<object> Events = [];
    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private static readonly (int Vk, string Name)[] GuardedInputs =
    [
        (0x10, "Shift"), (0xA0, "LeftShift"), (0xA1, "RightShift"),
        (0x11, "Ctrl"), (0xA2, "LeftCtrl"), (0xA3, "RightCtrl"),
        (0x12, "Alt"), (0xA4, "LeftAlt"), (0xA5, "RightAlt"),
        (0x5B, "LeftWin"), (0x5C, "RightWin"),
        (0x01, "LeftMouse"), (0x02, "RightMouse"), (0x04, "MiddleMouse"),
        (0x05, "X1Mouse"), (0x06, "X2Mouse")
    ];
    private static Request request = null!;
    private static Ownership owner = null!;
    private static Process target = null!;
    private static UIA3Automation automation = null!;
    private static AutomationElement root = null!;
    private static Rectangle originalBounds;
    private static IntPtr Hwnd => new(owner.WindowHandle);
    private static string output = "";

    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            if (args.Length != 1) throw new ArgumentException("Usage: InteractionDriver <absolute-request.json>; always use Run-Interaction.ps1.");
            request = Read<Request>(QaPath(args[0]));
            output = QaPath(request.OutputDirectory);
            if (Directory.Exists(output)) throw new IOException("Output must be a new directory.");
            Directory.CreateDirectory(output);
            owner = Read<Ownership>(QaPath(request.OwnershipFile));
            if (owner.SchemaVersion != 1 || owner.Purpose != "A66_ROOT_OWNED_FIXTURE" || !owner.RootCreatedProcess || owner.Scenario is not ("Search" or "Archive" or "Output" or "Display"))
                throw new InvalidOperationException("Root-created fixture attestation required.");
            target = Process.GetProcessById(owner.Pid);
            if (target.StartTime.ToUniversalTime() != owner.ProcessStartedUtc.ToUniversalTime()) throw new InvalidOperationException("PID start-time mismatch.");
            string image = Path.GetFullPath(target.MainModule!.FileName);
            if (!image.Equals(Path.GetFullPath(owner.Executable), StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Process image differs from root receipt.");
            bool display = request.Command == "display-inspect";
            if (display)
            {
                if (owner.Scenario != "Display" || target.ProcessName != "SystemSettings") throw new InvalidOperationException("Display inventory permits only exact SystemSettings PID/HWND.");
            }
            else
            {
                if (owner.Scenario == "Display" || !(target.ProcessName == "FixtureHost" || Regex.IsMatch(target.ProcessName, "^Legacy[A-Za-z0-9]*Fixture(?:[-v0-9]*)?$", RegexOptions.IgnoreCase)))
                    throw new InvalidOperationException("Only FixtureHost or Legacy*Fixture process allowed.");
                if (target.ProcessName != "FixtureHost") QaPath(image);
                else if (!image.StartsWith(FixtureHostBin(), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("FixtureHost must be the repository diagnostic helper.");
                var ready = Read<JsonElement>(QaPath(owner.ReadyFile));
                if (ready.GetProperty("Pid").GetInt32() != owner.Pid || ready.GetProperty("WindowHandle").GetInt64() != owner.WindowHandle)
                    throw new InvalidOperationException("Ready PID/HWND differ from ownership receipt.");
            }
            if (!SetProcessDpiAwarenessContext(new IntPtr(-4)) && GetAwarenessFromDpiAwarenessContext(GetThreadDpiAwarenessContext()) != 2)
                throw new InvalidOperationException("Per-monitor physical-pixel awareness required.");
            bool activate = request.Command == "activate-owned";
            if (activate && (request.AutomationId.Length != 0 || request.Role.Length != 0 || request.Key.Length != 0)) throw new ArgumentException("Owned caption activation takes no control selector, key or coordinates.");
            originalBounds = activate ? ObserveForCaptionActivation(false) : Observe(false);
            using (automation = new UIA3Automation())
            {
                automation.ConnectionTimeout = TimeSpan.FromSeconds(2);
                automation.TransactionTimeout = TimeSpan.FromSeconds(2);
                root = automation.FromHandle(Hwnd);
                if (root.Properties.ProcessId.Value != owner.Pid || root.AutomationId != owner.ExpectedRootAutomationId)
                    throw new InvalidOperationException("Exact root PID/AutomationId mismatch (empty ID must be explicit).");
                if (activate)
                {
                    Write("before-activation.json", new { owner.Pid, owner.WindowHandle, Root = Fact(root), WindowBoundsPx = originalBounds, ForegroundHwnd = GetForegroundWindow().ToInt64(), ForeignFocusNotInspected = true, ObservedUtc = DateTime.UtcNow });
                    void ValidateOwnedCaptionRoot()
                    {
                        ObserveForCaptionActivation(true);
                        if (root.Properties.ProcessId.Value != owner.Pid || root.AutomationId != owner.ExpectedRootAutomationId) throw new InvalidOperationException("Owned UIA root changed before caption activation.");
                    }
                    var activation = OwnedCaptionActivation.Activate(Hwnd, owner.Pid, ValidateOwnedCaptionRoot,
                        (batch, phase) => RequireClearInputState(batch, phase, []), value => Events.Add(value));
                    Write("activation.json", activation);
                    Snapshot("after"); // Full ordinary foreground guard is mandatory after the single caption click.
                }
                else
                {
                    Snapshot("before");
                    switch (request.Command)
                    {
                        case "inspect": case "display-inspect": break;
                        case "click-safe-control": Click(ResolveAllowed()); break;
                        case "keys": Keys(); break;
                        case "date": Date(); break;
                        case "close-request":
                            if (target.ProcessName != "FixtureHost") throw new InvalidOperationException("Legacy close is only exact-root Escape through keys.");
                            Observe(true);
                            using (File.Open(Path.Combine(Path.GetDirectoryName(QaPath(owner.ReadyFile))!, "close.request"), FileMode.CreateNew)) { }
                            Events.Add(new { Action = "OwnedCloseRequest", Utc = DateTime.UtcNow });
                            break;
                        default: throw new ArgumentException("Unsupported command.");
                    }
                    if (request.Command != "close-request") Snapshot("after");
                }
            }
            Write("result.json", new { SchemaVersion = 1, Status = "OBSERVED", request.Command, owner.Scenario, owner.Pid, owner.WindowHandle, Events,
                InputAcceptanceIsNotBehavioralPass = true, ElapsedMs = Clock.ElapsedMilliseconds, ObservedUtc = DateTime.UtcNow });
            return 0;
        }
        catch (Exception error)
        {
            if (output.Length != 0 && Directory.Exists(output)) Write("failure.json", new { SchemaVersion = 1, Status = "FAILED_OR_PARTIAL", Error = error.ToString(), Events, ElapsedMs = Clock.ElapsedMilliseconds });
            Console.Error.WriteLine(error.Message); return 2;
        }
        finally { target?.Dispose(); }
    }

    private static T Read<T>(string path) => JsonSerializer.Deserialize<T>(File.ReadAllText(path), Json) ?? throw new InvalidDataException(path);
    private static string FixtureHostBin()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (d.Name == "InteractionDriver") return Path.Combine(d.Parent!.FullName, "FixtureHost", "bin") + Path.DirectorySeparatorChar;
        throw new InvalidOperationException("Run the driver from its own project output directory.");
    }
    private static void Write(string name, object data) => File.WriteAllText(Path.Combine(output, name), JsonSerializer.Serialize(data, Json));
    private static string QaPath(string path)
    {
        if (!Path.IsPathFullyQualified(path)) throw new ArgumentException("Absolute QA paths required.");
        string full = Path.GetFullPath(path);
        if (!Regex.IsMatch(full, @"^C:\\Dev\\StandRecovery-[^\\]+\\", RegexOptions.IgnoreCase)) throw new ArgumentException("Only new root-owned C:\\Dev\\StandRecovery-* QA paths accepted.");
        return full;
    }
    private static Rectangle Observe(bool stable)
    {
        if (Clock.Elapsed > TimeSpan.FromSeconds(22)) throw new TimeoutException("Internal 22-second budget exhausted; external supervisor remains mandatory.");
        GetWindowThreadProcessId(Hwnd, out uint pid);
        if (pid != owner.Pid || !IsWindowVisible(Hwnd) || !GetWindowRect(Hwnd, out var r) || r.Right <= r.Left || r.Bottom <= r.Top || GetForegroundWindow() != Hwnd)
            throw new InvalidOperationException("Exact owned visible root must remain foreground.");
        if (!GetCursorPos(out _) || target.HasExited || target.StartTime.ToUniversalTime() != owner.ProcessStartedUtc.ToUniversalTime()) throw new InvalidOperationException("Interactive desktop/identity unavailable.");
        var bounds = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
        if (stable && bounds != originalBounds) throw new InvalidOperationException("Window bounds changed.");
        return bounds;
    }
    private static Rectangle ObserveForCaptionActivation(bool stable)
    {
        if (request.Command != "activate-owned" || owner.Scenario == "Display") throw new InvalidOperationException("Foreground exception belongs only to owned fixture caption activation.");
        if (Clock.Elapsed > TimeSpan.FromSeconds(22)) throw new TimeoutException("Caption activation budget exhausted.");
        GetWindowThreadProcessId(Hwnd, out uint pid);
        if (pid != owner.Pid || target.HasExited || target.StartTime.ToUniversalTime() != owner.ProcessStartedUtc.ToUniversalTime()
            || !target.MainModule!.FileName.Equals(Path.GetFullPath(owner.Executable), StringComparison.OrdinalIgnoreCase)
            || !IsWindowVisible(Hwnd) || !IsWindowEnabled(Hwnd) || !GetCursorPos(out _) || !GetWindowRect(Hwnd, out var r)) throw new InvalidOperationException("Exact owned enabled fixture/desktop/identity required before caption activation.");
        var bounds = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
        if (bounds.Width <= 0 || bounds.Height <= 0 || stable && bounds != originalBounds) throw new InvalidOperationException("Owned caption activation bounds invalid/changed.");
        return bounds;
    }
    private static bool WithinRoot(AutomationElement element)
        => Within(element, root);
    private static bool Within(AutomationElement element, AutomationElement ancestor)
    {
        if (element.Properties.ProcessId.Value != owner.Pid) return false;
        for (int i = 0; i < 40 && element is not null; i++, element = automation.TreeWalkerFactory.GetControlViewWalker().GetParent(element))
            if (element.Equals(ancestor)) return true;
        return false;
    }
    private static object Fact(AutomationElement e) => new { AutomationId = Safe(() => e.AutomationId), Name = Safe(() => e.Name),
        ClassName = Safe(() => e.ClassName), ControlType = Safe(() => e.ControlType.ToString()), Enabled = Safe(() => e.IsEnabled.ToString()),
        Offscreen = Safe(() => e.IsOffscreen.ToString()), HasKeyboardFocus = Safe(() => e.Properties.HasKeyboardFocus.Value.ToString()),
        IsKeyboardFocusable = Safe(() => e.Properties.IsKeyboardFocusable.Value.ToString()), BoundsPx = e.BoundingRectangle,
        Value = Safe(() => e.Patterns.Value.IsSupported ? e.Patterns.Value.Pattern.Value.Value : "<unsupported>"),
        Selected = Safe(() => e.Patterns.SelectionItem.IsSupported ? e.Patterns.SelectionItem.Pattern.IsSelected.Value.ToString() : "<unsupported>"),
        Patterns = new { Value = e.Patterns.Value.IsSupported, Invoke = e.Patterns.Invoke.IsSupported, SelectionItem = e.Patterns.SelectionItem.IsSupported,
            ExpandCollapse = e.Patterns.ExpandCollapse.IsSupported, Text = e.Patterns.Text.IsSupported, RangeValue = e.Patterns.RangeValue.IsSupported } };
    private static string Safe(Func<string> f) { try { return f(); } catch { return "<unavailable>"; } }
    private static void Snapshot(string phase)
    {
        Observe(true);
        AutomationElement[] nodes;
        if (request.Command == "display-inspect")
        {
            if (string.IsNullOrEmpty(request.AutomationId)) throw new InvalidOperationException("Display inventory needs root-observed exact scale ComboBox AutomationId.");
            nodes = root.FindAllDescendants(cf => cf.ByAutomationId(request.AutomationId));
            if (nodes.Length != 1 || nodes[0].ControlType.ToString() != "ComboBox" || !WithinRoot(nodes[0]))
                throw new InvalidOperationException("Exact observed display scale ComboBox unavailable/ambiguous; no settings navigation attempted.");
        }
        else nodes = root.FindAllDescendants();
        if (nodes.Length > 1600) throw new InvalidOperationException("UIA node budget exceeded.");
        var focus = automation.FocusedElement();
        Write(phase + ".json", new { SchemaVersion = 1, owner.Pid, owner.WindowHandle, owner.ExpectedRootAutomationId, ObservedUtc = DateTime.UtcNow,
            Root = Fact(root), Focus = focus is not null && WithinRoot(focus) ? Fact(focus) : null, Nodes = nodes.Select(Fact).ToArray(), WindowBoundsPx = originalBounds });
        Observe(true);
        using var capture = FlaUI.Core.Capturing.Capture.Rectangle(originalBounds);
        Observe(true);
        capture.ToFile(Path.Combine(output, phase + ".png"));
    }
    private static AutomationElement ResolveAllowed()
    {
        if (owner.Scenario == "Display") throw new InvalidOperationException("Settings inventory is strictly read-only.");
        var a = owner.AllowedControls.SingleOrDefault(x => x.AutomationId == request.AutomationId && x.Role == request.Role)
            ?? throw new InvalidOperationException("Exact observed control/role absent from root allowlist.");
        if (string.IsNullOrEmpty(a.AutomationId)) throw new InvalidOperationException("Input requires a nonempty exact AutomationId.");
        var observation = Read<JsonElement>(QaPath(a.ObservationFile));
        if (observation.GetProperty("Pid").GetInt32() != owner.Pid || observation.GetProperty("WindowHandle").GetInt64() != owner.WindowHandle)
            throw new InvalidOperationException("Observation belongs to another target.");
        var observed = observation.GetProperty("Nodes").EnumerateArray().Where(x => x.GetProperty("AutomationId").GetString() == a.AutomationId).ToArray();
        if (observed.Length != 1 || observed[0].GetProperty("ControlType").GetString() != a.ControlType || observed[0].GetProperty("Name").GetString() != a.Name)
            throw new InvalidOperationException("Selector must uniquely match exact observed control facts.");
        var matches = root.FindAllDescendants(cf => cf.ByAutomationId(a.AutomationId));
        if (matches.Length != 1) throw new InvalidOperationException("Missing or ambiguous live selector.");
        var e = matches[0];
        if (!WithinRoot(e) || e.ControlType.ToString() != a.ControlType || e.Name != a.Name || !e.IsEnabled || e.IsOffscreen)
            throw new InvalidOperationException("Live enabled/onscreen owned control must match observed name/type.");
        if (Regex.IsMatch(a.AutomationId, @"Accept|\.Send\b|\.Save\b|AddFiles|Download|Print|Scan", RegexOptions.IgnoreCase)
            || a.Role != "output-tab" && Regex.IsMatch(a.Name, @"Отправ|Сохран|Печат|Сканир|Добавить|Загрузить", RegexOptions.IgnoreCase))
            throw new InvalidOperationException("Effectful action is never allowed.");
        bool safe = (owner.Scenario, a.Role, a.ControlType) switch
        {
            ("Search", "search-category", "TreeItem" or "ListItem" or "TabItem") => true,
            ("Search", "search-field", "Edit" or "ComboBox" or "Tree") => true,
            ("Archive", "archive-date", "Edit") => true,
            ("Archive", "archive-calendar", "Button") => true,
            ("Output", "output-tab", "TabItem") => a.Name is "Editing" or "Output" or "Редактирование" or "Выгрузка" or "Вывод" or "Отправка",
            _ => false
        };
        if (!safe) throw new InvalidOperationException("Scenario/role/type is outside bounded safe-input set.");
        return e;
    }
    private static void Click(AutomationElement e)
    {
        Observe(true);
        var r = e.BoundingRectangle;
        var point = new POINT { X = (int)(r.Left + r.Width / 2), Y = (int)(r.Top + r.Height / 2) };
        if (r.Width <= 0 || r.Height <= 0 || !originalBounds.Contains(point.X, point.Y)) throw new InvalidOperationException("Click must be inside owned window/control bounds.");
        CheckPoint(point, e);
        int x = GetSystemMetrics(76), y = GetSystemMetrics(77), w = GetSystemMetrics(78), h = GetSystemMetrics(79);
        if (w <= 1 || h <= 1) throw new InvalidOperationException("Virtual desktop geometry unavailable.");
        void ValidateClickTarget(bool requireCursor)
        {
            if (e.BoundingRectangle != r || !e.IsEnabled || e.IsOffscreen) throw new InvalidOperationException("Control changed during physical mouse movement.");
            if (requireCursor && (!GetCursorPos(out var cursor) || cursor.X != point.X || cursor.Y != point.Y))
                throw new InvalidOperationException("Cursor moved away from the exact owned click point.");
            CheckPoint(point, e);
        }
        Send([Mouse((int)Math.Round((point.X - x) * 65535d / (w - 1)), (int)Math.Round((point.Y - y) * 65535d / (h - 1)), 0xC001)], "mouse-move", () => ValidateClickTarget(false));
        Send([Mouse(0, 0, 0x2), Mouse(0, 0, 0x4)], "mouse-click", () => ValidateClickTarget(true));
    }
    private static void CheckPoint(POINT point, AutomationElement expected)
    {
        Observe(true); var hit = WindowFromPoint(point); GetWindowThreadProcessId(hit, out uint pid);
        if (pid != owner.Pid || hit != Hwnd && !IsChild(Hwnd, hit)) throw new InvalidOperationException("Physical point is obscured or outside root-owned child HWND.");
        if (!Within(automation.FromPoint(new Point(point.X, point.Y)), expected)) throw new InvalidOperationException("Physical hit does not resolve to the exact allowed control or its descendant.");
    }
    private static void RequireFocus()
    {
        Observe(true); var f = automation.FocusedElement();
        if (f is null || !WithinRoot(f)) throw new InvalidOperationException("Focused control is outside exact root.");
    }
    private static void Keys()
    {
        var selected = ResolveAllowed(); RequireFocus();
        void ValidateKeyTarget()
        {
            if (request.Key != "Escape") RequireExactFocus(selected);
        }
        ValidateKeyTarget();
        if (request.Key is not ("Tab" or "ShiftTab" or "Escape" or "Up" or "Down" or "Left" or "Right")) throw new ArgumentException("Only bounded navigation keys allowed.");
        if (request.Key is "Up" or "Down" or "Left" or "Right" && request.Role != "search-category") throw new InvalidOperationException("Arrows only for observed Search category.");
        ushort vk = request.Key switch { "Tab" or "ShiftTab" => 9, "Escape" => 27, "Up" => 38, "Down" => 40, "Left" => 37, "Right" => 39, _ => 0 };
        if (request.Key == "ShiftTab") Send([Keyboard(16), Keyboard(vk), Keyboard(vk, true), Keyboard(16, true)], request.Key, ValidateKeyTarget);
        else Send([Keyboard(vk), Keyboard(vk, true)], request.Key, ValidateKeyTarget);
    }
    private static void Date()
    {
        if (owner.Scenario != "Archive" || request.Role != "archive-date") throw new InvalidOperationException("Authored date is only available in Archive date Edit.");
        var e = ResolveAllowed(); Click(e); RequireFocus();
        var focus = automation.FocusedElement();
        if (focus.AutomationId != e.AutomationId || focus.ControlType.ToString() != "Edit") throw new InvalidOperationException("Exact authored-date edit did not receive focus.");
        Send([Keyboard(17), Keyboard(65), Keyboard(65, true), Keyboard(17, true)], "date-select-all", () => RequireExactFocus(e));
        RequireFocus();
        if (automation.FocusedElement().AutomationId != e.AutomationId) throw new InvalidOperationException("Date focus changed.");
        Send("25.10.2026".SelectMany(c => new[] { Unicode(c), Unicode(c, true) }).ToArray(), "date-unicode-25.10.2026", () => RequireExactFocus(e));
    }
    private static void RequireExactFocus(AutomationElement expected)
    {
        RequireFocus();
        if (!automation.FocusedElement().Equals(expected)) throw new InvalidOperationException("Exact selected control must retain keyboard focus.");
    }
    private static string[] ObserveInputState(string action, string phase, int[] batchKeys)
    {
        // Only the current down-state bit is meaningful. Never consume the process-shared
        // 'pressed since last call' bit, and never send synthetic releases for external input.
        var checkedKeys = GuardedInputs.Concat(batchKeys.Where(vk => !GuardedInputs.Any(key => key.Vk == vk)).Select(vk => (Vk: vk, Name: $"BatchVk0x{vk:X2}")));
        string[] held = checkedKeys.Where(key => (GetAsyncKeyState(key.Vk) & 0x8000) != 0).Select(key => key.Name).ToArray();
        Events.Add(new { Action = "InputStateGuard", Batch = action, Phase = phase, Held = held, Utc = DateTime.UtcNow });
        return held;
    }
    private static void RequireClearInputState(string action, string phase, int[] batchKeys)
    {
        string[] held = ObserveInputState(action, phase, batchKeys);
        if (held.Length != 0) throw new InvalidOperationException("External or stuck modifiers/mouse buttons held; input refused without releases: " + string.Join(", ", held));
    }
    private static void Send(INPUT[] inputs, string action, Action? validateTarget = null)
    {
        int inputSize = Marshal.SizeOf<INPUT>();
        int[] batchKeys = inputs.Where(input => input.Type == 1 && (input.Data.Keyboard.Flags & 4) == 0).Select(input => (int)input.Data.Keyboard.Vk).Distinct().ToArray();
        RequireClearInputState(action, "BeforeTargetRevalidation", batchKeys);
        RequireFocus();
        validateTarget?.Invoke();
        // Recheck foreground/focus and the target hit point after the first state guard.
        // The final guard immediately precedes SendInput, narrowing the concurrent-user-input race.
        RequireFocus();
        RequireClearInputState(action, "ImmediatelyBeforeSendInput", batchKeys);
        uint accepted = SendInput((uint)inputs.Length, inputs, inputSize);
        Events.Add(new { Action = action, RequestedEvents = inputs.Length, AcceptedEvents = accepted, LastWin32Error = Marshal.GetLastWin32Error(), Utc = DateTime.UtcNow });
        Thread.Sleep(90);
        // Each authored chord includes its own up events. Observe the resulting state, even for
        // a partial batch, but never retry or release a key that could now be held by the user.
        string[] heldAfter = ObserveInputState(action, "AfterBatch", batchKeys);
        // A partial batch is recorded; never retry or send corrective input into a potentially changed foreground.
        if (accepted != inputs.Length) throw new InvalidOperationException("Native input batch was partially/rejected; no retry.");
        if (heldAfter.Length != 0) throw new InvalidOperationException("Modifiers/mouse buttons are not released after batch; no corrective input: " + string.Join(", ", heldAfter));
    }
    private static INPUT Mouse(int x, int y, uint flags) => new() { Type = 0, Data = new UNION { Mouse = new MOUSEINPUT { X = x, Y = y, Flags = flags } } };
    private static INPUT Keyboard(ushort key, bool up = false) => new() { Type = 1, Data = new UNION { Keyboard = new KEYBDINPUT { Vk = key, Flags = up ? 2u : 0u } } };
    private static INPUT Unicode(char c, bool up = false) => new() { Type = 1, Data = new UNION { Keyboard = new KEYBDINPUT { Scan = c, Flags = up ? 6u : 4u } } };

    private sealed record Request(string Command, string OwnershipFile, string OutputDirectory, string AutomationId = "", string Role = "", string Key = "");
    private sealed record Ownership(int SchemaVersion, string Purpose, bool RootCreatedProcess, int Pid, long WindowHandle, DateTime ProcessStartedUtc,
        string Executable, string ReadyFile, string ExpectedRootAutomationId, string Scenario, Allowed[] AllowedControls);
    private sealed record Allowed(string Role, string AutomationId, string ControlType, string Name, string ObservationFile);
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct INPUT { public uint Type; public UNION Data; }
    [StructLayout(LayoutKind.Explicit)] private struct UNION { [FieldOffset(0)] public MOUSEINPUT Mouse; [FieldOffset(0)] public KEYBDINPUT Keyboard; }
    [StructLayout(LayoutKind.Sequential)] private struct MOUSEINPUT { public int X, Y; public uint Data, Flags, Time; public UIntPtr Extra; }
    [StructLayout(LayoutKind.Sequential)] private struct KEYBDINPUT { public ushort Vk, Scan; public uint Flags, Time; public UIntPtr Extra; }
    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, INPUT[] inputs, int size);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int virtualKey);
    [DllImport("user32.dll")] private static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    [DllImport("user32.dll")] private static extern int GetAwarenessFromDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] private static extern IntPtr GetThreadDpiAwarenessContext();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out RECT rect);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT point);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr window);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(POINT point);
    [DllImport("user32.dll")] private static extern bool IsChild(IntPtr parent, IntPtr child);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
}
