using System.Drawing;
using System.Text.Json;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;

internal static partial class Program
{
    private static AutomationElement? toolbarOverflowRoot;
    private static Rectangle toolbarOverflowBounds;
    private static VerifiedToolbarTooltip[] verifiedToolbarTooltips = [];
    private sealed record VerifiedToolbarTooltip(long NativeWindowHandle, long NativeOwner, int Pid, string Caption,
        string SourceControlId, string WrapperRuntimeId, string ToolTipRuntimeId, string TextRuntimeId,
        object WrapperFacts, object ToolTipFacts, object TextFacts);
    private static bool ToolbarOverflowInput => request.Command is "toolbar-overflow-focus-zoom" or "toolbar-overflow-zoom100"
        or "toolbar-overflow-tab" or "toolbar-overflow-shifttab" or "toolbar-overflow-expand-zoom";
    private static bool ToolbarOverflowRoute => ToolbarOverflowInput || request.Command == "inspect-toolbar-overflow" || ToolbarZoomDropdownRoute;
    private static readonly (string Id, string Name, ControlType Type)[] ToolbarControls =
    [
        ("Editor.ZoomMode", "Масштаб просмотра", ControlType.ComboBox),
        ("Editor.ZoomIn", "Увеличить", ControlType.Button),
        ("Editor.ZoomOut", "Уменьшить", ControlType.Button),
        ("Editor.RotateLeft", "Повернуть влево", ControlType.Button),
        ("Editor.RotateRight", "Повернуть вправо", ControlType.Button),
        ("Editor.Fragment", "Выделить фрагмент", ControlType.Button)
    ];

    private static void ValidateToolbarOverflowRequest()
    {
        if (owner.ToolbarOverflowWindowHandle != 0 && !ToolbarOverflowRoute)
            throw new InvalidOperationException("Extra toolbar-overflow HWND is rejected by every generic/other command.");
        if (!ToolbarOverflowRoute) return;
        if (owner.ToolbarOverflowWindowHandle == 0 || owner.ToolbarOverflowWindowHandle == owner.WindowHandle || owner.Scenario != "Output"
            || owner.ExpectedRootAutomationId != "ArchiveOutput.Window" || ChildMode || owner.ParameterSubmenuWindowHandle != 0
            || owner.ChoicePopupWindowHandle != 0 || request.Key.Length != 0)
            throw new InvalidOperationException("Dedicated toolbar overflow needs its distinct exact native HWND and ready Disk parent only.");
        if (!ToolbarOverflowInput)
        {
            if (request.AutomationId.Length != 0 || request.Role.Length != 0) throw new InvalidOperationException("Read-only toolbar inspection takes no selector/key.");
            return;
        }
        if (request.Role != "output-toolbar-overflow") throw new InvalidOperationException("Fixed toolbar-overflow input role required.");
        bool tab = request.Command is "toolbar-overflow-tab" or "toolbar-overflow-shifttab";
        if (tab ? !ToolbarControls.Any(item => item.Id == request.AutomationId) && request.AutomationId != "PART_EditableTextBox"
                : request.AutomationId != "Editor.ZoomMode")
            throw new InvalidOperationException("Only exact source popup focus anchors or the fixed zoom combo are allowed.");
    }

    private static void VerifyToolbarOverflowFixture(JsonElement ready)
    {
        VerifyLayoutFixture(ready);
        if (ready.GetProperty("OutputFixture").GetProperty("State").GetString() != "Multiple")
            throw new InvalidOperationException("First toolbar-overflow scope is exactly the two-row Multiple Native Disk fixture.");
    }

