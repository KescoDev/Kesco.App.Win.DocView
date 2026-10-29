using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using FlaUI.Core.AutomationElements;
using FlaUI.UIA3;

// Ordinary composition only. Fixed public routes and archive1 chooser selection; no document-save/send/export dispatch.
internal static class Program
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };
    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private static readonly List<object> Events = [];
    private static readonly string[] Roots = ["DocView.MainWindow", "Found.Window", "Save.Native.Archive.Window", "Save.New.Window", "ArchiveOutput.Window", "B15.Compose", "Settings.News.Window"];
    private static Request request = null!;
    private static JsonElement owner;
    private static NativeMainPolicy.Validation validation = null!;
    private static Process process = null!;
    private static UIA3Automation automation = null!;
    private static AutomationElement root = null!, main = null!;
    private static Rectangle initialBounds;
    private static string output = "";
    private static int dialogObservation;
    private static IntPtr Hwnd => new(request.WindowHandle);

    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            BootstrapMarker("MAIN_ENTER");
            if (args.Length != 1) throw new ArgumentException("NativeEntryDriver <root-authored-request.json>; use Run-NativeEntry.ps1.");
            BootstrapMarker("BEFORE_REQUEST_QAPATH");
            string requestPath = NativeMainPolicy.QaPath(args[0]);
            BootstrapMarker("AFTER_REQUEST_QAPATH");
            BootstrapMarker("BEFORE_REQUEST_READ_DESERIALIZE");
            request = NativeMainPolicy.Read<Request>(requestPath);
            BootstrapMarker("AFTER_REQUEST_READ_DESERIALIZE");
            BootstrapMarker("BEFORE_SCHEMA_CHECK");
            if (request.SchemaVersion != 1 || !Roots.Contains(request.ExpectedRootAutomationId)) throw new ArgumentException("Fixed known native UI root required.");
            BootstrapMarker("AFTER_SCHEMA_CHECK");
            BootstrapMarker("BEFORE_OUTPUT_QAPATH");
            output = NativeMainPolicy.QaPath(request.OutputDirectory);
            BootstrapMarker("AFTER_OUTPUT_QAPATH");
            BootstrapMarker("BEFORE_OUTPUT_EXISTS_CHECK");
            if (Directory.Exists(output)) throw new IOException("Fresh output required.");
            BootstrapMarker("AFTER_OUTPUT_EXISTS_CHECK");
            BootstrapMarker("BEFORE_OUTPUT_CREATE_DIRECTORY");
            Directory.CreateDirectory(output);
            BootstrapMarker("AFTER_OUTPUT_CREATE_DIRECTORY");
            NativeMainPolicy.RequireHash(NativeMainPolicy.QaPath(request.OwnerFile), request.OwnerSha256);
            owner = NativeMainPolicy.Read<JsonElement>(request.OwnerFile);
            if (owner.GetProperty("Purpose").GetString() != "A66_ROOT_OWNED_NATIVE_MAIN_TREE" || owner.GetProperty("TargetKind").GetString() != "NativeMain"
                || !owner.GetProperty("RootCreatedProcess").GetBoolean() || !owner.GetProperty("JobAssignedBeforeResume").GetBoolean()
                || !owner.GetProperty("JobMembershipConfirmedBeforeResume").GetBoolean()) throw new InvalidOperationException("Reviewed native Main job owner receipt required.");
            int pid = owner.GetProperty("Pid").GetInt32();
            process = Process.GetProcessById(pid);
            string executable = NativeMainPolicy.ValidateExecutable(owner.GetProperty("Executable").GetString()!);
            if (process.StartTime.ToUniversalTime() != owner.GetProperty("ProcessStartedUtc").GetDateTime().ToUniversalTime()
                || !process.MainModule!.FileName.Equals(executable, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Exact owned native PID/start/image mismatch.");
            validation = owner.GetProperty("NativeValidation").Deserialize<NativeMainPolicy.Validation>(Json)!;
            using var identity = System.Security.Principal.WindowsIdentity.GetCurrent(); using var self = Process.GetCurrentProcess();
            if (validation.UserSid != identity.User?.Value || validation.SessionId != self.SessionId) throw new InvalidOperationException("Exact native owner SID/session required.");
            NativeMainPolicy.ValidateBundle(executable, validation.BundleManifestFile, validation.BundleManifestSha256);
            NativeMainPolicy.RequireHash(executable, owner.GetProperty("FixtureSha256").GetString());
            RequireNoOtherMain();
            if (!SetProcessDpiAwarenessContext(new IntPtr(-4)) && GetAwarenessFromDpiAwarenessContext(GetThreadDpiAwarenessContext()) != 2) throw new InvalidOperationException("Per-monitor aware observer required.");
            using (automation = new UIA3Automation { ConnectionTimeout = TimeSpan.FromSeconds(2), TransactionTimeout = TimeSpan.FromSeconds(2) })
            {
                RequireNativePid(new IntPtr(request.MainWindowHandle)); RequireNativePid(Hwnd);
                main = automation.FromHandle(new IntPtr(request.MainWindowHandle));
                if (main.AutomationId != "DocView.MainWindow" || main.Properties.ProcessId.Value != pid) throw new InvalidOperationException("Actual primary Main must belong to created PID; forwarding is not followed.");
                if (Hwnd != new IntPtr(request.MainWindowHandle) && !OwnedByMain(Hwnd)) throw new InvalidOperationException("Exact native child must be owned by this Main.");
                root = automation.FromHandle(Hwnd);
                if (root.AutomationId != request.ExpectedRootAutomationId || root.Properties.ProcessId.Value != pid) throw new InvalidOperationException("Exact known owned UI root mismatch.");
                bool activate = request.Command == "ActivateOwned", maximize = request.Command == "MaximizeOwnedMain";
                initialBounds = maximize ? ObserveOwnedMainManagement() : activate ? ObserveForCaptionActivation() : Observe();
                if (maximize) MaximizeOwnedMain();
                else if (activate)
                {
                    Write("before-activation.json", new { Pid = pid, request.WindowHandle, Root = Fact(root), WindowBoundsPx = initialBounds, ForegroundHwnd = GetForegroundWindow().ToInt64(), ForeignFocusNotInspected = true, ObservedUtc = DateTime.UtcNow });
                    void ValidateOwnedCaptionRoot()
                    {
                        RequireNoOtherMain();
                        if (ObserveForCaptionActivation() != initialBounds || root.AutomationId != request.ExpectedRootAutomationId || root.Properties.ProcessId.Value != pid
                            || main.AutomationId != "DocView.MainWindow" || main.Properties.ProcessId.Value != pid || Hwnd != new IntPtr(request.MainWindowHandle) && !OwnedByMain(Hwnd))
                            throw new InvalidOperationException("Exact created-PID Main/known child changed before caption activation.");
                    }
                    var activation = OwnedCaptionActivation.Activate(Hwnd, pid, ValidateOwnedCaptionRoot,
                        (batch, phase) => RequireClearInput(batch + ":" + phase), value => Events.Add(value));
                    Write("activation.json", activation);
                    Snapshot("after");
                }
                else
                {
                Snapshot("before");
                if (request.Command == "Inspect")
                {
                    if (root.AutomationId == "DocView.MainWindow") WritePrimaryBinding();
                    Snapshot("after");
                }
                else
                {
                    if (request.Command == "OpenEmail" && !validation.EwsConfigured)
                    {
                        Write("blocked.json", new { Status = "BLOCKED_NATIVE_EWS_UNCONFIGURED", NoConfigurationInvented = true, NoInvocation = true }); return 3;
                    }
                    if (request.Command == "SelectArchiveOne") SelectArchiveOne();
                    else
                    {
                    var action = ResolveCommand();
                    if (action.Escape) Escape();
                    else
                    {
                        var control = ResolveObserved(action.Id, action.Types);
                        Guard("BeforePublicUiPattern");
                        control = ResolveObserved(action.Id, action.Types);
                        RequireClearInput("ImmediatelyBeforePublicUiPattern");
                        if (action.Expand)
                        {
                            if (!control.Patterns.ExpandCollapse.IsSupported) throw new InvalidOperationException("Actual public menu ExpandCollapse pattern required.");
                            control.Patterns.ExpandCollapse.Pattern.Expand();
                        }
                        else
                        {
                            if (!control.Patterns.Invoke.IsSupported) throw new InvalidOperationException("Actual enabled public Invoke pattern required.");
                            control.Patterns.Invoke.Pattern.Invoke();
                        }
                        Events.Add(new { Action = request.Command, AutomationId = action.Id, Pattern = action.Expand ? "ExpandCollapse.Expand" : "Invoke", DispatchedUtc = DateTime.UtcNow });
                    }
                    }
                    // Public async routes may open/close an owned window. Never redirect input to a new foreground.
                    var foreground = GetForegroundWindow(); GetWindowThreadProcessId(foreground, out uint foregroundPid);
                    Write("after-dispatch.json", new { ObservedUtc = DateTime.UtcNow, ForegroundHwnd = foreground.ToInt64(), ForegroundPid = foregroundPid,
                        IsOriginalTargetForeground = foreground == Hwnd, ForegroundBelongsToOwnedPid = foregroundPid == pid,
                        NextStep = "Root obtains fresh owned HWND/UIA snapshot before another operation; dispatch is not behavioral PASS." });
                }
                }
                Write("result.json", new { SchemaVersion = 1, Status = maximize ? "OWNED_MAIN_WINDOW_STATE_REQUIRES_FRESH_INSPECTION" : request.Command is "Inspect" or "ActivateOwned" ? "OBSERVED_REQUIRES_REVIEW" : "PUBLIC_UI_DISPATCHED_REQUIRES_FRESH_INSPECTION",
                    request.Command, Pid = pid, request.MainWindowHandle, request.WindowHandle, request.ExpectedRootAutomationId, Events, ElapsedMs = Clock.ElapsedMilliseconds });
            }
            return 0;
        }
        catch (Exception error)
        {
            if (output.Length != 0 && Directory.Exists(output)) Write("failure.json", new { SchemaVersion = 1, Status = "FAILED_OR_PARTIAL", Error = error.ToString(), Events, ElapsedMs = Clock.ElapsedMilliseconds });
            return 2;
        }
        finally { process?.Dispose(); }
    }
    private static void BootstrapMarker(string stage)
    {
        Console.Error.WriteLine($"NATIVE_ENTRY_BOOTSTRAP {stage} pid={Environment.ProcessId} timestamp={Stopwatch.GetTimestamp()}");
        Console.Error.Flush();
    }
    private static void RequireNoOtherMain()
    {
        foreach (var p in Process.GetProcesses()) using (p)
        {
            string name; try { name = p.ProcessName; } catch (InvalidOperationException) when (p.HasExited) { continue; }
            if (p.Id != process.Id && (name.Equals("DocView", StringComparison.OrdinalIgnoreCase) || name.Equals("DocView.Presentation.Wpf", StringComparison.OrdinalIgnoreCase))) throw new InvalidOperationException("Another native Main/profile owner appeared; no interaction or cleanup.");
        }
    }
    private static void RequireNativePid(IntPtr hwnd)
    {
        GetWindowThreadProcessId(hwnd, out uint pid);
        if (hwnd == IntPtr.Zero || pid != process.Id) throw new InvalidOperationException("Exact HWND must belong to created PID.");
    }
    private static bool OwnedByMain(IntPtr hwnd)
    {
        for (int i = 0; i < 16 && hwnd != IntPtr.Zero; i++, hwnd = GetWindow(hwnd, 4))
        {
            RequireNativePid(hwnd); // Every native Owner hop, including Main, must remain in the created process.
            if (hwnd == new IntPtr(request.MainWindowHandle)) return true;
        }
        return false;
    }
    private static void RevalidateKnownRootOwnership()
    {
        var mainHandle = new IntPtr(request.MainWindowHandle);
        RequireNativePid(mainHandle); RequireNativePid(Hwnd);
        var liveMain = automation.FromHandle(mainHandle);
        var liveRoot = automation.FromHandle(Hwnd);
        if (liveMain.AutomationId != "DocView.MainWindow" || liveMain.Properties.ProcessId.Value != process.Id
            || liveRoot.AutomationId != request.ExpectedRootAutomationId || liveRoot.Properties.ProcessId.Value != process.Id
            || (Hwnd == mainHandle) != (request.ExpectedRootAutomationId == "DocView.MainWindow")
            || Hwnd != mainHandle && !OwnedByMain(Hwnd))
            throw new InvalidOperationException("Live known Main/root identity and entirely same-created-PID native Owner chain required.");
    }
    private static Rectangle Observe()
    {
        if (Clock.Elapsed > TimeSpan.FromSeconds(22)) throw new TimeoutException("Internal driver budget exhausted.");
        RevalidateKnownRootOwnership();
        if (process.HasExited || process.StartTime.ToUniversalTime() != owner.GetProperty("ProcessStartedUtc").GetDateTime().ToUniversalTime()
            || (GetForegroundWindow() != Hwnd && !NewsBehindExactOwnMain()) || !IsWindowVisible(Hwnd) || !IsWindowEnabled(Hwnd) || !GetCursorPos(out _)
            || !GetWindowRect(Hwnd, out var r) || r.Right <= r.Left || r.Bottom <= r.Top) throw new InvalidOperationException("Owned enabled foreground/desktop/identity unavailable; no auth/security bypass.");
        return Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
    }
    private static bool NewsBehindExactOwnMain()
    {
        // Sole background exception: read/normal Close of this known nonmodal owned News child.
        // It never admits another PID/foreground, other dialogs or keyboard/mouse/value commands.
        if (request.ExpectedRootAutomationId != "Settings.News.Window" || request.Command is not ("Inspect" or "Cancel") || root is null || main is null
            || GetForegroundWindow() != new IntPtr(request.MainWindowHandle) || !IsWindowVisible(new IntPtr(request.MainWindowHandle)) || !IsWindowEnabled(new IntPtr(request.MainWindowHandle))) return false;
        RequireNativePid(Hwnd); RequireNativePid(new IntPtr(request.MainWindowHandle));
        if (root.AutomationId != "Settings.News.Window" || root.Properties.ProcessId.Value != process.Id || main.AutomationId != "DocView.MainWindow"
            || main.Properties.ProcessId.Value != process.Id || !root.Patterns.Window.IsSupported || root.Patterns.Window.Pattern.IsModal.Value) return false;
        IntPtr current = Hwnd;
        for (int i = 0; i < 16 && current != IntPtr.Zero; i++, current = GetWindow(current, 4))
        {
            GetWindowThreadProcessId(current, out uint pid);
            if (pid != process.Id) return false;
            if (current == new IntPtr(request.MainWindowHandle)) return true;
        }
        return false;
    }
    private static Rectangle ObserveForCaptionActivation()
    {
        if (request.Command != "ActivateOwned" || Clock.Elapsed > TimeSpan.FromSeconds(22)) throw new InvalidOperationException("Foreground exception belongs only to bounded created-PID caption activation.");
        RevalidateKnownRootOwnership();
        if (process.HasExited || process.StartTime.ToUniversalTime() != owner.GetProperty("ProcessStartedUtc").GetDateTime().ToUniversalTime()
            || !process.MainModule!.FileName.Equals(owner.GetProperty("Executable").GetString(), StringComparison.OrdinalIgnoreCase)
            || !IsWindowVisible(Hwnd) || !IsWindowEnabled(Hwnd) || !GetCursorPos(out _) || !GetWindowRect(Hwnd, out var r) || r.Right <= r.Left || r.Bottom <= r.Top)
            throw new InvalidOperationException("Owned enabled native Main/child desktop and identity required before caption activation.");
        return Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
    }
    private static void Guard(string phase)
    {
        RequireClearInput(phase); RequireNoOtherMain();
        if (Observe() != initialBounds || root.AutomationId != request.ExpectedRootAutomationId || root.Properties.ProcessId.Value != process.Id) throw new InvalidOperationException("Owned root/bounds changed before operation.");
        var focus = automation.FocusedElement();
        bool newsBehindMain = NewsBehindExactOwnMain();
        if (newsBehindMain && focus is not null && focus.Properties.ProcessId.Value != process.Id) throw new InvalidOperationException("Foreign PID focus cannot use the own-Main News exception.");
        bool newsMainFocus = newsBehindMain && focus is not null && focus.Properties.ProcessId.Value == process.Id && Within(focus, main);
        if (focus is not null && !Within(focus, root) && !newsMainFocus) throw new InvalidOperationException("Focus outside exact known root.");
        RequireNoDialogSurface(root, phase + ":Target");
        if (newsBehindMain) RequireNoDialogSurface(main, phase + ":OwnMainBehindNews");
    }
    private static void RequireNoDialogSurface(AutomationElement scope, string phase)
    {
        var nodes = scope.FindAllDescendants();
        if (nodes.Length > 2000) throw new InvalidOperationException("Dialog guard node budget exceeded.");
        var unavailable = new List<object>(); string? blocked = null;
        foreach (var element in nodes)
        {
            string? role = null, className = null; bool? offscreen = null; bool classSupported = true;
            try { role = element.ControlType.ToString(); } catch (FlaUI.Core.Exceptions.PropertyNotSupportedException) { }
            try { offscreen = element.IsOffscreen; } catch (FlaUI.Core.Exceptions.PropertyNotSupportedException) { }
            try { className = element.ClassName; } catch (FlaUI.Core.Exceptions.PropertyNotSupportedException) { classSupported = false; }
            bool relevant = role is null or "Unknown" or "Window" or "Pane" or "Custom";
            bool forbiddenClass = className is not null && (className.Contains("ContentDialog", StringComparison.OrdinalIgnoreCase) || className is "#32770" or "TaskDialog");
            if (!classSupported || string.IsNullOrEmpty(className) && relevant || role is null || offscreen is null)
            {
                unavailable.Add(new { Role = role, ClassName = className, ClassNameSupported = classSupported, Offscreen = offscreen, DialogRelevantRole = relevant,
                    AutomationId = Metadata(() => element.AutomationId), Name = Metadata(() => element.Name), NativeWindowHandle = Metadata(() => element.Properties.NativeWindowHandle.Value.ToString()),
                    Decision = forbiddenClass && offscreen != true ? "FAIL_CLOSED_KNOWN_DIALOG_CLASS" : relevant ? "FAIL_CLOSED_RELEVANT_ROLE" : "EXCLUDED_ORDINARY_NON_DIALOG_ROLE_ONLY", ReadOnly = true });
                if (relevant) blocked ??= "Relevant Window/Pane/Custom or unknown role has unsupported dialog-classification metadata.";
            }
            if (forbiddenClass && offscreen != true) blocked ??= "Visible or visibility-unknown modal/auth/security/picker class observed.";
        }
        var facts = new { Action = "ReadOnlyDialogGuardObservation", Phase = phase, NodesInspected = nodes.Length, UnsupportedNodes = unavailable.ToArray(),
            BlockedReason = blocked, NoInputOrWindowStateDispatchInThisGuard = true, ObservedUtc = DateTime.UtcNow };
        Events.Add(facts); Write($"dialog-guard-{++dialogObservation:D2}.json", facts);
        if (blocked is not null) throw new InvalidOperationException(blocked);
        static object Metadata(Func<string> read)
        {
            try { return new { Available = true, Value = (string?)read() }; }
            catch (FlaUI.Core.Exceptions.PropertyNotSupportedException) { return new { Available = false, Value = (string?)null }; }
        }
    }
    private static Rectangle ObserveOwnedMainManagement()
    {
        if (request.Command != "MaximizeOwnedMain" || !request.RootOwnedMainWindowManagementAuthorized
            || request.ExpectedRootAutomationId != "DocView.MainWindow" || Hwnd != new IntPtr(request.MainWindowHandle))
            throw new InvalidOperationException("Explicit root-owned Main standard-window-management authority required; no generic foreground exception.");
        if (Clock.Elapsed > TimeSpan.FromSeconds(22)) throw new TimeoutException("Owned Main management budget exhausted.");
        RevalidateKnownRootOwnership(); RequireNoOtherMain(); RequireManagementDesktop();
        if (process.HasExited || process.StartTime.ToUniversalTime() != owner.GetProperty("ProcessStartedUtc").GetDateTime().ToUniversalTime()
            || !process.MainModule!.FileName.Equals(owner.GetProperty("Executable").GetString(), StringComparison.OrdinalIgnoreCase)
            || !IsWindowVisible(Hwnd) || !IsWindowEnabled(Hwnd) || !GetCursorPos(out _) || !GetWindowRect(Hwnd, out var bounds)
            || bounds.Right <= bounds.Left || bounds.Bottom <= bounds.Top || !root.IsEnabled || !root.Patterns.Window.IsSupported || root.Patterns.Window.Pattern.IsModal.Value)
            throw new InvalidOperationException("Actual visible enabled nonmodal created-PID Main required for standard window management.");
        IntPtr popup = GetLastActivePopup(Hwnd);
        if (popup == IntPtr.Zero) throw new InvalidOperationException("Actual last-active-popup state unavailable.");
        if (popup != Hwnd)
        {
            RequireNativePid(popup);
            if (!OwnedByMain(popup) || !IsWindowVisible(popup) || !IsWindowEnabled(popup) || GetLastActivePopup(popup) != popup)
                throw new InvalidOperationException("Unknown/disabled/nested active popup blocks Main window management.");
            var news = automation.FromHandle(popup);
            if (news.AutomationId != "Settings.News.Window" || news.Properties.ProcessId.Value != process.Id
                || !news.Patterns.Window.IsSupported || news.Patterns.Window.Pattern.IsModal.Value || !news.IsEnabled)
                throw new InvalidOperationException("Only the actual known nonmodal owned News may coexist with Main management.");
        }
        RequireNoDialogSurface(root, "OwnedMainManagement:BeforeAnyStateDispatch");
        return Rectangle.FromLTRB(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
    }
    private static void RequireManagementDesktop()
    {
        IntPtr input = OpenInputDesktop(0, false, 1);
        if (input == IntPtr.Zero) throw new InvalidOperationException("Default input desktop unavailable.");
        try
        {
            if (Name(input) != "Default" || Name(GetThreadDesktop(GetCurrentThreadId())) != "Default" || Name(GetProcessWindowStation()) != "WinSta0")
                throw new InvalidOperationException("Only current Default/WinSta0 is permitted; no desktop/session/security switch.");
        }
        finally { CloseDesktop(input); }
        static string Name(IntPtr handle)
        {
            var value = new StringBuilder(256);
            if (handle == IntPtr.Zero || !GetUserObjectInformationW(handle, 2, value, value.Capacity * 2, out _)) throw new InvalidOperationException("Desktop/station name unavailable.");
            return value.ToString();
        }
    }
    private static void ValidateManagementRoleProof()
    {
        string file = NativeMainPolicy.QaPath(request.RoleProofFile ?? ""); NativeMainPolicy.RequireHash(file, request.RoleProofSha256);
        var proof = NativeMainPolicy.Read<JsonElement>(file);
        DateTime observed = proof.GetProperty("ObservedUtc").GetDateTime().ToUniversalTime();
        if (observed > DateTime.UtcNow.AddSeconds(5) || DateTime.UtcNow - observed > TimeSpan.FromMinutes(2)
            || proof.GetProperty("Purpose").GetString() != "A66_NATIVE_MAIN_READONLY_ROLE_HEADER_BINDER_NOT_PRIMARY_ACCEPTANCE"
            || proof.GetProperty("Pid").GetInt32() != process.Id || proof.GetProperty("MainWindowHandle").GetInt64() != request.MainWindowHandle
            || proof.GetProperty("ProcessStartedUtc").GetDateTime().ToUniversalTime() != process.StartTime.ToUniversalTime()
            || !Path.GetFullPath(proof.GetProperty("OwnerFile").GetString()!).Equals(Path.GetFullPath(request.OwnerFile), StringComparison.OrdinalIgnoreCase)
            || proof.GetProperty("OwnerSha256").GetString() != request.OwnerSha256
            || proof.GetProperty("BundleManifestSha256").GetString() != validation.BundleManifestSha256)
            throw new InvalidOperationException("Fresh exact owner/job/PID/start/Main/bundle readonly role proof required.");
        var nodes = proof.TryGetProperty("Nodes", out var accepted) ? accepted : proof.GetProperty("ActualNodes");
        var roles = nodes.EnumerateArray().Where(e => e.GetProperty("Role").GetString() == "MainRoot").ToArray();
        if (roles.Length != 1 || roles[0].GetProperty("Pid").GetInt32() != process.Id || roles[0].GetProperty("AutomationId").GetString() != "DocView.MainWindow"
            || roles[0].GetProperty("ControlType").GetString() != "Window" || !roles[0].GetProperty("Enabled").GetBoolean()
            || roles[0].GetProperty("RuntimeId").GetString() != RuntimeIdKey(root))
            throw new InvalidOperationException("Actual current Main source role/RuntimeId must match readonly proof; a splash/title guess is insufficient.");
        // A physically covered menu header is allowed only for this standard OS
        // window-state operation. It never authorizes a client/header/leaf click.
    }
    private static object ManagementFacts(Rectangle bounds)
    {
        var placement = new WINDOWPLACEMENT { Length = (uint)Marshal.SizeOf<WINDOWPLACEMENT>() };
        if (!GetWindowPlacement(Hwnd, ref placement)) throw new InvalidOperationException("Actual Main placement unavailable.");
        IntPtr foreground = GetForegroundWindow(); GetWindowThreadProcessId(foreground, out uint foregroundPid);
        return new { Pid = process.Id, request.MainWindowHandle, ProcessStartedUtc = process.StartTime.ToUniversalTime(), Root = Fact(root), RuntimeId = RuntimeIdKey(root),
            BoundsPx = bounds, NativeMaximized = IsZoomed(Hwnd), VisualState = root.Patterns.Window.Pattern.WindowVisualState.Value.ToString(),
            Placement = new { placement.Flags, placement.ShowCmd, MinX = placement.Min.X, MinY = placement.Min.Y, MaxX = placement.Max.X, MaxY = placement.Max.Y,
                NormalLeft = placement.Normal.Left, NormalTop = placement.Normal.Top, NormalRight = placement.Normal.Right, NormalBottom = placement.Normal.Bottom },
            ForegroundHwnd = foreground.ToInt64(), ForegroundPid = foregroundPid, ForegroundIsMain = foreground == Hwnd, ObservedUtc = DateTime.UtcNow };
    }
    private static bool MainMaximized()
    {
        var placement = new WINDOWPLACEMENT { Length = (uint)Marshal.SizeOf<WINDOWPLACEMENT>() };
        if (!GetWindowPlacement(Hwnd, ref placement)) throw new InvalidOperationException("Actual Main placement unavailable.");
        return IsZoomed(Hwnd) && placement.ShowCmd == 3 && root.Patterns.Window.Pattern.WindowVisualState.Value.ToString() == "Maximized";
    }
    private static void MaximizeOwnedMain()
    {
        bool attempted = false, returned = false;
        try
        {
            ValidateManagementRoleProof(); RequireClearInput("BeforeOwnedMainManagement");
            var beforeBounds = ObserveOwnedMainManagement(); Write("before-window-management.json", ManagementFacts(beforeBounds));
            var pattern = root.Patterns.Window.Pattern;
            string state = pattern.WindowVisualState.Value.ToString();
            if (state == "Maximized" && MainMaximized())
            {
                Write("after-window-management.json", new { Status = "ALREADY_MAXIMIZED_NO_CALL_REQUIRES_STRICT_MAIN_INSPECTION", DispatchCalls = 0, Facts = ManagementFacts(beforeBounds), NoActivationClaim = true });
                return;
            }
            if (state != "Normal" || !pattern.CanMaximize.Value) throw new InvalidOperationException("Only actual Normal/CanMaximize Main may receive one maximize; minimized/unsupported state refused.");
            ValidateManagementRoleProof();
            if (ObserveOwnedMainManagement() != beforeBounds || pattern.WindowVisualState.Value.ToString() != "Normal") throw new InvalidOperationException("Main changed before one maximize dispatch.");
            Write("window-management-attempt.json", new { Status = "ONE_MAXIMIZE_ARMED_OUTCOME_UNKNOWN_UNTIL_AFTER_FACTS", MaximumCalls = 1, request.MainWindowHandle, request.RoleProofFile, request.RoleProofSha256 });
            RequireClearInput("ImmediatelyBeforeOwnedMainMaximize"); attempted = true;
            pattern.SetWindowVisualState(FlaUI.Core.Definitions.WindowVisualState.Maximized); returned = true;
            var settle = Stopwatch.StartNew(); Rectangle afterBounds;
            do { Thread.Sleep(60); afterBounds = ObserveOwnedMainManagement(); if (MainMaximized()) break; }
            while (settle.Elapsed < TimeSpan.FromSeconds(2));
            Write("after-window-management.json", new { Status = "AFTER_SINGLE_MAIN_MAXIMIZE_ATTEMPT_REQUIRES_STRICT_INSPECTION", Attempted = attempted, CallReturned = returned,
                MaximumCalls = 1, Facts = ManagementFacts(afterBounds), NaturalForegroundMayChange = true, NoForcedForegroundPolicy = true, NoClientInputOrLeafAction = true, NoPrimaryBindingOrPng = true });
            if (!MainMaximized()) throw new InvalidOperationException("One maximize not corroborated; no retry or coordinate correction.");
            RequireClearInput("AfterOwnedMainMaximize");
        }
        catch
        {
            Write("window-management-partial.json", new { Status = "FAILED_OR_PARTIAL_WINDOW_STATE_MAY_HAVE_CHANGED", Attempted = attempted, CallReturned = returned,
                MaximumCalls = 1, NoRetryRestoreClientInputOrForegroundBypass = true });
            throw;
        }
    }
    private static bool Within(AutomationElement e, AutomationElement ancestor)
    {
        for (int i = 0; e is not null && i < 40; i++, e = automation.TreeWalkerFactory.GetControlViewWalker().GetParent(e)) if (e.Equals(ancestor)) return true;
        return false;
    }
    private static (string Id, string[] Types, bool Expand, bool Escape) ResolveCommand()
    {
        if (root.AutomationId == "DocView.MainWindow") return request.Command switch
        {
            "OpenDocumentMenu" => ("Menu.Document", ["MenuItem"], true, false),
            "OpenSendMenu" => ("Menu.Send", ["MenuItem"], true, false),
            "OpenSearch" => ("Menu.Search", ["MenuItem"], false, false),
            "OpenSave" => ("Menu.Save", ["MenuItem"], false, false),
            "OpenSaveToolbar" => ("Menu.Save", ["Button"], false, false),
            "OpenDisk" => ("Menu.ArchiveImageOutput", ["MenuItem"], false, false),
            "OpenEmail" => ("Menu.Email", ["MenuItem", "Button"], false, false),
            "Exit" => ("Menu.Exit", ["MenuItem"], false, false),
            _ => throw new ArgumentException("Unsupported fixed Main entry command.")
        };
        if (request.Command != "Cancel") throw new ArgumentException("Known child windows accept only Inspect/Cancel.");
        return root.AutomationId switch
        {
            "Found.Window" => ("Found.Close", ["Button"], false, false),
            "Save.Native.Archive.Window" => ("Save.Native.Archive.Cancel", ["Button"], false, false),
            "Save.New.Window" => ("Save.New.Cancel", ["Button"], false, false),
            "Settings.News.Window" => ("Settings.News.Close", ["Button"], false, false),
            "ArchiveOutput.Window" or "B15.Compose" => ("", [], false, true),
            _ => throw new ArgumentException("No cancel route for this root.")
        };
    }
    private static AutomationElement ResolveObserved(string id, string[] types)
    {
        if (!types.Contains(request.ObservedControlType)) throw new InvalidOperationException("Observed type is outside source-fixed control set.");
        if (request.Command == "OpenSave") return ResolveOpenSaveMenuItem();
        if (request.Command == "OpenSaveToolbar") return ResolveOpenSaveToolbar();
        return ResolveObservedExact(id, request.ObservedControlType, request.ObservedName);
    }
    private sealed record ToolbarAncestor(int? Pid, string? RuntimeId, string? AutomationId, string? ControlType, bool? RootMatch, string? Unsupported);
    private sealed record SaveToolbarBinding(bool Valid, string Reason, string? MainRuntimeId, string? ToolbarRuntimeId, ToolbarAncestor[] Ancestors);
    private static SaveToolbarBinding? ObserveSaveToolbarBinding(AutomationElement element)
    {
        if (root.AutomationId != "DocView.MainWindow" || element.Properties.ProcessId.Value != process.Id || element.Properties.AutomationId.ValueOrDefault != "Menu.Save" || element.ControlType.ToString() != "Button") return null;
        var ancestors = new List<ToolbarAncestor>(); string? toolbar = null;
        var walker = automation.TreeWalkerFactory.GetControlViewWalker(); AutomationElement? current;
        try { current = walker.GetParent(element); }
        catch (FlaUI.Core.Exceptions.PropertyNotSupportedException) { return Finish(false, "INITIAL_PARENT_UNSUPPORTED"); }
        for (int depth = 0; current is not null && depth < 40; depth++)
        {
            int pid;
            try { pid = current.Properties.ProcessId.Value; }
            catch (FlaUI.Core.Exceptions.PropertyNotSupportedException) { ancestors.Add(new(null, null, null, null, null, "ProcessId")); return Finish(false, "ANCESTOR_PID_UNSUPPORTED"); }
            if (pid != process.Id) { ancestors.Add(new(pid, null, null, null, null, "ForeignPidStopNoContent")); return Finish(false, "FOREIGN_ANCESTOR_REFUSED"); }
            string? runtime = null, id = null, type = null; bool? matchesRoot = null;
            try
            {
                if (current.FrameworkAutomationElement.RuntimeId.Value is not int[] { Length: > 0 } values)
                { ancestors.Add(new(pid, null, null, null, null, "RuntimeIdEmpty")); return Finish(false, "ANCESTOR_RUNTIME_UNAVAILABLE"); }
                runtime = string.Join("/", values.Select(v => v.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                id = current.Properties.AutomationId.Value; type = current.ControlType.ToString(); matchesRoot = current.Equals(root);
            }
            catch (FlaUI.Core.Exceptions.PropertyNotSupportedException)
            { ancestors.Add(new(pid, runtime, id, type, matchesRoot, "AncestorProperty")); return Finish(false, "ANCESTOR_PROPERTY_UNSUPPORTED"); }
            ancestors.Add(new(pid, runtime, id, type, matchesRoot, null));
            if (matchesRoot == true) return Finish(toolbar is not null, toolbar is null ? "SOURCE_TOOLBAR_ANCESTOR_MISSING" : "ACTUAL_MAIN_TOOLBAR_CHAIN_OBSERVED");
            if (type == "ToolBar" || id == "Archive.MainToolbar")
            {
                if (toolbar is not null || type != "ToolBar" || id != "Archive.MainToolbar") return Finish(false, "WRONG_OR_REPEATED_TOOLBAR_ANCESTOR");
                toolbar = runtime;
            }
            try { current = walker.GetParent(current); }
            catch (FlaUI.Core.Exceptions.PropertyNotSupportedException) { return Finish(false, "NEXT_PARENT_UNSUPPORTED"); }
        }
        return Finish(false, current is null ? "CHAIN_ENDED_BEFORE_MAIN" : "ANCESTOR_BUDGET_REACHED");
        SaveToolbarBinding Finish(bool valid, string reason) => new(valid, reason, valid ? RuntimeIdKey(root) : null, toolbar, ancestors.ToArray());
    }
    private static AutomationElement ResolveOpenSaveToolbar()
    {
        const string caption = "Сохранить документ в архив (F2)";
        if (root.AutomationId != "DocView.MainWindow" || Hwnd != new IntPtr(request.MainWindowHandle) || request.ObservedControlType != "Button" || request.ObservedName != caption)
            throw new InvalidOperationException("OpenSaveToolbar permits only the fixed source Main Save toolbar Button; no menu or generic fallback.");
        var observed = NativeMainPolicy.Read<JsonElement>(NativeMainPolicy.QaPath(request.ObservationFile!));
        DateTime utc = observed.GetProperty("ObservedUtc").GetDateTime().ToUniversalTime();
        if (observed.GetProperty("Pid").GetInt32() != process.Id || observed.GetProperty("WindowHandle").GetInt64() != request.WindowHandle
            || observed.GetProperty("ProcessStartedUtc").GetDateTime().ToUniversalTime() != process.StartTime.ToUniversalTime()
            || utc > DateTime.UtcNow.AddSeconds(5) || DateTime.UtcNow - utc > TimeSpan.FromMinutes(2)) throw new InvalidOperationException("Fresh exact owned Main toolbar observation required.");
        var facts = observed.GetProperty("Nodes").EnumerateArray().Where(e => e.GetProperty("AutomationId").GetString() == "Menu.Save"
            && e.GetProperty("ControlType").GetString() == "Button" && e.GetProperty("Name").GetString() == caption
            && e.GetProperty("Enabled").GetBoolean() && !e.GetProperty("Offscreen").GetBoolean()
            && e.TryGetProperty("SaveToolbarBinding", out var binding) && binding.ValueKind == JsonValueKind.Object && binding.GetProperty("Valid").GetBoolean()).ToArray();
        if (facts.Length != 1) throw new InvalidOperationException("One observed fixed source Save toolbar Button/binding required; no first/name-only selection.");
        string runtime = facts[0].GetProperty("RuntimeId").GetString() ?? throw new InvalidOperationException("Actual toolbar Button RuntimeId missing.");
        var expected = facts[0].GetProperty("SaveToolbarBinding").Deserialize<SaveToolbarBinding>(Json)!;
        var matches = root.FindAllDescendants(cf => cf.ByAutomationId("Menu.Save")).Where(e => e.Properties.ProcessId.Value == process.Id && e.ControlType.ToString() == "Button"
            && e.Name == caption && e.IsEnabled && !e.IsOffscreen && RuntimeIdKey(e) == runtime).Where(e =>
            {
                var live = ObserveSaveToolbarBinding(e);
                return live is { Valid: true } && live.MainRuntimeId == expected.MainRuntimeId && live.ToolbarRuntimeId == expected.ToolbarRuntimeId && live.Ancestors.SequenceEqual(expected.Ancestors);
            }).GroupBy(RuntimeIdKey).Select(g => g.First()).ToArray();
        if (!expected.Valid || matches.Length != 1) throw new InvalidOperationException("Actual fixed Save toolbar runtime/entire source ancestor binding changed; fresh observation required.");
        return matches[0];
    }
    private sealed record DocumentMenuScope(string MainRuntimeId, string ArchiveMenuRuntimeId, string DocumentMenuRuntimeId, bool DocumentExpanded);
    private static DocumentMenuScope? ObserveDocumentMenuScope(AutomationElement element)
    {
        if (root.AutomationId != "DocView.MainWindow" || element.Properties.AutomationId.ValueOrDefault != "Menu.Save" || element.ControlType.ToString() != "MenuItem") return null;
        AutomationElement? document = null, menu = null;
        var current = automation.TreeWalkerFactory.GetControlViewWalker().GetParent(element);
        for (int depth = 0; current is not null && depth < 40; depth++, current = automation.TreeWalkerFactory.GetControlViewWalker().GetParent(current))
        {
            if (current.Properties.ProcessId.Value != process.Id) throw new InvalidOperationException("Foreign UIA ancestor cannot establish Document menu scope.");
            if (current.Equals(root))
            {
                if (document is null || menu is null || !document.Patterns.ExpandCollapse.IsSupported) return null;
                return new(RuntimeIdKey(root), RuntimeIdKey(menu), RuntimeIdKey(document), document.Patterns.ExpandCollapse.Pattern.ExpandCollapseState.Value.ToString() == "Expanded");
            }
            string id = current.Properties.AutomationId.ValueOrDefault;
            if (id == "Menu.Document")
            {
                if (document is not null || menu is not null || current.ControlType.ToString() != "MenuItem") return null;
                document = current;
            }
            if (id == "Archive.Menu")
            {
                if (document is null || menu is not null || current.ControlType.ToString() is not ("MenuBar" or "Menu")) return null;
                menu = current;
            }
        }
        return null;
    }
    private static object? ObserveSaveMenuAncestryDiagnostic(AutomationElement element)
    {
        if (root.AutomationId != "DocView.MainWindow" || element.Properties.AutomationId.ValueOrDefault != "Menu.Save" || element.ControlType.ToString() != "MenuItem") return null;
        var ancestors = new List<object>(); var reasons = new List<string>();
        int documents = 0, menus = 0; bool rootMatched = false; bool? expandSupported = null; string? expandState = null;
        var walker = automation.TreeWalkerFactory.GetControlViewWalker(); AutomationElement? current;
        try { current = walker.GetParent(element); }
        catch (FlaUI.Core.Exceptions.PropertyNotSupportedException) { return Finish("INITIAL_PARENT_UNSUPPORTED"); }
        for (int depth = 0; current is not null && depth < 40; depth++)
        {
            int pid;
            try { pid = current.Properties.ProcessId.Value; }
            catch (FlaUI.Core.Exceptions.PropertyNotSupportedException)
            { ancestors.Add(new { Depth = depth, Pid = (int?)null, UnsupportedProperty = "ProcessId", NoFurtherContentRead = true }); return Finish("ANCESTOR_PID_UNSUPPORTED"); }
            if (pid != process.Id)
            { ancestors.Add(new { Depth = depth, Pid = pid, NoFurtherContentRead = true }); return Finish("FOREIGN_PID_STOPPED_BEFORE_CONTENT"); }
            string? id = null, role = null, runtime = null; bool? matchesRoot = null;
            var unsupported = new List<string>();
            try
            {
                if (current.FrameworkAutomationElement.RuntimeId.Value is int[] { Length: > 0 } value)
                    runtime = string.Join("/", value.Select(v => v.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                else unsupported.Add("RuntimeIdEmpty");
            }
            catch (FlaUI.Core.Exceptions.PropertyNotSupportedException) { unsupported.Add("RuntimeId"); }
            try { id = current.Properties.AutomationId.Value; } catch (FlaUI.Core.Exceptions.PropertyNotSupportedException) { unsupported.Add("AutomationId"); }
            try { role = current.ControlType.ToString(); } catch (FlaUI.Core.Exceptions.PropertyNotSupportedException) { unsupported.Add("ControlType"); }
            try { matchesRoot = current.Equals(root); } catch (FlaUI.Core.Exceptions.PropertyNotSupportedException) { unsupported.Add("RootMatch"); }
            ancestors.Add(new { Depth = depth, Pid = pid, RuntimeId = runtime, AutomationId = id, ControlType = role, RootMatch = matchesRoot, UnsupportedProperties = unsupported.ToArray() });
            if (unsupported.Count != 0) return Finish("ANCESTOR_PROPERTY_UNSUPPORTED");
            if (matchesRoot == true)
            {
                rootMatched = true;
                if (documents == 0) reasons.Add("MISSING_DOCUMENT_ANCESTOR");
                if (menus == 0) reasons.Add("MISSING_ARCHIVE_MENU_ANCESTOR");
                if (expandSupported == false) reasons.Add("DOCUMENT_EXPAND_PATTERN_UNSUPPORTED");
                return Finish("REACHED_ACTUAL_MAIN_ROOT");
            }
            if (id == "Menu.Document")
            {
                documents++;
                if (documents > 1) reasons.Add("REPEATED_DOCUMENT_ID");
                if (menus > 0) reasons.Add("DOCUMENT_AFTER_ARCHIVE_ANCESTOR");
                if (role != "MenuItem") reasons.Add("DOCUMENT_WRONG_CONTROL_TYPE");
                try { expandSupported = current.Patterns.ExpandCollapse.IsSupported; if (expandSupported == true) expandState = current.Patterns.ExpandCollapse.Pattern.ExpandCollapseState.Value.ToString(); }
                catch (FlaUI.Core.Exceptions.PropertyNotSupportedException) { reasons.Add("DOCUMENT_EXPAND_METADATA_UNSUPPORTED"); }
            }
            if (id == "Archive.Menu")
            {
                menus++;
                if (menus > 1) reasons.Add("REPEATED_ARCHIVE_MENU_ID");
                if (documents == 0) reasons.Add("ARCHIVE_ANCESTOR_BEFORE_DOCUMENT");
                if (role is not ("MenuBar" or "Menu")) reasons.Add("ARCHIVE_MENU_WRONG_CONTROL_TYPE");
            }
            try { current = walker.GetParent(current); }
            catch (FlaUI.Core.Exceptions.PropertyNotSupportedException) { return Finish("NEXT_PARENT_UNSUPPORTED"); }
        }
        return Finish(current is null ? "PARENT_CHAIN_ENDED_BEFORE_MAIN" : "ANCESTOR_BUDGET_40_REACHED");
        object Finish(string stopReason)
        {
            var diagnostic = new { Action = "ReadOnlySaveMenuAncestryDiagnostic", TargetRuntimeId = RuntimeIdKey(element), MaximumAncestors = 40,
                StopReason = stopReason, Reasons = reasons.ToArray(), RootMatched = rootMatched, DocumentAncestorCount = documents, ArchiveMenuAncestorCount = menus,
                DocumentExpandSupported = expandSupported, DocumentExpandState = expandState, Ancestors = ancestors.ToArray(), AuthorizationChanged = false, NoInputOrStateDispatch = true };
            Events.Add(diagnostic); // Retain diagnostics even if the unchanged authorization scope later refuses/throws.
            return diagnostic;
        }
    }
    private static AutomationElement ResolveOpenSaveMenuItem()
    {
        if (root.AutomationId != "DocView.MainWindow" || Hwnd != new IntPtr(request.MainWindowHandle) || request.ObservedControlType != "MenuItem")
            throw new InvalidOperationException("OpenSave permits only the actual Main Document-submenu MenuItem, never the toolbar button.");
        var observed = NativeMainPolicy.Read<JsonElement>(NativeMainPolicy.QaPath(request.ObservationFile!));
        DateTime utc = observed.GetProperty("ObservedUtc").GetDateTime().ToUniversalTime();
        if (observed.GetProperty("Pid").GetInt32() != process.Id || observed.GetProperty("WindowHandle").GetInt64() != request.WindowHandle
            || observed.GetProperty("ProcessStartedUtc").GetDateTime().ToUniversalTime() != process.StartTime.ToUniversalTime()
            || utc > DateTime.UtcNow.AddSeconds(5) || DateTime.UtcNow - utc > TimeSpan.FromMinutes(2)) throw new InvalidOperationException("Fresh exact owned Main observation required for OpenSave.");
        var facts = observed.GetProperty("Nodes").EnumerateArray().Where(e => e.GetProperty("AutomationId").GetString() == "Menu.Save"
            && e.GetProperty("ControlType").GetString() == "MenuItem" && e.GetProperty("Name").GetString() == request.ObservedName
            && e.GetProperty("Enabled").GetBoolean() && !e.GetProperty("Offscreen").GetBoolean()
            && e.TryGetProperty("DocumentMenuScope", out var scope) && scope.ValueKind == JsonValueKind.Object && scope.GetProperty("DocumentExpanded").GetBoolean()).ToArray();
        if (facts.Length != 1) throw new InvalidOperationException("One observed enabled Save MenuItem under expanded Archive.Menu/Document menu required; no name/index fallback.");
        var expectedScope = facts[0].GetProperty("DocumentMenuScope").Deserialize<DocumentMenuScope>(Json)!;
        string runtimeId = facts[0].GetProperty("RuntimeId").GetString() ?? throw new InvalidOperationException("Observed actual Save RuntimeId missing.");
        var matches = root.FindAllDescendants(cf => cf.ByAutomationId("Menu.Save")).Where(e => e.Properties.ProcessId.Value == process.Id
            && e.ControlType.ToString() == "MenuItem" && e.Name == request.ObservedName && e.IsEnabled && !e.IsOffscreen
            && RuntimeIdKey(e) == runtimeId && ObserveDocumentMenuScope(e) == expectedScope).GroupBy(RuntimeIdKey).Select(g => g.First()).ToArray();
        if (!expectedScope.DocumentExpanded || matches.Length != 1) throw new InvalidOperationException("Live exact Save item/runtime/source ancestry changed; reopen and freshly inspect Document menu.");
        return matches[0];
    }
    private static AutomationElement ResolveObservedExact(string id, string controlType, string name)
    {
        var observed = NativeMainPolicy.Read<JsonElement>(NativeMainPolicy.QaPath(request.ObservationFile!));
        if (observed.GetProperty("Pid").GetInt32() != process.Id || observed.GetProperty("WindowHandle").GetInt64() != request.WindowHandle) throw new InvalidOperationException("Observation belongs to another target.");
        var facts = observed.GetProperty("Nodes").EnumerateArray().Where(x => x.GetProperty("AutomationId").GetString() == id
            && x.GetProperty("ControlType").GetString() == controlType && x.GetProperty("Name").GetString() == name).ToArray();
        if (facts.Length != 1) throw new InvalidOperationException("One exact previously observed ID/type/name required; refresh observation if duplicate paths are exposed.");
        var unique = new List<AutomationElement>();
        foreach (var e in root.FindAllDescendants(cf => cf.ByAutomationId(id)).Where(x => x.ControlType.ToString() == controlType && x.Name == name))
            if (!unique.Any(x => x.Equals(e))) unique.Add(e);
        if (unique.Count != 1 || unique[0].Properties.ProcessId.Value != process.Id || !Within(unique[0], root) || !unique[0].IsEnabled || unique[0].IsOffscreen)
            throw new InvalidOperationException("Exact enabled onscreen unique public control required.");
        return unique[0];
    }
    private static void SelectArchiveOne()
    {
        const string caption = "Архив № 1 (OTR-AGENT-W-DEV)", comboId = "Save.Native.Archive.Selection";
        if (root.AutomationId != "Save.Native.Archive.Window") throw new InvalidOperationException("SelectArchiveOne accepts only the exact owned archive chooser.");
        NativeMainPolicy.RequireHash(validation.PreflightFile, validation.PreflightSha256);
        var preflight = NativeMainPolicy.Read<NativeMainPolicy.Preflight>(validation.PreflightFile);
        if (preflight.ArchiveId != 1 || preflight.ArchiveName != "DOCVIEW-TEST-v1" || preflight.MachineName != "OTR-AGENT-W-DEV" || !preflight.PathsRootOwnedConfirmed
            || preflight.UserSid != validation.UserSid || preflight.SessionId != validation.SessionId) throw new InvalidOperationException("Pinned exact archive1/DOCVIEW-TEST-v1/owned-path preflight required.");
        AutomationElement Combo() => ResolveObservedExact(comboId, "ComboBox", "Выберите архив сохранения");
        Guard("BeforeArchiveOneSelection");
        var combo = Combo();
        if (!combo.Patterns.Selection.IsSupported) throw new InvalidOperationException("Actual archive ComboBox Selection pattern required.");
        if (!SelectedOne(combo))
        {
            if (!combo.Patterns.ExpandCollapse.IsSupported) throw new InvalidOperationException("Actual archive chooser ExpandCollapse pattern required.");
            Guard("BeforeArchiveOneExpand"); RequireClearInput("ImmediatelyBeforeArchiveOneExpand");
            combo.Patterns.ExpandCollapse.Pattern.Expand(); Thread.Sleep(100);
            Guard("AfterArchiveOneExpand");
            var items = root.FindAllDescendants().Where(e => e.ControlType.ToString() == "ListItem" && e.Properties.ProcessId.Value == process.Id
                && Within(e, root) && e.Patterns.SelectionItem.IsSupported && e.Patterns.SelectionItem.Pattern.SelectionContainer.Value.Equals(combo)).ToArray();
            var unique = items.GroupBy(RuntimeIdKey).Select(g => g.First()).ToArray();
            Write("archive-choices.json", new { Pid = process.Id, request.WindowHandle, FixedTargetArchiveId = 1, FixedTargetServer = "OTR-AGENT-W-DEV",
                Choices = unique.Select(e => new { ObservedCaption = Caption(e), e.IsEnabled, e.IsOffscreen }).ToArray() });
            var matches = unique.Where(e => Caption(e) == caption && e.IsEnabled && !e.IsOffscreen).ToArray();
            if (matches.Length != 1) throw new InvalidOperationException("One actual visible exact archive1/server item required; no other archive selected.");
            Guard("BeforeArchiveOneSelect"); RequireClearInput("ImmediatelyBeforeArchiveOneSelect");
            if (Caption(matches[0]) != caption) throw new InvalidOperationException("Actual archive caption changed.");
            matches[0].Patterns.SelectionItem.Pattern.Select();
            Events.Add(new { Action = "SelectOnlyArchiveOne", Caption = caption, ArchiveIdFromPinnedSourceCaption = 1, Pattern = "SelectionItem.Select", Utc = DateTime.UtcNow });
        }
        Guard("BeforeArchiveOneChooserAccept"); combo = Combo();
        if (!SelectedOne(combo)) throw new InvalidOperationException("Actual selected archive ID/server is not exact source caption archive1; chooser Accept refused.");
        var accept = ResolveObserved("Save.Native.Archive.Accept", ["Button"]);
        if (!accept.Patterns.Invoke.IsSupported) throw new InvalidOperationException("Actual chooser Accept Invoke required.");
        RequireClearInput("ImmediatelyBeforeArchiveOneChooserAccept");
        if (!SelectedOne(combo)) throw new InvalidOperationException("Actual archive selection changed before chooser Accept.");
        // Pinned source NativeSaveArchiveWindow handler ONLY assigns Selected and closes chooser.
        // NativeDocumentSaveDesktop then opens requisites; Save.New.Accept is never invoked here.
        accept.Patterns.Invoke.Pattern.Invoke();
        Events.Add(new { Action = "AcceptOnlyArchiveOneChooserSelection", AutomationId = "Save.Native.Archive.Accept", Caption = caption, ArchiveIdFromPinnedSourceCaption = 1,
            SourceContract = "NativeSaveArchiveWindow.Selected assignment + Close; not document Save dispatch", Utc = DateTime.UtcNow });

        bool SelectedOne(AutomationElement current)
        {
            var selected = current.Patterns.Selection.Pattern.Selection.Value;
            return selected.Length == 1 && selected[0].Properties.ProcessId.Value == process.Id && selected[0].Patterns.SelectionItem.IsSupported
                && selected[0].Patterns.SelectionItem.Pattern.IsSelected.Value && Caption(selected[0]) == caption;
        }
        string? Caption(AutomationElement item)
        {
            // Choice.ToString() intentionally returns "Choice". Prefer the actual visible caption
            // from its UIA text child when the item Name is that non-caption fallback.
            var captions = new[] { item.Name }.Concat(item.FindAllDescendants().Where(e => e.ControlType.ToString() == "Text").Select(e => e.Name))
                .Where(value => System.Text.RegularExpressions.Regex.IsMatch(value, @"^Архив № [1-9][0-9]* \([^()]+\)$")).Distinct().ToArray();
            return captions.Length == 1 ? captions[0] : null;
        }
    }
    private static void Escape()
    {
        Guard("BeforeKnownOutputEscape"); RequireClearInput("ImmediatelyBeforeKnownOutputEscape");
        var inputs = new[] { new INPUT { Type = 1, Data = new UNION { Keyboard = new KEYBDINPUT { Vk = 27 } } }, new INPUT { Type = 1, Data = new UNION { Keyboard = new KEYBDINPUT { Vk = 27, Flags = 2 } } } };
        uint accepted = SendInput(2, inputs, Marshal.SizeOf<INPUT>());
        Events.Add(new { Action = "KnownOutputEscape", RequestedEvents = 2, AcceptedEvents = accepted, Utc = DateTime.UtcNow });
        Thread.Sleep(90); RequireClearInput("AfterKnownOutputEscape");
        if (accepted != 2) throw new InvalidOperationException("Partial native Escape; no retry/release.");
    }
    private static void RequireClearInput(string phase)
    {
        int[] held = new[] { 0x10,0x11,0x12,0xA0,0xA1,0xA2,0xA3,0xA4,0xA5,0x5B,0x5C,0x1B,1,2,4,5,6 }.Where(vk => (GetAsyncKeyState(vk) & 0x8000) != 0).ToArray();
        Events.Add(new { Action = "InputStateGuard", Phase = phase, HeldVirtualKeys = held });
        if (held.Length != 0) throw new InvalidOperationException("Held modifier/button/Escape; no user-key releases.");
    }
    private static object Fact(AutomationElement e) => new { AutomationId = e.Properties.AutomationId.ValueOrDefault, Name = e.Properties.Name.ValueOrDefault,
        RuntimeId = RuntimeIdKey(e), SaveToolbarBinding = ObserveSaveToolbarBinding(e), SaveMenuAncestryDiagnostic = ObserveSaveMenuAncestryDiagnostic(e), DocumentMenuScope = ObserveDocumentMenuScope(e),
        ControlType = e.ControlType.ToString(), Enabled = e.IsEnabled, Offscreen = e.IsOffscreen, BoundsPx = e.BoundingRectangle,
        Focused = e.Properties.HasKeyboardFocus.ValueOrDefault, Value = e.Patterns.Value.IsSupported ? e.Patterns.Value.Pattern.Value.Value : null,
        Patterns = new { Invoke = e.Patterns.Invoke.IsSupported, ExpandCollapse = e.Patterns.ExpandCollapse.IsSupported, SelectionItem = e.Patterns.SelectionItem.IsSupported } };
    private static string RuntimeIdKey(AutomationElement element)
    {
        if (element.FrameworkAutomationElement.RuntimeId.Value is not int[] { Length: > 0 } runtimeId)
            throw new InvalidOperationException("Actual nonempty integer UIA RuntimeId required; unsupported identity cannot collapse snapshot or chooser aliases.");
        return string.Join("/", runtimeId.Select(value => value.ToString(System.Globalization.CultureInfo.InvariantCulture)));
    }
    private static void Snapshot(string phase)
    {
        if (Observe() != initialBounds) throw new InvalidOperationException("Target bounds changed during read-only capture.");
        var nodes = root.FindAllDescendants(); if (nodes.Length > 2000) throw new InvalidOperationException("UIA node budget exceeded.");
        // Collapse duplicated UIA paths by actual runtime equality for a reusable one-control observation.
        var unique = nodes.GroupBy(RuntimeIdKey).Select(group => group.First()).ToArray();
        var focus = automation.FocusedElement();
        if (root.AutomationId == "Settings.News.Window")
        {
            bool newsBehindMain = NewsBehindExactOwnMain();
            object? newsFocus = focus is not null && focus.Properties.ProcessId.Value == process.Id &&
                (Within(focus, root) || newsBehindMain && Within(focus, main)) ? Fact(focus) : null;
            Write(phase + ".json", new { Pid = process.Id, ProcessStartedUtc = process.StartTime.ToUniversalTime(), request.MainWindowHandle, WindowHandle = request.WindowHandle,
                Root = Fact(root), Focus = newsFocus, Nodes = unique.Select(Fact).ToArray(), PhysicalCaptureStatus = "NOT_CAPTURED_STARTUP_NEWS_METADATA_ONLY",
                NewsBehindExactOwnMain = newsBehindMain, NoNewsVisualAcceptanceClaim = true, ObservedUtc = DateTime.UtcNow });
            return; // News is not an A66 visual pilot. Never capture potentially obscured News pixels, under any foreground.
        }
        Write(phase + ".json", new { Pid = process.Id, ProcessStartedUtc = process.StartTime.ToUniversalTime(), request.MainWindowHandle, WindowHandle = request.WindowHandle,
            Root = Fact(root), Focus = focus is not null && Within(focus, root) ? Fact(focus) : null, Nodes = unique.Select(Fact).ToArray(), ObservedUtc = DateTime.UtcNow });
        if (Observe() != initialBounds) throw new InvalidOperationException("Target changed before capture.");
        using var capture = FlaUI.Core.Capturing.Capture.Rectangle(initialBounds);
        if (Observe() != initialBounds) throw new InvalidOperationException("Target changed during capture.");
        capture.ToFile(Path.Combine(output, phase + ".png"));
    }
    private static void WritePrimaryBinding()
    {
        string path = NativeMainPolicy.QaPath(owner.GetProperty("PrimaryUiBindingFile").GetString()!);
        if (File.Exists(path))
        {
            if (!NativeMainPolicy.CheckBinding(path, process.Id, process.StartTime.ToUniversalTime(), validation).Valid) throw new InvalidOperationException("Existing primary binding mismatch.");
            return;
        }
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        JsonSerializer.Serialize(file, new { Purpose = "A66_NATIVE_MAIN_PRIMARY_UI", Pid = process.Id, ProcessStartedUtc = process.StartTime.ToUniversalTime(),
            MainWindowHandle = request.MainWindowHandle, MainAutomationId = "DocView.MainWindow", validation.BundleManifestSha256, ObservedUtc = DateTime.UtcNow }, Json);
    }
    private static void Write(string file, object value) => File.WriteAllText(Path.Combine(output, file), JsonSerializer.Serialize(value, Json));
    private sealed record Request(int SchemaVersion, string OwnerFile, string OwnerSha256, long MainWindowHandle, long WindowHandle, string ExpectedRootAutomationId,
        string OutputDirectory, string Command, string? ObservationFile = null, string ObservedControlType = "", string ObservedName = "",
        bool RootOwnedMainWindowManagementAuthorized = false, string? RoleProofFile = null, string? RoleProofSha256 = null);
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct WINDOWPLACEMENT { public uint Length, Flags, ShowCmd; public POINT Min, Max; public RECT Normal; }
    [StructLayout(LayoutKind.Sequential)] private struct INPUT { public uint Type; public UNION Data; }
    [StructLayout(LayoutKind.Explicit)] private struct UNION { [FieldOffset(0)] public KEYBDINPUT Keyboard; [FieldOffset(0)] public MOUSEINPUT Mouse; }
    [StructLayout(LayoutKind.Sequential)] private struct KEYBDINPUT { public ushort Vk, Scan; public uint Flags, Time; public UIntPtr Extra; }
    [StructLayout(LayoutKind.Sequential)] private struct MOUSEINPUT { public int X, Y; public uint Data, Flags, Time; public UIntPtr Extra; }
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, uint command);
    [DllImport("user32.dll")] private static extern IntPtr GetLastActivePopup(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool GetWindowPlacement(IntPtr hwnd, ref WINDOWPLACEMENT placement);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);
    [DllImport("user32.dll")] private static extern bool CloseDesktop(IntPtr handle);
    [DllImport("user32.dll")] private static extern IntPtr GetProcessWindowStation();
    [DllImport("user32.dll")] private static extern IntPtr GetThreadDesktop(uint threadId);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetUserObjectInformationW(IntPtr handle, int index, StringBuilder value, int length, out int needed);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT bounds);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT point);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] private static extern IntPtr GetThreadDpiAwarenessContext();
    [DllImport("user32.dll")] private static extern int GetAwarenessFromDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, INPUT[] input, int size);
}
