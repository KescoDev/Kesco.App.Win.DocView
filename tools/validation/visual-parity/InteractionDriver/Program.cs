using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Capturing;
using FlaUI.UIA3;

// A root coordinator attests only its own diagnostic fixtures. This executable never launches a target.
internal static partial class Program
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
    private static AutomationElement? parentRoot;
    private static AutomationElement? parameterSubmenuRoot;
    private static Rectangle parameterSubmenuBounds;
    private static AutomationElement? pageChoiceRoot;
    private static Rectangle pageChoiceBounds;
    private static Rectangle originalBounds;
    private static IntPtr Hwnd => new(owner.WindowHandle);
    private static bool ChildMode => owner.ParentWindowHandle > 0;
    private static bool PopupChild => ChildMode && owner.ExpectedRootAutomationId is ("Editor.PageMenu" or "Editor.ThumbnailMenu");
    private static bool NewOutputInput => ToolbarZoomDropdownInput || ToolbarOverflowInput || LayoutInput || PageChoiceInput || ParameterInput || ApplyInput || PageNavigationInput || RenameInput || request.Command is "context-menu" or "cancel-child" or "expand-parameters" || request.Command == "click-safe-control" && request.Role == "output-rename";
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
            ValidateArchiveChooserRequest();
            ValidateToolbarZoomDropdownRequest();
            ValidateToolbarOverflowRequest();
            ValidateLayoutRequest();
            ValidateSearchSizingRequest();
            ValidateSearchHorizontalScrollRequest();
            if (ChildMode && !ArchiveChooserRoute && (owner.Scenario != "Output" || owner.ParentWindowHandle == owner.WindowHandle || !RenameInput && !ParameterInput && !PageChoiceInput && !ApplyInput && request.Command is not ("inspect-child" or "inspect-page-choices" or "cancel-child" or "expand-parameters")
                || owner.ExpectedRootAutomationId is not ("Output.Name.Window" or "Editor.Apply.Window" or "Editor.PageMenu" or "Editor.ThumbnailMenu")))
                throw new InvalidOperationException("Parent binding is only for fixed Output child inspect/cancel roots.");
            if (!ChildMode && request.Command is ("inspect-child" or "cancel-child" or "expand-parameters")) throw new InvalidOperationException("Child commands require explicit parent HWND binding.");
            if (RenameInput && (!ChildMode || PopupChild || owner.ExpectedRootAutomationId != "Output.Name.Window"))
                throw new InvalidOperationException("Rename input requires its explicit exact child binding.");
            if (PageNavigationInput && (ChildMode || owner.ParameterSubmenuWindowHandle != 0 || owner.Scenario != "Output" || owner.ExpectedRootAutomationId != "ArchiveOutput.Window"))
                throw new InvalidOperationException("Fixed page navigation only permits the exact ready-bound Disk parent without child/submenu.");
            if ((ParameterInput || PageChoiceInput || ApplyInput) && (!ChildMode || owner.Scenario != "Output" || request.Key.Length != 0)) throw new InvalidOperationException("Fixed parameter/Apply input requires explicit Output child binding and no arbitrary key.");
            if (ParameterInput && (!PopupChild || owner.ParameterSubmenuWindowHandle == 0) || ApplyInput && (PopupChild || owner.ExpectedRootAutomationId != "Editor.Apply.Window" || owner.ParameterSubmenuWindowHandle != 0))
                throw new InvalidOperationException("Fixed parameter input requires the actual bound submenu; Apply requires its exact actual child.");
            if (PopupChild && !ParameterInput && !PageChoiceInput && request.Command is not ("inspect-child" or "inspect-page-choices" or "expand-parameters")) throw new InvalidOperationException("Known popup menu input is limited to fixed parameter commands.");
            if (request.Command == "expand-parameters" && !PopupChild) throw new InvalidOperationException("Parameter expansion is only permitted in the two known Output context menus.");
            if (owner.ParameterSubmenuWindowHandle != 0 && (!PopupChild || !ParameterInput && !PageChoiceInput && request.Command is not ("inspect-child" or "inspect-page-choices") || owner.ParameterSubmenuWindowHandle == owner.WindowHandle || owner.ParameterSubmenuWindowHandle == owner.ParentWindowHandle))
                throw new InvalidOperationException("Optional nested parameter HWND is only a distinct read-only submenu binding.");
            if (owner.ChoicePopupWindowHandle != 0 && (!PopupChild || owner.ParameterSubmenuWindowHandle == 0 || !PageChoiceInput && request.Command != "inspect-page-choices"
                || owner.ChoicePopupWindowHandle == owner.WindowHandle || owner.ChoicePopupWindowHandle == owner.ParentWindowHandle || owner.ChoicePopupWindowHandle == owner.ParameterSubmenuWindowHandle))
                throw new InvalidOperationException("Choice popup must be a distinct actual bound native HWND for fixed inspection/choice only.");
            if ((PageChoiceInput || request.Command == "inspect-page-choices") && owner.ChoicePopupWindowHandle == 0)
                throw new InvalidOperationException("Actual explicit native page-choice popup binding required.");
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
                if (ready.GetProperty("Pid").GetInt32() != owner.Pid || ready.GetProperty("WindowHandle").GetInt64() != (ChildMode ? owner.ParentWindowHandle : owner.WindowHandle))
                    throw new InvalidOperationException("Ready PID/HWND differ from ownership receipt.");
                if (RenameInput) VerifyRenameFixture(ready);
                if (LayoutInput) VerifyLayoutFixture(ready);
                if (ToolbarOverflowRoute) VerifyToolbarOverflowFixture(ready);
                if (ArchiveChooserRoute) VerifyArchiveChooserFixture(ready);
                if (SearchSizingInput) VerifySearchSizingFixture(ready);
                if (SearchHorizontalScrollInput) VerifySearchHorizontalScrollFixture(ready);
                if (PageNavigationInput) VerifyPageNavigationFixture(ready);
                if (ParameterInput || PageChoiceInput || request.Command == "inspect-page-choices" || ApplyInput) VerifyParametersFixture(ready);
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
                if (ChildMode)
                {
                    parentRoot = automation.FromHandle(new IntPtr(owner.ParentWindowHandle));
                    if (ArchiveChooserRoute) VerifyArchiveChooserBinding(); else VerifyOutputBinding();
                    if (PopupChild && root.Properties.AutomationId.ValueOrDefault != owner.ExpectedRootAutomationId)
                    {
                        // Lookup stays inside this exact native popup HWND; never inspect the desktop as a fallback.
                        var menus = root.FindAllDescendants(cf => cf.ByAutomationId(owner.ExpectedRootAutomationId));
                        if (menus.Length != 1) throw new InvalidOperationException("One known menu root inside the exact bound popup HWND required.");
                        root = menus[0];
                    }
                }
                if (root.Properties.ProcessId.Value != owner.Pid || root.AutomationId != owner.ExpectedRootAutomationId)
                    throw new InvalidOperationException("Exact root PID/AutomationId mismatch (empty ID must be explicit).");
                if (ChildMode && root.ControlType.ToString() != (PopupChild ? "Menu" : "Window")) throw new InvalidOperationException("Known child must expose its actual Menu/Window UIA type.");
                if (owner.ParameterSubmenuWindowHandle != 0)
                {
                    parameterSubmenuRoot = automation.FromHandle(new IntPtr(owner.ParameterSubmenuWindowHandle));
                    VerifyParameterSubmenu();
                    parameterSubmenuBounds = ParameterSubmenuRectangle();
                }
                if (owner.ChoicePopupWindowHandle != 0)
                {
                    pageChoiceRoot = automation.FromHandle(new IntPtr(owner.ChoicePopupWindowHandle));
                    pageChoiceBounds = PageChoiceRectangle();
                    VerifyPageChoicePopup();
                }
                if (ToolbarOverflowRoute)
                {
                    toolbarOverflowBounds = ObserveToolbarOverflowNative(false);
                    toolbarOverflowRoot = automation.FromHandle(new IntPtr(owner.ToolbarOverflowWindowHandle));
                    if (ToolbarZoomDropdownRoute)
                    {
                        toolbarZoomDropdownBounds = ObserveToolbarZoomDropdownNative(false);
                        toolbarZoomDropdownRoot = automation.FromHandle(new IntPtr(owner.ToolbarZoomDropdownWindowHandle));
                        VerifyToolbarZoomDropdownSignature();
                    }
                    else VerifyToolbarOverflowSignature();
                }
                if (NewOutputInput) VerifyOutputBinding();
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
                        case "inspect": case "display-inspect": case "inspect-child": case "inspect-page-choices": break;
                        case "inspect-toolbar-overflow": break;
                        case "inspect-toolbar-zoom-dropdown": break;
                        case "search-size-minimum": case "search-size-wide-client": ResizeFixedSearch(); break;
                        case "search-hscroll-hover-thumb": case "search-hscroll-drag-right10": SearchHorizontalScrollAction(); break;
                        case "search-hscroll-to-end100": SearchHorizontalScrollToEnd(); break;
                        case "toolbar-zoom-dropdown-enter100": ToolbarZoomDropdownAction(); break;
                        case "toolbar-overflow-focus-zoom": case "toolbar-overflow-zoom100":
                        case "toolbar-overflow-tab": case "toolbar-overflow-shifttab": case "toolbar-overflow-expand-zoom": ToolbarOverflowAction(); break;
                        case "click-safe-control": Click(ResolveAllowed()); break;
                        case "archive-person-inspect": VerifyArchiveChooserSignature(); break;
                        case "archive-person-open": case "archive-person-select-one": case "archive-person-choose-one":
                        case "archive-person-apply": case "archive-person-cancel":
                        case "archive-person-enter-apply": case "archive-person-enter-cancel":
                        case "archive-person-tab": case "archive-person-shifttab": case "archive-person-escape": ArchiveChooserAction(); break;
                        case "context-menu":
                            if (request.Role is not ("output-context-page" or "output-context-thumbnail")) throw new InvalidOperationException("Right-click only permits observed Output page/thumbnail roles.");
                            Click(ResolveAllowed(), rightButton: true); break;
                        case "cancel-child":
                            string cancel = owner.ExpectedRootAutomationId switch { "Output.Name.Window" => "Output.Name.Cancel", "Editor.Apply.Window" => "Editor.Apply.Cancel", _ => throw new InvalidOperationException("This child has no authorized cancel action.") };
                            if (request.AutomationId != cancel || request.Role != "output-child-cancel") throw new InvalidOperationException("Only the exact known child Cancel button is permitted.");
                            Click(ResolveAllowed()); break;
                        case "expand-parameters": ExpandParameters(); break;
                        case "rename-authored-value": case "rename-restore": case "rename-accept":
                        case "rename-enter-value": case "rename-enter-accept": case "rename-escape": RenameAction(); break;
                        case "page-one": case "page119": case "page1000": NavigateFixedPage(); break;
                        case "layout-thumbnails-toggle": case "layout-tab-edit": case "layout-tab-output":
                        case "layout-image-first": case "layout-image-second":
                        case "layout-focus-tree": case "layout-focus-page": case "layout-focus-zoom":
                        case "layout-focus-format": case "layout-focus-color": case "layout-focus-annotations": case "layout-focus-stamps":
                        case "layout-tab": case "layout-shifttab": case "layout-zoom100":
                        case "layout-inner-drag-left10": case "layout-inner-drag-right10":
                        case "layout-outer-drag-left10": case "layout-outer-drag-right10": case "layout-toolbar-overflow-open": OutputLayoutAction(); break;
                        case "parameters-page-all": case "parameters-page-span": case "parameters-page-list":
                        case "parameters-pages-span23": case "parameters-pages-list23":
                        case "parameters-apply-selected": case "parameters-apply-all": ParameterAction(); break;
                        case "parameters-expand-page-mode": ExpandPageMode(); break;
                        case "parameters-choose-all": case "parameters-choose-span": case "parameters-choose-list": ChoosePageMode(); break;
                        case "apply-color-on": case "apply-annotations-off": case "apply-stamps-off": case "apply-format-off":
                        case "apply-confirm": ApplyAction(); break;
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
                    if (ToolbarZoomDropdownInput) RecordAfterToolbarZoomDropdownInput();
                    else if (ToolbarOverflowInput) RecordAfterToolbarOverflowInput();
                    else if (ArchiveChooserInput) RecordAfterArchiveChooserInput();
                    else if (NewOutputInput) RecordAfterOutputInput();
                    else if (request.Command != "close-request") Snapshot("after");
                }
            }
            Write("result.json", new { SchemaVersion = 1, Status = request.Command == "search-hscroll-to-end100" ? "FUNCTIONAL_UIA_HSCROLL_ONLY" : SearchSizingInput ? "FIXED_SEARCH_SIZE_OBSERVED_REQUIRES_REVIEW" : NewOutputInput || ArchiveChooserInput ? "INPUT_DISPATCHED_REQUIRES_FRESH_OWNED_INSPECTION" : "OBSERVED", request.Command, owner.Scenario, owner.Pid, owner.WindowHandle, owner.ParentWindowHandle, Events,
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
        if (ArchiveChooserRoute) return ObserveArchiveChooser(stable);
        if (ChildMode) return ObserveChild(stable);
        if (Clock.Elapsed > TimeSpan.FromSeconds(22)) throw new TimeoutException("Internal 22-second budget exhausted; external supervisor remains mandatory.");
        GetWindowThreadProcessId(Hwnd, out uint pid);
        if (pid != owner.Pid || !IsWindowVisible(Hwnd) || !GetWindowRect(Hwnd, out var r) || r.Right <= r.Left || r.Bottom <= r.Top || GetForegroundWindow() != Hwnd)
            throw new InvalidOperationException("Exact owned visible root must remain foreground.");
        if (!GetCursorPos(out _) || target.HasExited || target.StartTime.ToUniversalTime() != owner.ProcessStartedUtc.ToUniversalTime()) throw new InvalidOperationException("Interactive desktop/identity unavailable.");
        var bounds = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
        if (stable && bounds != originalBounds) throw new InvalidOperationException("Window bounds changed.");
        if (ToolbarOverflowRoute) ObserveToolbarOverflowNative(stable);
        if (ToolbarZoomDropdownRoute) ObserveToolbarZoomDropdownNative(stable);
        if (NewOutputInput && root is not null) VerifyOutputBinding();
        return bounds;
    }
    private static Rectangle ObserveChild(bool stable)
    {
        if (Clock.Elapsed > TimeSpan.FromSeconds(22)) throw new TimeoutException("Owned child observation budget exhausted.");
        // The disabled parent content during rename is intentional; never require it to be enabled.
        VerifyOutputBinding();
        var foreground = GetForegroundWindow();
        bool popupForeground = PopupChild && (ParameterInput || PageChoiceInput || request.Command is ("inspect-child" or "inspect-page-choices" or "expand-parameters")) && foreground == new IntPtr(owner.ParentWindowHandle);
        bool boundSubmenuForeground = PopupChild && (ParameterInput || PageChoiceInput || request.Command is ("inspect-child" or "inspect-page-choices")) && owner.ParameterSubmenuWindowHandle != 0 && foreground == new IntPtr(owner.ParameterSubmenuWindowHandle);
        bool choiceForeground = PopupChild && (PageChoiceInput || request.Command == "inspect-page-choices") && owner.ChoicePopupWindowHandle != 0 && foreground == new IntPtr(owner.ChoicePopupWindowHandle);
        bool allowedForeground = foreground == Hwnd || popupForeground || boundSubmenuForeground || choiceForeground;
        if (!allowedForeground || !IsWindowVisible(Hwnd) || !IsWindowEnabled(Hwnd) || !GetCursorPos(out _) || !GetWindowRect(Hwnd, out var r)
            || r.Right <= r.Left || r.Bottom <= r.Top) throw new InvalidOperationException("Exact enabled child foreground/visibility required; known read-only menu popup may retain its bound parent foreground.");
        var bounds = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
        if (stable && bounds != originalBounds) throw new InvalidOperationException("Owned child bounds changed.");
        return bounds;
    }
    private static void VerifyOutputBinding()
    {
        if (owner.Scenario != "Output" || target.HasExited || target.StartTime.ToUniversalTime() != owner.ProcessStartedUtc.ToUniversalTime()
            || !target.MainModule!.FileName.Equals(Path.GetFullPath(owner.Executable), StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Exact created Output process identity required.");
        IntPtr parent = ChildMode ? new(owner.ParentWindowHandle) : Hwnd;
        GetWindowThreadProcessId(parent, out uint parentPid);
        if (parentPid != owner.Pid || !IsWindowVisible(parent)) throw new InvalidOperationException("Ready-bound Output parent PID/HWND unavailable.");
        var actualParent = ChildMode ? parentRoot : root;
        if (actualParent is not null && (actualParent.Properties.ProcessId.Value != owner.Pid || actualParent.AutomationId is not ("ArchiveOutput.Window" or "B15.Compose")))
            throw new InvalidOperationException("Parent must be the actual ArchiveOutput.Window/B15.Compose; enabled content is not required for parent identity.");
        if (!ChildMode) return;
        bool reached = false; IntPtr current = Hwnd;
        for (int i = 0; i < 16 && current != IntPtr.Zero; i++)
        {
            GetWindowThreadProcessId(current, out uint pid);
            if (pid != owner.Pid) throw new InvalidOperationException("Every native owner-chain hop must belong to created PID.");
            if (current == parent) { reached = true; break; }
            current = GetWindow(current, 4); // GW_OWNER only; no broad UIA/Desktop ownership inference.
        }
        if (!reached) throw new InvalidOperationException("Exact child-to-ready-parent native Owner chain required; missing popup owner linkage is a blocker.");
        if (owner.ParameterSubmenuWindowHandle != 0)
        {
            bool viaBoundMenu = false; reached = false; current = new IntPtr(owner.ParameterSubmenuWindowHandle);
            for (int i = 0; i < 24 && current != IntPtr.Zero; i++)
            {
                GetWindowThreadProcessId(current, out uint pid);
                if (pid != owner.Pid) throw new InvalidOperationException("Every nested submenu native Owner-chain hop must belong to created PID.");
                if (current == Hwnd) viaBoundMenu = true;
                if (current == parent) { reached = true; break; }
                current = GetWindow(current, 4);
            }
            if (!reached || !viaBoundMenu) throw new InvalidOperationException("Nested parameter HWND must natively lead through the bound known menu HWND to its ready parent; no inferred/desktop fallback.");
        }
        if (owner.ChoicePopupWindowHandle != 0)
        {
            bool viaSubmenu = false, viaMenu = false; reached = false; current = new IntPtr(owner.ChoicePopupWindowHandle);
            for (int i = 0; i < 32 && current != IntPtr.Zero; i++)
            {
                GetWindowThreadProcessId(current, out uint pid);
                if (pid != owner.Pid) throw new InvalidOperationException("Every choice-popup native Owner hop must belong to created PID.");
                if (current == new IntPtr(owner.ParameterSubmenuWindowHandle)) viaSubmenu = true;
                if (current == Hwnd) viaMenu = true;
                if (current == parent) { reached = true; break; }
                current = GetWindow(current, 4);
            }
            if (!reached || !viaSubmenu || !viaMenu) throw new InvalidOperationException("Choice popup must natively lead through exact submenu/menu/ready parent; logical-owner inference forbidden.");
        }
    }
    private static void RecordAfterOutputInput()
    {
        IntPtr foreground = GetForegroundWindow(); GetWindowThreadProcessId(foreground, out uint pid);
        bool targetStillVisible = IsWindow(Hwnd) && IsWindowVisible(Hwnd);
        Write("after-dispatch.json", new { owner.Pid, owner.WindowHandle, owner.ParentWindowHandle, ForegroundHwnd = foreground.ToInt64(), ForegroundPid = pid,
            ForegroundIsOriginalTarget = foreground == Hwnd, ForegroundBelongsToCreatedPid = pid == owner.Pid, TargetStillVisible = targetStillVisible,
            NoAutomaticFollowupInput = true, NextStep = PageNavigationInput ? "Root freshly inspects the same parent and checks actual SourceCurrentPageNumber/rendered-page facts; text alone is not navigation proof." : "Root binds actual own child HWND externally and inspects it; after Cancel use fresh parent Inspect for focus-return proof.", ObservedUtc = DateTime.UtcNow });
        // No automatic post-transition UIA traversal: root must bind/verify the actual native
        // popup/child owner chain first, even when the parent remains foreground.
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
        RuntimeId = Safe(() => LayoutRuntimeId(e)),
        NativeWindowHandle = Safe(() => e.Properties.NativeWindowHandle.ValueOrDefault.ToString()),
        ClassName = Safe(() => e.ClassName), ControlType = Safe(() => e.ControlType.ToString()), Enabled = Safe(() => e.IsEnabled.ToString()),
        Offscreen = Safe(() => e.IsOffscreen.ToString()), HasKeyboardFocus = Safe(() => e.Properties.HasKeyboardFocus.Value.ToString()),
        IsKeyboardFocusable = Safe(() => e.Properties.IsKeyboardFocusable.Value.ToString()), BoundsPx = e.BoundingRectangle,
        Value = Safe(() => e.Patterns.Value.IsSupported ? e.Patterns.Value.Pattern.Value.Value : "<unsupported>"),
        Selected = Safe(() => e.Patterns.SelectionItem.IsSupported ? e.Patterns.SelectionItem.Pattern.IsSelected.Value.ToString() : "<unsupported>"),
        SelectedChoices = Safe(() => e.Patterns.Selection.IsSupported ? string.Join("|", e.Patterns.Selection.Pattern.Selection.Value.Select(item => item.Name)) : "<unsupported>"),
        ExpandCollapseState = Safe(() => e.Patterns.ExpandCollapse.IsSupported ? e.Patterns.ExpandCollapse.Pattern.ExpandCollapseState.Value.ToString() : "<unsupported>"),
        ToggleState = Safe(() => e.Patterns.Toggle.IsSupported ? e.Patterns.Toggle.Pattern.ToggleState.Value.ToString() : "<unsupported>"),
        Patterns = new { Value = e.Patterns.Value.IsSupported, Invoke = e.Patterns.Invoke.IsSupported, SelectionItem = e.Patterns.SelectionItem.IsSupported,
            ExpandCollapse = e.Patterns.ExpandCollapse.IsSupported, Toggle = e.Patterns.Toggle.IsSupported, Text = e.Patterns.Text.IsSupported, RangeValue = e.Patterns.RangeValue.IsSupported } };
    private static string Safe(Func<string> f) { try { return f(); } catch { return "<unavailable>"; } }
    private static void Snapshot(string phase)
    {
        if (ToolbarZoomDropdownRoute) { SnapshotToolbarZoomDropdown(phase); return; }
        if (ToolbarOverflowRoute) { SnapshotToolbarOverflow(phase); return; }
        if (owner.ChoicePopupWindowHandle != 0) { SnapshotPageChoicePopup(phase); return; }
        if (owner.ParameterSubmenuWindowHandle != 0) { SnapshotParameterSubmenu(phase); return; }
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
        if (PopupChild)
        {
            // Expanded parameter contents belong to a separate native popup; do not inspect their
            // properties through a logical tree until root supplies the exact nested HWND binding.
            var opener = nodes.Where(e => e.Properties.AutomationId.ValueOrDefault == "Output.ImageParameters").ToArray();
            if (opener.Length == 1) nodes = nodes.Where(e => e.Equals(opener[0]) || !Within(e, opener[0])).ToArray();
        }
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
        if (ArchiveChooserInput || LayoutInput)
        {
            var age = DateTime.UtcNow - observation.GetProperty("ObservedUtc").GetDateTime().ToUniversalTime();
            if (age < TimeSpan.Zero || age > TimeSpan.FromSeconds(60))
                throw new InvalidOperationException("Archive chooser input requires this exact root's observation within60seconds.");
        }
        long observationHwnd = ParameterInput ? owner.ParameterSubmenuWindowHandle : owner.WindowHandle;
        if (observation.GetProperty("Pid").GetInt32() != owner.Pid || observation.GetProperty("WindowHandle").GetInt64() != observationHwnd)
            throw new InvalidOperationException("Observation belongs to another target.");
        var observed = observation.GetProperty("Nodes").EnumerateArray().Where(x => x.GetProperty("AutomationId").GetString() == a.AutomationId).ToArray();
        if (observed.Length != 1 || observed[0].GetProperty("ControlType").GetString() != a.ControlType || observed[0].GetProperty("Name").GetString() != a.Name)
            throw new InvalidOperationException("Selector must uniquely match exact observed control facts.");
        var allowedRoot = ParameterInput ? parameterSubmenuRoot! : root;
        var matches = allowedRoot.FindAllDescendants(cf => cf.ByAutomationId(a.AutomationId));
        if (matches.Length != 1) throw new InvalidOperationException("Missing or ambiguous live selector.");
        var e = matches[0];
        if (!Within(e, allowedRoot) || e.ControlType.ToString() != a.ControlType || e.Name != a.Name || !e.IsEnabled || e.IsOffscreen)
            throw new InvalidOperationException("Live enabled/onscreen owned control must match observed name/type.");
        if (LayoutInput) RequireObservedLayoutNode(e, observation);
        if (a.AutomationId is "Save.New.Accept" or "ArchiveOutput.Save" or "B15.Send") throw new InvalidOperationException("Persistence and transport are unconditionally denied.");
        if (!ExactRenameAccept(a.AutomationId, a.Role, a.ControlType) && Regex.IsMatch(a.AutomationId, @"Accept|\.Send\b|\.Save\b|AddFiles|Download|Print|Scan", RegexOptions.IgnoreCase)
            || !ExactApplyControl(a.AutomationId, a.Role, a.ControlType) && !LayoutHarmlessCaption(a.AutomationId, a.ControlType) && a.Role != "output-tab" && Regex.IsMatch(a.Name, @"Отправ|Сохран|Печат|Сканир|Добавить|Загрузить", RegexOptions.IgnoreCase))
            throw new InvalidOperationException("Effectful action is never allowed.");
        bool safe = (owner.Scenario, a.Role, a.ControlType) switch
        {
            ("Output", "output-layout", _) => LayoutInput && IsLayoutAnchor(a.AutomationId, a.ControlType),
            ("Search", "search-category", "TreeItem" or "ListItem" or "TabItem") => true,
            ("Search", "search-field", "Edit" or "ComboBox" or "Tree") => true,
            ("Archive", "archive-date", "Edit") => true,
            ("Archive", "archive-calendar", "Button") => true,
            ("Output", "output-tab", "TabItem") => a.Name is "Editing" or "Output" or "Редактирование" or "Выгрузка" or "Вывод" or "Отправка",
            ("Output", "output-rename", "Button") => request.Command == "click-safe-control" && !ChildMode && a.AutomationId == "Editor.OutputName",
            ("Output", "output-context-page", "Pane") => request.Command == "context-menu" && !ChildMode && a.AutomationId == "Editor.Page",
            ("Output", "output-context-thumbnail", "ListItem") => request.Command == "context-menu" && !ChildMode && Regex.IsMatch(a.AutomationId, @"^Editor\.Thumbnail\.[0-9a-fA-F]{32}$"),
            ("Output", "output-child-cancel", "Button") => request.Command == "cancel-child" && ChildMode &&
                (owner.ExpectedRootAutomationId == "Output.Name.Window" && a.AutomationId == "Output.Name.Cancel" || owner.ExpectedRootAutomationId == "Editor.Apply.Window" && a.AutomationId == "Editor.Apply.Cancel"),
            ("Output", "output-parameters-menu", "MenuItem") => request.Command == "expand-parameters" && PopupChild && owner.ParameterSubmenuWindowHandle == 0
                && a.AutomationId == "Output.ImageParameters" && a.Name == "Параметры изображения",
            ("Output", "output-rename-value", "Edit") => RenameInput && owner.ExpectedRootAutomationId == "Output.Name.Window" && a.AutomationId == "Output.Name.Value"
                && request.Command is "rename-authored-value" or "rename-enter-value" or "rename-escape",
            ("Output", "output-rename-restore", "Button") => RenameInput && owner.ExpectedRootAutomationId == "Output.Name.Window" && a.AutomationId == "Output.Name.Restore" && request.Command == "rename-restore",
            ("Output", "output-rename-accept", "Button") => ExactRenameAccept(a.AutomationId, a.Role, a.ControlType),
            ("Output", "output-page-number", "ComboBox") => PageNavigationInput && !ChildMode && owner.ParameterSubmenuWindowHandle == 0
                && owner.ExpectedRootAutomationId == "ArchiveOutput.Window" && a.AutomationId == "Editor.PageNumber",
            ("Output", "output-parameter", _) => ExactParameterControl(a.AutomationId, a.ControlType),
            ("Output", "output-apply", _) => ExactApplyControl(a.AutomationId, a.Role, a.ControlType),
            _ => false
        };
        if (ArchiveChooserInput) safe = ExactArchiveChooserControl(a.AutomationId, a.Role, a.ControlType);
        if (!safe) throw new InvalidOperationException("Scenario/role/type is outside bounded safe-input set.");
        return e;
    }
    private static AutomationElement ParameterOpener()
    {
        var items = root.FindAllDescendants(cf => cf.ByAutomationId("Output.ImageParameters"));
        if (items.Length != 1 || items[0].Properties.ProcessId.Value != owner.Pid || items[0].ControlType.ToString() != "MenuItem"
            || items[0].Name != "Параметры изображения" || !WithinRoot(items[0])) throw new InvalidOperationException("Exact unique source parameter MenuItem within the bound known popup required.");
        return items[0];
    }
    private static void ExpandParameters()
    {
        if (!PopupChild || owner.ParameterSubmenuWindowHandle != 0 || request.AutomationId != "Output.ImageParameters" || request.Role != "output-parameters-menu")
            throw new InvalidOperationException("Only fixed Output.ImageParameters expansion in a known bound popup is allowed.");
        RequireClearInputState("expand-parameters", "BeforePopupRevalidation", []);
        Observe(true); // Process, ready parent and every native Owner-chain hop are checked before dispatch.
        var item = ResolveAllowed();
        if (!item.Equals(ParameterOpener()) || !item.Patterns.ExpandCollapse.IsSupported) throw new InvalidOperationException("Actual fixed parameter MenuItem ExpandCollapse pattern required.");
        VerifyParameterDispatchContext(item);
        RequireClearInputState("expand-parameters", "BeforeFinalPopupRevalidation", []);
        Observe(true); item = ResolveAllowed(); VerifyParameterDispatchContext(item);
        RequireClearInputState("expand-parameters", "ImmediatelyBeforeExpand", []);
        item.Patterns.ExpandCollapse.Pattern.Expand(); // No Invoke, mouse, value edits, Apply or Accept.
        Events.Add(new { Action = "ExpandOnlyOutputImageParameters", AutomationId = "Output.ImageParameters", Name = "Параметры изображения", Pattern = "ExpandCollapse.Expand",
            ParentWindowHandle = owner.ParentWindowHandle, MenuWindowHandle = owner.WindowHandle, ObservedUtc = DateTime.UtcNow });
    }
    private static void VerifyParameterDispatchContext(AutomationElement item)
    {
        var focused = automation.FocusedElement();
        if (focused is not null && focused.Properties.ProcessId.Value != owner.Pid) throw new InvalidOperationException("Foreign focus/modal prevents parameter expansion.");
        IntPtr parent = new(owner.ParentWindowHandle), last = GetLastActivePopup(parent);
        if (last != IntPtr.Zero && last != parent && last != Hwnd && IsWindowVisible(last) && IsWindowEnabled(last))
            throw new InvalidOperationException("Unexpected active popup/modal prevents parameter expansion.");
        var r = item.BoundingRectangle;
        var point = new POINT { X = (int)(r.Left + r.Width / 2), Y = (int)(r.Top + r.Height / 2) };
        var hit = WindowFromPoint(point); GetWindowThreadProcessId(hit, out uint pid);
        bool observedOwned = item.IsEnabled && !item.IsOffscreen && r.Width > 0 && r.Height > 0 && originalBounds.Contains(point.X, point.Y)
            && pid == owner.Pid && (hit == Hwnd || IsChild(Hwnd, hit)) && WithinRoot(item);
        bool focusedMenuOwned = focused is not null && WithinRoot(focused);
        Events.Add(new { Action = "ParameterPopupFocusAndOwnership", FocusedMenuWithinBoundPopup = focusedMenuOwned, ObservedControlOwned = observedOwned, MenuWindowHandle = owner.WindowHandle });
        if (!observedOwned || (!focusedMenuOwned && item.Properties.ProcessId.Value != owner.Pid)) throw new InvalidOperationException("Focused menu or exact observed owned control must remain within the bound visible popup.");
    }
    private static Rectangle ParameterSubmenuRectangle()
    {
        IntPtr submenu = new(owner.ParameterSubmenuWindowHandle);
        if (!IsWindowVisible(submenu) || !IsWindowEnabled(submenu) || !GetWindowRect(submenu, out var r) || r.Right <= r.Left || r.Bottom <= r.Top)
            throw new InvalidOperationException("Actual visible enabled nested parameter native popup required.");
        return Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
    }
    private static void VerifyParameterSubmenu()
    {
        Observe(true);
        if (!ParameterInput && !PageChoiceInput && request.Command is not ("inspect-child" or "inspect-page-choices") || !PopupChild || parameterSubmenuRoot is null || parameterSubmenuRoot.Properties.ProcessId.Value != owner.Pid)
            throw new InvalidOperationException("Nested parameter popup only permits inspection or fixed local parameter input.");
        var opener = ParameterOpener();
        if (!opener.Patterns.ExpandCollapse.IsSupported || opener.Patterns.ExpandCollapse.Pattern.ExpandCollapseState.Value.ToString() != "Expanded")
            throw new InvalidOperationException("Known source parameter opener must actually be expanded.");
        var bounds = ParameterSubmenuRectangle();
        foreach (var expected in new[] { ("Output.Name", "Edit"), ("Output.PageMode", "ComboBox"), ("Output.Pages", "Edit"), ("Output.ApplySelectedImages", "Button"), ("Output.ApplyAllImages", "Button") })
        {
            // All lookup is inside this exact already-bound native submenu HWND; no UIA desktop search.
            var matches = parameterSubmenuRoot.FindAllDescendants(cf => cf.ByAutomationId(expected.Item1));
            if (matches.Length != 1 || matches[0].Properties.ProcessId.Value != owner.Pid || matches[0].ControlType.ToString() != expected.Item2)
                throw new InvalidOperationException("Exact source parameter-control signature unavailable in bound submenu; no inferred root ID.");
            var r = matches[0].BoundingRectangle;
            if (matches[0].IsOffscreen || r.Width <= 0 || r.Height <= 0 || !bounds.Contains(r)) throw new InvalidOperationException("Source parameter control must be visibly contained in the bound native submenu.");
        }
    }
    private static void SnapshotParameterSubmenu(string phase)
    {
        VerifyParameterSubmenu();
        var bounds = ParameterSubmenuRectangle();
        if (bounds != parameterSubmenuBounds) throw new InvalidOperationException("Nested parameter popup bounds changed.");
        var nodes = parameterSubmenuRoot!.FindAllDescendants();
        if (nodes.Length > 400) throw new InvalidOperationException("Nested parameter tree budget exceeded.");
        Write(phase + ".json", new { SchemaVersion = 1, owner.Pid, WindowHandle = owner.ParameterSubmenuWindowHandle, owner.ParentWindowHandle,
            ParentMenuWindowHandle = owner.WindowHandle, BoundMenuAutomationId = owner.ExpectedRootAutomationId, SourceOpenerAutomationId = "Output.ImageParameters",
            ActualRoot = Fact(parameterSubmenuRoot), Nodes = nodes.Select(Fact).ToArray(), WindowBoundsPx = bounds, ReadOnly = !ParameterInput, NoValuesOrCommandsChanged = !ParameterInput, ObservedUtc = DateTime.UtcNow });
        VerifyParameterSubmenu();
        using var capture = FlaUI.Core.Capturing.Capture.Rectangle(bounds);
        VerifyParameterSubmenu();
        if (ParameterSubmenuRectangle() != bounds) throw new InvalidOperationException("Nested parameter popup changed during capture.");
        capture.ToFile(Path.Combine(output, phase + ".png"));
    }
    private static void Click(AutomationElement e, bool rightButton = false)
    {
        Observe(true);
        var r = e.BoundingRectangle;
        var point = new POINT { X = (int)(r.Left + r.Width / 2), Y = (int)(r.Top + r.Height / 2) };
        var clickBounds = ToolbarOverflowInput ? toolbarOverflowBounds : PageChoiceInput ? pageChoiceBounds : ParameterInput ? parameterSubmenuBounds : originalBounds;
        if (r.Width <= 0 || r.Height <= 0 || !clickBounds.Contains(point.X, point.Y)) throw new InvalidOperationException("Click must be inside owned window/control bounds.");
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
        Send([Mouse(0, 0, rightButton ? 0x8u : 0x2u), Mouse(0, 0, rightButton ? 0x10u : 0x4u)], rightButton ? "mouse-right-click" : "mouse-click", () => ValidateClickTarget(true));
    }
    private static void CheckPoint(POINT point, AutomationElement expected)
    {
        Observe(true);
        if (ToolbarOverflowInput) VerifyToolbarOverflowSignature();
        if (request.Command == "layout-toolbar-overflow-open") VerifyLayoutOverflowButton(expected);
        if (ArchiveChooserInput) VerifyArchiveChooserSignature();
        if (ApplyInput) VerifyApplySignature();
        if (request.Command == "apply-confirm") VerifyApplyColorOnlyMask();
        if (ParameterInput || PageChoiceInput) ValidateParameterContext();
        if (PageChoiceInput) VerifyPageChoicePopup();
        var pointRoot = ToolbarOverflowInput ? new IntPtr(owner.ToolbarOverflowWindowHandle) : PageChoiceInput ? new IntPtr(owner.ChoicePopupWindowHandle) : ParameterInput ? new IntPtr(owner.ParameterSubmenuWindowHandle) : Hwnd;
        var hit = WindowFromPoint(point); GetWindowThreadProcessId(hit, out uint pid);
        if (pid != owner.Pid || hit != pointRoot && !IsChild(pointRoot, hit)) throw new InvalidOperationException("Physical point is obscured or outside root-owned child HWND.");
        var pointElement = automation.FromPoint(new Point(point.X, point.Y));
        // This WPF popup's ControlView parent walk can skip the ListBoxItem peer.
        // Accept only equality with its one freshly enumerated, source-verified Text child.
        bool exactChoiceTextHit = PageChoiceInput && pointElement.Properties.ProcessId.ValueOrDefault == owner.Pid
            && VerifyPageChoicePopup().Any(item => item.Equals(expected))
            && expected.FindAllDescendants(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.Text)) is { Length: 1 } choiceText
            && choiceText[0].Equals(pointElement);
        if (!Within(pointElement, expected) && !exactChoiceTextHit)
        {
            Write("owned-point-mismatch.json", new { ReadOnly = true, InputAuthorized = false,
                owner.Pid, NativePointWindow = hit.ToInt64(), PointX = point.X, PointY = point.Y,
                Expected = Fact(expected), ActualOwnedHit = pointElement.Properties.ProcessId.ValueOrDefault == owner.Pid ? Fact(pointElement) : null });
            throw new InvalidOperationException("Physical hit does not resolve to the exact allowed control or its descendant.");
        }
    }
    private static void RequireFocus()
    {
        Observe(true); var f = automation.FocusedElement();
        if (ToolbarZoomDropdownInput) { RequireToolbarZoomDropdownFocus(f); return; }
        if (ToolbarOverflowInput) { RequireToolbarOverflowFocus(f); return; }
        if (ParameterInput || PageChoiceInput)
        {
            ValidateParameterContext();
            if (PageChoiceInput) VerifyPageChoicePopup();
            if (f is null || !(PageChoiceInput && Within(f, pageChoiceRoot!)) && !Within(f, parameterSubmenuRoot!) && !Within(f, parentRoot!) && !WithinRoot(f)) throw new InvalidOperationException("Parameter focus must remain within the exact bound choice/submenu/menu/ready parent.");
            return;
        }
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
        string Executable, string ReadyFile, string ExpectedRootAutomationId, string Scenario, Allowed[] AllowedControls, long ParentWindowHandle = 0, long ParameterSubmenuWindowHandle = 0, long ChoicePopupWindowHandle = 0, long ToolbarOverflowWindowHandle = 0, long ToolbarZoomDropdownWindowHandle = 0);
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
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr window, uint command);
    [DllImport("user32.dll")] private static extern IntPtr GetLastActivePopup(IntPtr window);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(POINT point);
    [DllImport("user32.dll")] private static extern bool IsChild(IntPtr parent, IntPtr child);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
}