    private static Rectangle ObserveToolbarOverflowNative(bool stable)
    {
        var popup = new IntPtr(owner.ToolbarOverflowWindowHandle);
        GetWindowThreadProcessId(popup, out uint pid);
        if (pid != owner.Pid || !IsWindow(popup) || !IsWindowVisible(popup) || !IsWindowEnabled(popup)
            || GetWindow(popup, 4) != Hwnd || GetForegroundWindow() != Hwnd || !IsWindowVisible(Hwnd) || !IsWindowEnabled(Hwnd)
            || !GetWindowRect(popup, out var rectangle) || rectangle.Right <= rectangle.Left || rectangle.Bottom <= rectangle.Top)
            throw new InvalidOperationException("Exact visible enabled popup must directly GW_OWNER to ready parent; parent must remain foreground.");
        var bounds = Rectangle.FromLTRB(rectangle.Left, rectangle.Top, rectangle.Right, rectangle.Bottom);
        if (stable && bounds != toolbarOverflowBounds) throw new InvalidOperationException("Bound native toolbar-overflow rectangle changed.");
        return bounds;
    }

    private static AutomationElement ToolbarSourceOpener()
    {
        var bars = root.FindAllDescendants(cf => cf.ByAutomationId("Editor.ViewToolbar"));
        if (bars.Length != 1 || bars[0].ClassName != "ToolBar" || bars[0].ControlType != ControlType.ToolBar || !WithinRoot(bars[0]))
            throw new InvalidOperationException("Actual ready-parent source view toolbar required.");
        var openers = bars[0].FindAllDescendants(cf => cf.ByAutomationId("OverflowButton"));
        if (openers.Length != 1 || openers[0].ClassName != "Button" || openers[0].ControlType != ControlType.Button
            || !Within(openers[0], bars[0]) || !openers[0].IsEnabled || openers[0].IsOffscreen
            || !openers[0].Patterns.Toggle.IsSupported || openers[0].Patterns.Toggle.Pattern.ToggleState.Value.ToString() != "On")
            throw new InvalidOperationException("Exact source parent overflow opener must support Toggle and remain On.");
        return openers[0];
    }

    private static AutomationElement[] VerifyToolbarOverflowSignature() => VerifyToolbarBoundSignature(false);
    private static AutomationElement[] VerifyExpandedToolbarForZoomDropdown() => VerifyToolbarBoundSignature(true);

