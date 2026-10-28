using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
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
    private static IntPtr Hwnd => new(request.WindowHandle);

    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            if (args.Length != 1) throw new ArgumentException("NativeEntryDriver <root-authored-request.json>; use Run-NativeEntry.ps1.");
            request = NativeMainPolicy.Read<Request>(NativeMainPolicy.QaPath(args[0]));
            if (request.SchemaVersion != 1 || !Roots.Contains(request.ExpectedRootAutomationId)) throw new ArgumentException("Fixed known native UI root required.");
            output = NativeMainPolicy.QaPath(request.OutputDirectory);
            if (Directory.Exists(output)) throw new IOException("Fresh output required.");
            Directory.CreateDirectory(output);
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
                bool activate = request.Command == "ActivateOwned";
                initialBounds = activate ? ObserveForCaptionActivation() : Observe();
                if (activate)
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
                Write("result.json", new { SchemaVersion = 1, Status = request.Command is "Inspect" or "ActivateOwned" ? "OBSERVED_REQUIRES_REVIEW" : "PUBLIC_UI_DISPATCHED_REQUIRES_FRESH_INSPECTION",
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
        for (int i = 0; i < 16 && hwnd != IntPtr.Zero; i++, hwnd = GetWindow(hwnd, 4)) if (hwnd == new IntPtr(request.MainWindowHandle)) return true;
        return false;
    }
    private static Rectangle Observe()
    {
        if (Clock.Elapsed > TimeSpan.FromSeconds(22)) throw new TimeoutException("Internal driver budget exhausted.");
        RequireNativePid(Hwnd); RequireNativePid(new IntPtr(request.MainWindowHandle));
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
        RequireNativePid(Hwnd); RequireNativePid(new IntPtr(request.MainWindowHandle));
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
        if (root.FindAllDescendants().Any(e => !e.IsOffscreen && (e.ClassName.Contains("ContentDialog", StringComparison.OrdinalIgnoreCase) || e.ClassName is "#32770" or "TaskDialog")))
            throw new InvalidOperationException("Unexpected modal/auth/security/picker UI; no interaction.");
        if (newsBehindMain && main.FindAllDescendants().Any(e => !e.IsOffscreen && (e.ClassName.Contains("ContentDialog", StringComparison.OrdinalIgnoreCase) || e.ClassName is "#32770" or "TaskDialog")))
            throw new InvalidOperationException("Unexpected modal/auth/security/picker in own Main prevents News closure.");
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
            "OpenSave" => ("Menu.Save", ["MenuItem", "Button"], false, false),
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
        return ResolveObservedExact(id, request.ObservedControlType, request.ObservedName);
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
            var unique = items.GroupBy(e => string.Join("/", e.FrameworkAutomationElement.RuntimeId)).Select(g => g.First()).ToArray();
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
        ControlType = e.ControlType.ToString(), Enabled = e.IsEnabled, Offscreen = e.IsOffscreen, BoundsPx = e.BoundingRectangle,
        Focused = e.Properties.HasKeyboardFocus.ValueOrDefault, Value = e.Patterns.Value.IsSupported ? e.Patterns.Value.Pattern.Value.Value : null,
        Patterns = new { Invoke = e.Patterns.Invoke.IsSupported, ExpandCollapse = e.Patterns.ExpandCollapse.IsSupported, SelectionItem = e.Patterns.SelectionItem.IsSupported } };
    private static void Snapshot(string phase)
    {
        if (Observe() != initialBounds) throw new InvalidOperationException("Target bounds changed during read-only capture.");
        var nodes = root.FindAllDescendants(); if (nodes.Length > 2000) throw new InvalidOperationException("UIA node budget exceeded.");
        // Collapse duplicated UIA paths by actual runtime equality for a reusable one-control observation.
        var unique = nodes.GroupBy(e => string.Join("/", e.FrameworkAutomationElement.RuntimeId)).Select(group => group.First()).ToArray();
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
        string OutputDirectory, string Command, string? ObservationFile = null, string ObservedControlType = "", string ObservedName = "");
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct INPUT { public uint Type; public UNION Data; }
    [StructLayout(LayoutKind.Explicit)] private struct UNION { [FieldOffset(0)] public KEYBDINPUT Keyboard; [FieldOffset(0)] public MOUSEINPUT Mouse; }
    [StructLayout(LayoutKind.Sequential)] private struct KEYBDINPUT { public ushort Vk, Scan; public uint Flags, Time; public UIntPtr Extra; }
    [StructLayout(LayoutKind.Sequential)] private struct MOUSEINPUT { public int X, Y; public uint Data, Flags, Time; public UIntPtr Extra; }
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, uint command);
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