    private static AutomationElement[] VerifyToolbarBoundSignature(bool expandedDropdown)
    {
        if (expandedDropdown && !ToolbarZoomDropdownRoute) throw new InvalidOperationException("Expanded toolbar proof belongs only to the dedicated bound dropdown route.");
        VerifyOutputBinding(); ObserveToolbarOverflowNative(true);
        var popup = toolbarOverflowRoot ?? throw new InvalidOperationException("Native overflow UIA root not bound.");
        if (popup.Properties.ProcessId.Value != owner.Pid || popup.ClassName != "Popup" || popup.ControlType != ControlType.Window
            || popup.AutomationId.Length != 0 || popup.Name.Length != 0 || popup.IsOffscreen || !popup.IsEnabled || popup.BoundingRectangle != toolbarOverflowBounds)
            throw new InvalidOperationException("Exact FromHandle Popup/Window UIA root and native rectangle required; no logical-parent fallback.");
        var dropdownExclusions = expandedDropdown ? BoundToolbarZoomDropdownRuntimeIds() : new HashSet<string>(StringComparer.Ordinal);
        ToolbarSourceOpener();
        var directChildren = popup.FindAllChildren();
        var tooltips = new List<VerifiedToolbarTooltip>();
        foreach (var extra in directChildren.Where(child => !ToolbarControls.Any(item => item.Id == child.AutomationId) && !dropdownExclusions.Contains(LayoutRuntimeId(child))))
        {
            var verified = VerifyNoninteractiveToolbarTooltip(extra, directChildren);
            if (verified is not null) tooltips.Add(verified);
        }
        if (tooltips.Count > 1) throw new InvalidOperationException("Only the single proven source tooltip decorator is in this observed scope.");
        var excludedRuntimeIds = tooltips.SelectMany(tip => new[] { tip.WrapperRuntimeId, tip.ToolTipRuntimeId, tip.TextRuntimeId }).ToHashSet(StringComparer.Ordinal);
        excludedRuntimeIds.UnionWith(dropdownExclusions);
        var children = directChildren.Where(child => !excludedRuntimeIds.Contains(LayoutRuntimeId(child))).ToArray();
        if (children.Length != ToolbarControls.Length)
        {
            foreach (var child in children.Where(child => child.Properties.ProcessId.ValueOrDefault == owner.Pid))
            {
                var native = new IntPtr(child.Properties.NativeWindowHandle.ValueOrDefault);
                GetWindowThreadProcessId(native, out uint nativePid);
                if (native == IntPtr.Zero || nativePid != owner.Pid
                    || GetWindow(native, 4) != new IntPtr(owner.ToolbarOverflowWindowHandle) && GetWindow(native, 4) != Hwnd) continue;
                var nativeRoot = automation.FromHandle(native);
                if (nativeRoot.Properties.ProcessId.Value != owner.Pid) continue;
                Write("toolbar-extra-popup-" + native.ToInt64() + ".json", new { ReadOnly = true, InputAuthorized = false,
                    owner.Pid, Hwnd = native.ToInt64(), Owner = GetWindow(native, 4).ToInt64(),
                    Root = Fact(nativeRoot), Nodes = nativeRoot.FindAllDescendants().Take(32)
                        .Where(node => node.Properties.ProcessId.ValueOrDefault == owner.Pid).Select(Fact).ToArray() });
            }
            Write("toolbar-signature-mismatch.json", new { ReadOnly = true, InputAuthorized = false,
                owner.Pid, owner.ToolbarOverflowWindowHandle, ActualDirectCount = children.Length,
                OwnedDirectChildren = children.Where(child => child.Properties.ProcessId.ValueOrDefault == owner.Pid).Take(32).Select(Fact).ToArray() });
            throw new InvalidOperationException("Exactly six observed source controls must be direct popup children.");
        }
        foreach (var expected in ToolbarControls)
        {
            var matches = children.Where(child => child.AutomationId == expected.Id).ToArray();
            string sourceClass = expected.Type == ControlType.ComboBox ? "ComboBox" : "Button";
            if (matches.Length != 1 || matches[0].Name != expected.Name || matches[0].ControlType != expected.Type || matches[0].ClassName != sourceClass
                || matches[0].Properties.ProcessId.Value != owner.Pid || !Within(matches[0], popup) || matches[0].IsOffscreen
                || !toolbarOverflowBounds.Contains(matches[0].BoundingRectangle))
                throw new InvalidOperationException("Exact six-control source popup signature is missing/changed.");
        }
        var combo = children.Single(child => child.AutomationId == "Editor.ZoomMode");
        if (!combo.Patterns.ExpandCollapse.IsSupported || combo.Patterns.ExpandCollapse.Pattern.ExpandCollapseState.Value.ToString() != (expandedDropdown ? "Expanded" : "Collapsed"))
            throw new InvalidOperationException("An expanded/unsettled zoom dropdown needs separate native evidence and authority; this binding is toolbar-only.");
        var expandedNodes = expandedDropdown ? ExpandedToolbarNodesWithoutUnboundPopupTraversal(popup, excludedRuntimeIds) : null;
        var edits = expandedDropdown ? expandedNodes!.Where(element => element.ControlType == ControlType.Edit && Within(element, combo)).ToArray()
            : combo.FindAllDescendants(cf => cf.ByControlType(ControlType.Edit));
        if (edits.Length != 1 || edits[0].AutomationId != "PART_EditableTextBox" || edits[0].ClassName != "TextBox"
            || edits[0].Name != "Масштаб просмотра" || !Within(edits[0], combo) || edits[0].IsOffscreen
            || !toolbarOverflowBounds.Contains(edits[0].BoundingRectangle))
            throw new InvalidOperationException("One actual source zoom editable text box must remain within this popup.");
        var rawDescendants = expandedNodes ?? popup.FindAllDescendants();
        if (rawDescendants.Length > 64 || !expandedDropdown && excludedRuntimeIds.Any(id => rawDescendants.Count(element => LayoutRuntimeId(element) == id) != 1))
            throw new InvalidOperationException("Source tooltip runtime nodes changed during bounded verification.");
        var descendants = rawDescendants.Where(element => !excludedRuntimeIds.Contains(LayoutRuntimeId(element))).ToArray();
        bool SourceIcon(AutomationElement element) => element.ControlType == ControlType.Image && element.ClassName == "Image"
            && element.Name == "Иконка команды" && ToolbarControls.Any(item => item.Type == ControlType.Button
                && element.AutomationId == "Icon." + item.Id && Within(element, children.Single(child => child.AutomationId == item.Id)));
        if (descendants.Length > 64 || descendants.Any(element => !ToolbarControls.Any(item => item.Id == element.AutomationId)
            && !element.Equals(edits[0]) && !SourceIcon(element)))
            throw new InvalidOperationException("Unexpected controls/dropdown descendants are outside the exact six-control popup scope.");
        verifiedToolbarTooltips = tooltips.ToArray();
        return descendants;
    }

    private static VerifiedToolbarTooltip? VerifyNoninteractiveToolbarTooltip(AutomationElement candidate, AutomationElement[] directChildren)
    {
        if (candidate.Properties.ProcessId.ValueOrDefault != owner.Pid || candidate.ControlType != ControlType.Window
            || candidate.ClassName != "Popup" || candidate.AutomationId.Length != 0 || candidate.Name.Length != 0) return null;
        long handle = candidate.Properties.NativeWindowHandle.ValueOrDefault;
        if (handle <= 0 || handle == owner.ToolbarOverflowWindowHandle || handle == owner.WindowHandle) return null;
        var native = new IntPtr(handle); GetWindowThreadProcessId(native, out uint pid);
        if (pid != owner.Pid || !IsWindow(native) || !IsWindowVisible(native) || !IsWindowEnabled(native)
            || GetWindow(native, 4) != new IntPtr(owner.ToolbarOverflowWindowHandle)) return null;
        var nativeRoot = automation.FromHandle(native);
        if (nativeRoot.Properties.ProcessId.Value != owner.Pid || nativeRoot.ControlType != ControlType.Window || nativeRoot.ClassName != "Popup"
            || nativeRoot.AutomationId.Length != 0 || nativeRoot.Name.Length != 0 || nativeRoot.IsOffscreen
            || nativeRoot.Properties.HasKeyboardFocus.Value || LayoutRuntimeId(nativeRoot) != LayoutRuntimeId(candidate)
            || HasTooltipInteractivePattern(nativeRoot)) return null;
        var nodes = nativeRoot.FindAllDescendants().Take(3).ToArray();
        if (nodes.Length != 2) return null;
        var tips = nodes.Where(node => node.ControlType == ControlType.ToolTip && node.ClassName == "ToolTip").ToArray();
        var texts = nodes.Where(node => node.ControlType == ControlType.Text && node.ClassName == "TextBlock").ToArray();
        if (tips.Length != 1 || texts.Length != 1 || tips[0].Name != texts[0].Name) return null;
        string caption = tips[0].Name;
        var sources = ToolbarControls.Where(item => item.Name == caption).ToArray();
        if (sources.Length != 1 || directChildren.Count(child => child.AutomationId == sources[0].Id
            && child.Name == caption && child.ControlType == sources[0].Type) != 1) return null;
        if (nodes.Any(node => node.Properties.ProcessId.Value != owner.Pid || node.AutomationId.Length != 0 || node.IsOffscreen
            || node.Properties.IsKeyboardFocusable.Value || node.Properties.HasKeyboardFocus.Value || !Within(node, nativeRoot)
            || HasTooltipInteractivePattern(node)) || !Within(texts[0], tips[0])) return null;
        var focused = automation.FocusedElement();
        if (focused is not null && (focused.Equals(nativeRoot) || nodes.Any(node => node.Equals(focused)))) return null;
        GetWindowThreadProcessId(native, out uint finalPid);
        if (finalPid != owner.Pid || !IsWindowVisible(native) || GetWindow(native, 4) != new IntPtr(owner.ToolbarOverflowWindowHandle)) return null;
        // The HWND wrapper may report focusable, as in the measured source popup.
        // Its actual ToolTip/Text nodes must be nonfocusable and every node unfocused/noninteractive.
        return new VerifiedToolbarTooltip(handle, owner.ToolbarOverflowWindowHandle, owner.Pid, caption, sources[0].Id,
            LayoutRuntimeId(nativeRoot), LayoutRuntimeId(tips[0]), LayoutRuntimeId(texts[0]), Fact(nativeRoot), Fact(tips[0]), Fact(texts[0]));
    }

    private static bool HasTooltipInteractivePattern(AutomationElement element) => element.Patterns.Invoke.IsSupported
        || element.Patterns.Value.IsSupported || element.Patterns.RangeValue.IsSupported || element.Patterns.SelectionItem.IsSupported
        || element.Patterns.Selection.IsSupported || element.Patterns.ExpandCollapse.IsSupported || element.Patterns.Toggle.IsSupported
        || element.Patterns.Scroll.IsSupported || element.Patterns.ScrollItem.IsSupported || element.Patterns.Transform.IsSupported
        || element.Patterns.Window.IsSupported || element.Patterns.Dock.IsSupported;

    private static JsonElement ToolbarObservation()
    {
        var allowed = owner.AllowedControls.SingleOrDefault(item => item.Role == "output-toolbar-overflow" && item.AutomationId == request.AutomationId)
            ?? throw new InvalidOperationException("Exact observed toolbar popup selector absent from allowlist.");
        var observed = Read<JsonElement>(QaPath(allowed.ObservationFile));
        var age = DateTime.UtcNow - observed.GetProperty("ObservedUtc").GetDateTime().ToUniversalTime();
        if (age < TimeSpan.Zero || age > TimeSpan.FromSeconds(60) || observed.GetProperty("Pid").GetInt32() != owner.Pid
            || observed.GetProperty("WindowHandle").GetInt64() != owner.ToolbarOverflowWindowHandle
            || observed.GetProperty("ReadyParentWindowHandle").GetInt64() != owner.WindowHandle
            || observed.GetProperty("Root").GetProperty("RuntimeId").GetString() != LayoutRuntimeId(toolbarOverflowRoot!))
            throw new InvalidOperationException("Fresh60s observation must bind this exact native popup and ready parent.");
        var opener = ToolbarSourceOpener();
        if (observed.GetProperty("SourceOpener").GetProperty("RuntimeId").GetString() != LayoutRuntimeId(opener)
            || observed.GetProperty("SourceOpener").GetProperty("ToggleState").GetString() != "On")
            throw new InvalidOperationException("Fresh source opener identity and On state required.");
        return observed;
    }

    private static void RequireToolbarObservedNode(AutomationElement element, JsonElement observed)
    {
        string id = LayoutRuntimeId(element);
        var nodes = observed.GetProperty("Nodes").EnumerateArray().Where(node => node.GetProperty("RuntimeId").GetString() == id).ToArray();
        if (nodes.Length != 1 || nodes[0].GetProperty("AutomationId").GetString() != element.AutomationId
            || nodes[0].GetProperty("Name").GetString() != element.Name || nodes[0].GetProperty("ControlType").GetString() != element.ControlType.ToString()
            || nodes[0].GetProperty("ClassName").GetString() != element.ClassName || !Within(element, toolbarOverflowRoot!)
            || !element.IsEnabled || element.IsOffscreen)
            throw new InvalidOperationException("Exact unique fresh source popup runtime/type/class/name and enabled visible control required.");
    }

    private static AutomationElement ResolveToolbarAllowed()
    {
        var nodes = VerifyToolbarOverflowSignature(); var observed = ToolbarObservation();
        var allowed = owner.AllowedControls.Single(item => item.Role == "output-toolbar-overflow" && item.AutomationId == request.AutomationId);
        var matches = nodes.Where(element => element.AutomationId == request.AutomationId).ToArray();
        if (matches.Length != 1 || matches[0].ControlType.ToString() != allowed.ControlType || matches[0].Name != allowed.Name)
            throw new InvalidOperationException("Exact live popup allowlist match required.");
        RequireToolbarObservedNode(matches[0], observed); return matches[0];
    }

    private static void RequireToolbarOverflowFocus(AutomationElement? focused)
    {
        VerifyToolbarOverflowSignature();
        if (focused is null || focused.Properties.ProcessId.Value != owner.Pid) throw new InvalidOperationException("Foreign/missing focus prevents toolbar overflow input.");
        bool known = ToolbarControls.Any(item => item.Id == focused.AutomationId)
            || focused.AutomationId == "PART_EditableTextBox";
        if (known && Within(focused, toolbarOverflowRoot!)) return;
        if (focused.Equals(ToolbarSourceOpener())) return; // Only the actual opener may retain parent focus before a fixed focus command.
        if (request.Command == "toolbar-overflow-focus-zoom" && focused.Equals(root))
        {
            var observed = ToolbarObservation();
            if (observed.GetProperty("ParentFocus").ValueKind == JsonValueKind.Object
                && observed.GetProperty("ParentFocus").GetProperty("RuntimeId").GetString() == LayoutRuntimeId(root))
                return; // Source popup may open with its ready Window retaining focus; only the guarded editable click acquires it.
        }
        throw new InvalidOperationException("Focus must remain on a known bound popup control or its exact source opener.");
    }

    private static void SnapshotToolbarOverflow(string phase)
    {
        Observe(true); var nodes = VerifyToolbarOverflowSignature(); var focused = automation.FocusedElement();
        Write(phase + ".json", new { SchemaVersion = 1, Status = "READ_ONLY_EXACT_NATIVE_TOOLBAR_OVERFLOW", owner.Pid,
            WindowHandle = owner.ToolbarOverflowWindowHandle, ReadyParentWindowHandle = owner.WindowHandle, ObservedUtc = DateTime.UtcNow,
            Root = Fact(toolbarOverflowRoot!), SourceOpener = Fact(ToolbarSourceOpener()),
            Focus = focused is not null && Within(focused, toolbarOverflowRoot!) ? Fact(focused) : null,
            ParentFocus = focused is not null && WithinRoot(focused) ? Fact(focused) : null,
            Nodes = nodes.Select(Fact).ToArray(), WindowBoundsPx = toolbarOverflowBounds, NoLogicalPopupFallback = true,
            VerifiedTooltips = verifiedToolbarTooltips, TooltipInputAuthorized = false });
        Observe(true); VerifyToolbarOverflowSignature();
        using var capture = FlaUI.Core.Capturing.Capture.Rectangle(toolbarOverflowBounds);
        Observe(true); VerifyToolbarOverflowSignature(); capture.ToFile(Path.Combine(output, phase + ".png"));
    }

    private static void ToolbarPoint(AutomationElement element)
    {
        var bounds = element.BoundingRectangle;
        if (bounds.Width <= 0 || bounds.Height <= 0 || !toolbarOverflowBounds.Contains(bounds)) throw new InvalidOperationException("Input control must fit the exact native popup.");
        CheckPoint(new POINT { X = bounds.Left + bounds.Width / 2, Y = bounds.Top + bounds.Height / 2 }, element);
    }

    private static void ToolbarOverflowAction()
    {
        ValidateToolbarOverflowRequest(); VerifyToolbarOverflowFixture(Read<JsonElement>(QaPath(owner.ReadyFile)));
        var selected = ResolveToolbarAllowed(); var observed = ToolbarObservation();
        Events.Add(new { Action = "FixedBoundNativeToolbarPopupIntent", request.Command, TargetBefore = Fact(selected), owner.ToolbarOverflowWindowHandle, NoDropdownAuthority = true });
        if (request.Command is "toolbar-overflow-tab" or "toolbar-overflow-shifttab")
        {
            var focused = automation.FocusedElement();
            if (focused is null || !Within(focused, selected) || observed.GetProperty("Focus").ValueKind != JsonValueKind.Object
                || observed.GetProperty("Focus").GetProperty("RuntimeId").GetString() != LayoutRuntimeId(focused))
                throw new InvalidOperationException("One Tab chord requires this exact observed known popup focus; no refocus.");
            RequireToolbarObservedNode(focused, observed);
            void ValidateFocus() { if (!ResolveToolbarAllowed().Equals(selected)) throw new InvalidOperationException("Bound popup focus anchor changed."); RequireExactFocus(focused); ToolbarPoint(focused); }
            if (request.Command == "toolbar-overflow-tab") Send([Keyboard(9), Keyboard(9, true)], "toolbar-popup-single-tab", ValidateFocus);
            else Send([Keyboard(16), Keyboard(9), Keyboard(9, true), Keyboard(16, true)], "toolbar-popup-single-shifttab", ValidateFocus);
            return;
        }
        var edit = selected.FindAllDescendants(cf => cf.ByControlType(ControlType.Edit)).Single();
        RequireToolbarObservedNode(edit, observed);
        if (request.Command == "toolbar-overflow-expand-zoom")
        {
            var focused = automation.FocusedElement();
            if (focused is null || !Within(focused, selected) || observed.GetProperty("Focus").ValueKind != JsonValueKind.Object
                || observed.GetProperty("Focus").GetProperty("RuntimeId").GetString() != LayoutRuntimeId(focused))
                throw new InvalidOperationException("Expand requires fresh observed focus already in the exact source zoom combo.");
            void ValidateExpansion()
            {
                Observe(true); if (!ResolveToolbarAllowed().Equals(selected)) throw new InvalidOperationException("Source zoom combo changed.");
                RequireExactFocus(focused); ToolbarPoint(selected);
                if (!selected.Patterns.ExpandCollapse.IsSupported || selected.Patterns.ExpandCollapse.Pattern.ExpandCollapseState.Value.ToString() != "Collapsed")
                    throw new InvalidOperationException("Only supported collapsed source zoom ExpandCollapse may expand; no toggle/dropdown fallback.");
            }
            RequireClearInputState("toolbar-popup-expand-zoom", "BeforeRevalidation", []); ValidateExpansion();
            RequireClearInputState("toolbar-popup-expand-zoom", "ImmediatelyBeforeExpand", []);
            selected.Patterns.ExpandCollapse.Pattern.Expand();
            Events.Add(new { Action = "OnlySourceZoomExpandCollapseExpand", NoDropdownTraversal = true }); return;
        }
        Click(edit); RequireExactFocus(edit);
        if (request.Command == "toolbar-overflow-focus-zoom") return;
        void ValidateEdit() { if (!ResolveToolbarAllowed().Equals(selected)) throw new InvalidOperationException("Source zoom combo changed."); RequireExactFocus(edit); ToolbarPoint(edit); }
        Send([Keyboard(17), Keyboard(65), Keyboard(65, true), Keyboard(17, true)], "toolbar-popup-zoom-select-all", ValidateEdit);
        Send("100%".SelectMany(character => new[] { Unicode(character), Unicode(character, true) }).ToArray(), "toolbar-popup-fixed100", ValidateEdit);
        Send([Keyboard(13), Keyboard(13, true)], "toolbar-popup-zoom-single-enter", ValidateEdit);
    }

    private static void RecordAfterToolbarOverflowInput()
    {
        var foreground = GetForegroundWindow(); GetWindowThreadProcessId(foreground, out uint foregroundPid);
        var popup = new IntPtr(owner.ToolbarOverflowWindowHandle); GetWindowThreadProcessId(popup, out uint popupPid);
        Write("after-dispatch.json", new { owner.Pid, ReadyParentWindowHandle = owner.WindowHandle, owner.ToolbarOverflowWindowHandle,
            ForegroundHwnd = foreground.ToInt64(), ForegroundPid = foregroundPid, ForegroundIsReadyParent = foreground == Hwnd,
            BoundPopupStillExists = IsWindow(popup), BoundPopupPid = popupPid, BoundPopupVisible = IsWindowVisible(popup),
            NoAutomaticFollowupInput = true, NoPostTransitionUiaTraversal = true,
            NextStep = "Root rebinds/inspects only the actual proven native popup; any new zoom dropdown requires separate evidence/review, not this authority.", ObservedUtc = DateTime.UtcNow });
    }
}
