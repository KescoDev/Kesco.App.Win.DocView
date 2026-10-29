using System.Drawing;
using System.Text.Json;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;

internal static partial class Program
{
    private static AutomationElement? toolbarZoomDropdownRoot;
    private static Rectangle toolbarZoomDropdownBounds;
    private static HashSet<string> toolbarLogicalZoomAliasRuntimeIds = new(StringComparer.Ordinal);
    private static object[] toolbarLogicalZoomAliasFacts = [];
    private static bool ToolbarZoomDropdownInput => request.Command == "toolbar-zoom-dropdown-enter100";
    private static bool ToolbarZoomDropdownRoute => ToolbarZoomDropdownInput || request.Command == "inspect-toolbar-zoom-dropdown";
    private static readonly string[] ToolbarZoomChoices = ["По ширине", "По высоте", "Вся страница", "Физический размер", "10%", "25%", "33%", "50%", "75%", "100%", "200%", "500%"];
    private sealed record ToolbarZoomScene(AutomationElement[] Items, AutomationElement[] ToolbarNodes, AutomationElement Combo, AutomationElement Edit);

    private static void ValidateToolbarZoomDropdownRequest()
    {
        if (owner.ToolbarZoomDropdownWindowHandle != 0 && !ToolbarZoomDropdownRoute)
            throw new InvalidOperationException("Extra zoom-dropdown HWND is forbidden for generic and old toolbar commands.");
        if (!ToolbarZoomDropdownRoute) return;
        if (owner.ToolbarZoomDropdownWindowHandle == 0 || owner.ToolbarOverflowWindowHandle == 0
            || owner.ToolbarZoomDropdownWindowHandle == owner.ToolbarOverflowWindowHandle || owner.ToolbarZoomDropdownWindowHandle == owner.WindowHandle
            || owner.Scenario != "Output" || owner.ExpectedRootAutomationId != "ArchiveOutput.Window" || ChildMode
            || owner.ParameterSubmenuWindowHandle != 0 || owner.ChoicePopupWindowHandle != 0
            || request.AutomationId.Length != 0 || request.Role.Length != 0 || request.Key.Length != 0)
            throw new InvalidOperationException("Dedicated three-handle zoom scope takes no selector/key/value or parameter/menu binding.");
    }

    private static Rectangle ObserveToolbarZoomDropdownNative(bool stable)
    {
        ObserveToolbarOverflowNative(stable);
        var dropdown = new IntPtr(owner.ToolbarZoomDropdownWindowHandle);
        GetWindowThreadProcessId(dropdown, out uint pid);
        if (pid != owner.Pid || !IsWindow(dropdown) || !IsWindowVisible(dropdown) || !IsWindowEnabled(dropdown)
            || GetWindow(dropdown, 4) != new IntPtr(owner.ToolbarOverflowWindowHandle) || GetForegroundWindow() != Hwnd
            || !GetWindowRect(dropdown, out var rect) || rect.Right <= rect.Left || rect.Bottom <= rect.Top)
            throw new InvalidOperationException("Exact native dropdown must directly own-chain to bound toolbar and ready foreground parent.");
        var bounds = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
        if (stable && bounds != toolbarZoomDropdownBounds) throw new InvalidOperationException("Bound zoom dropdown rectangle changed.");
        return bounds;
    }

    private static AutomationElement[] ToolbarZoomDropdownItems()
    {
        ObserveToolbarZoomDropdownNative(true);
        var dropdown = toolbarZoomDropdownRoot ?? throw new InvalidOperationException("Exact FromHandle zoom dropdown not bound.");
        if (dropdown.Properties.ProcessId.Value != owner.Pid || dropdown.ClassName != "Popup" || dropdown.ControlType != ControlType.Window
            || dropdown.AutomationId.Length != 0 || dropdown.Name.Length != 0 || dropdown.IsOffscreen || !dropdown.IsEnabled
            || dropdown.BoundingRectangle != toolbarZoomDropdownBounds)
            throw new InvalidOperationException("Exact native Popup/Window zoom dropdown root required.");
        var items = dropdown.FindAllChildren();
        if (items.Length != ToolbarZoomChoices.Length) throw new InvalidOperationException("Exactly12 source zoom items required in declared order.");
        for (int index = 0; index < items.Length; index++)
        {
            var item = items[index];
            if (item.Properties.ProcessId.Value != owner.Pid || item.ControlType != ControlType.ListItem || item.ClassName != "ListBoxItem"
                || item.AutomationId.Length != 0 || item.Name != ToolbarZoomChoices[index] || item.IsEnabled != (index != 3))
                throw new InvalidOperationException("Source zoom choice order/name/type/disabled Physical item changed.");
            var text = item.FindAllChildren();
            if (text.Length != 1 || text[0].Properties.ProcessId.Value != owner.Pid || text[0].ControlType != ControlType.Text
                || text[0].ClassName != "TextBlock" || text[0].AutomationId.Length != 0 || text[0].Name != item.Name)
                throw new InvalidOperationException("One exact same-caption Text child is required per source zoom item.");
            // Hidden source rows are metadata only: no selection-pattern requirement or input.
        }
        var nodes = dropdown.FindAllDescendants();
        if (nodes.Length != 24 || nodes.Select(LayoutRuntimeId).Distinct().Count() != 24)
            throw new InvalidOperationException("Only the24 exact source item/text runtime nodes are admitted.");
        foreach (var item in items)
            if (nodes.Count(node => node.Equals(item)) != 1 || nodes.Count(node => node.Equals(item.FindAllChildren().Single())) != 1)
                throw new InvalidOperationException("Bound dropdown descendant identity changed.");
        var hundred = items[9];
        if (hundred.IsOffscreen || !hundred.IsEnabled || !toolbarZoomDropdownBounds.Contains(hundred.BoundingRectangle))
            throw new InvalidOperationException("Only visible enabled100% may be confirmed; no hidden selection fallback.");
        return items;
    }

    private static HashSet<string> BoundToolbarZoomDropdownRuntimeIds()
    {
        if (!ToolbarZoomDropdownRoute) throw new InvalidOperationException("Bound dropdown exclusion belongs only to its dedicated route.");
        var items = ToolbarZoomDropdownItems();
        var ids = new HashSet<string>(StringComparer.Ordinal) { LayoutRuntimeId(toolbarZoomDropdownRoot!) };
        foreach (var item in items) { ids.Add(LayoutRuntimeId(item)); ids.Add(LayoutRuntimeId(item.FindAllChildren().Single())); }
        if (ids.Count != 25) throw new InvalidOperationException("Exact bound dropdown runtime identities required.");
        return ids;
    }

    private static AutomationElement[] ExpandedToolbarNodesWithoutUnboundPopupTraversal(AutomationElement popup, HashSet<string> provenExclusions)
    {
        var sourceCombos = popup.FindAllChildren().Where(node => node.AutomationId == "Editor.ZoomMode").ToArray();
        if (sourceCombos.Length != 1 || sourceCombos[0].Properties.ProcessId.Value != owner.Pid
            || sourceCombos[0].ControlType != ControlType.ComboBox || sourceCombos[0].ClassName != "ComboBox"
            || sourceCombos[0].Name != "Масштаб просмотра" || !Within(sourceCombos[0], popup)
            || !sourceCombos[0].Patterns.ExpandCollapse.IsSupported || sourceCombos[0].Patterns.ExpandCollapse.Pattern.ExpandCollapseState.Value.ToString() != "Expanded"
            || !sourceCombos[0].Patterns.Value.IsSupported || sourceCombos[0].Patterns.Value.Pattern.Value.Value != "100%")
            throw new InvalidOperationException("Logical alias exclusion requires the exact actual expanded100% source zoom combo.");
        var sourceCombo = sourceCombos[0];
        var aliasIds = new HashSet<string>(StringComparer.Ordinal); var aliasFacts = new List<object>();
        var pending = new Queue<AutomationElement>(popup.FindAllChildren()); var nodes = new List<AutomationElement>();
        while (pending.Count != 0)
        {
            var node = pending.Dequeue(); string id = LayoutRuntimeId(node);
            if (provenExclusions.Contains(id)) continue; // Already proven from its exact separate native HWND; never walk via the parent logical tree.
            if (node.Properties.ProcessId.Value != owner.Pid || node.ControlType == ControlType.Window
                || !(ToolbarControls.Any(item => item.Id == node.AutomationId) || node.AutomationId == "PART_EditableTextBox" || node.ControlType == ControlType.Image))
            {
                Write("zoom-parent-unbound-node.json", new { ReadOnly = true, InputAuthorized = false,
                    owner.Pid, owner.ToolbarOverflowWindowHandle, owner.ToolbarZoomDropdownWindowHandle,
                    OwnedNode = node.Properties.ProcessId.ValueOrDefault == owner.Pid ? Fact(node) : null,
                    ProvenRuntimeIds = provenExclusions.ToArray() });
                throw new InvalidOperationException("Unbound popup/control encountered; no logical child traversal is authorized.");
            }
            nodes.Add(node);
            if (nodes.Count > 64) throw new InvalidOperationException("Bound expanded-toolbar observation budget exceeded.");
            var children = node.FindAllChildren();
            if (node.Equals(sourceCombo))
            {
                // WPF also publishes logical item proxies here, with different runtime
                // identities from the separately bound native dropdown. Metadata only.
                var aliases = children.Where(child => child.ControlType == ControlType.ListItem).ToArray();
                bool valid = aliases.Length <= ToolbarZoomChoices.Length; int previous = -1;
                var localIds = new HashSet<string>(StringComparer.Ordinal);
                foreach (var alias in aliases)
                {
                    int position = Array.IndexOf(ToolbarZoomChoices, alias.Name);
                    if (alias.Properties.ProcessId.Value != owner.Pid || alias.Properties.NativeWindowHandle.ValueOrDefault != 0
                        || alias.AutomationId.Length != 0 || alias.ClassName != "ListBoxItem" || position <= previous || position < 0
                        || !localIds.Add(LayoutRuntimeId(alias))) valid = false;
                    previous = position;
                }
                if (valid)
                {
                    foreach (var alias in aliases)
                    {
                        string runtime = LayoutRuntimeId(alias); aliasIds.Add(runtime);
                        aliasFacts.Add(new { RuntimeId = runtime, alias.Name, SourceChoiceIndex = Array.IndexOf(ToolbarZoomChoices, alias.Name),
                            NativeHandleEvidence = "UNSUPPORTED_OR_ZERO", Pid = owner.Pid, SourceComboRuntimeId = LayoutRuntimeId(sourceCombo),
                            HasKeyboardFocus = alias.Properties.HasKeyboardFocus.Value, MetadataOnly = true, InputAuthorized = false });
                    }
                    children = children.Where(child => !localIds.Contains(LayoutRuntimeId(child))).ToArray();
                }
                // Invalid proxies are not ignored: the original diagnostic/throw above
                // handles them before any child traversal on the next iteration.
            }
            foreach (var child in children) pending.Enqueue(child);
        }
        toolbarLogicalZoomAliasRuntimeIds = aliasIds; toolbarLogicalZoomAliasFacts = aliasFacts.ToArray();
        return nodes.ToArray();
    }

    private static ToolbarZoomScene VerifyToolbarZoomDropdownSignature()
    {
        VerifyToolbarOverflowFixture(Read<JsonElement>(QaPath(owner.ReadyFile)));
        var toolbarNodes = VerifyExpandedToolbarForZoomDropdown();
        var combo = toolbarNodes.Single(node => node.AutomationId == "Editor.ZoomMode");
        var edit = toolbarNodes.Single(node => node.AutomationId == "PART_EditableTextBox" && node.ControlType == ControlType.Edit);
        if (!combo.Patterns.Value.IsSupported || combo.Patterns.Value.Pattern.Value.Value != "100%"
            || !edit.Patterns.Value.IsSupported || edit.Patterns.Value.Pattern.Value.Value != "100%")
            throw new InvalidOperationException("Actual expanded source zoom combo/edit must already contain100%; no value setter is allowed.");
        return new ToolbarZoomScene(ToolbarZoomDropdownItems(), toolbarNodes, combo, edit);
    }

    private static AutomationElement? AllowedToolbarZoomFocus(AutomationElement? focused, ToolbarZoomScene scene)
    {
        if (focused is null || focused.Properties.ProcessId.Value != owner.Pid || !focused.IsEnabled || focused.IsOffscreen) return null;
        string runtime = LayoutRuntimeId(focused);
        if (toolbarLogicalZoomAliasRuntimeIds.Contains(runtime)) return null;
        if (focused.Equals(scene.Items[9]) && runtime == LayoutRuntimeId(scene.Items[9])) return focused;
        if (focused.Equals(scene.Edit) && runtime == LayoutRuntimeId(scene.Edit)
            && focused.Patterns.Value.IsSupported && focused.Patterns.Value.Pattern.Value.Value == "100%") return focused;
        return null;
    }

    private static void RequireToolbarZoomDropdownFocus(AutomationElement? focused)
    {
        if (AllowedToolbarZoomFocus(focused, VerifyToolbarZoomDropdownSignature()) is null)
            throw new InvalidOperationException("Only actual visible100% ListItem or the exact source toolbar Edit100% may receive Enter.");
    }

    private static void SnapshotToolbarZoomDropdown(string phase)
    {
        Observe(true); var scene = VerifyToolbarZoomDropdownSignature(); var focused = automation.FocusedElement();
        var actualFocus = AllowedToolbarZoomFocus(focused, scene);
        var nodes = scene.Items.SelectMany(item => new[] { item, item.FindAllChildren().Single() }).ToArray();
        Write(phase + ".json", new { SchemaVersion = 1, Status = "READ_ONLY_BOUND_ZOOM_DROPDOWN_100_ONLY", owner.Pid,
            WindowHandle = owner.ToolbarZoomDropdownWindowHandle, ReadyParentWindowHandle = owner.WindowHandle, owner.ToolbarOverflowWindowHandle,
            ObservedUtc = DateTime.UtcNow, Root = Fact(toolbarZoomDropdownRoot!), MainRoot = Fact(root), ToolbarRoot = Fact(toolbarOverflowRoot!),
            SourceOpener = Fact(ToolbarSourceOpener()), SourceZoomCombo = Fact(scene.Combo), SourceZoomEditable = Fact(scene.Edit),
            Focus = actualFocus is not null ? Fact(actualFocus) : null,
            FocusOrigin = actualFocus is null ? "NotAnApprovedEnterTarget" : actualFocus.Equals(scene.Edit) ? "BoundToolbarEdit100" : "VisibleDropdown100Item",
            Nodes = nodes.Select(Fact).ToArray(), VerifiedTooltips = verifiedToolbarTooltips, WindowBoundsPx = toolbarZoomDropdownBounds,
            ExcludedLogicalZoomAliases = toolbarLogicalZoomAliasFacts,
            ExcludedAliasFocus = focused is not null && focused.Properties.ProcessId.Value == owner.Pid
                && toolbarLogicalZoomAliasRuntimeIds.Contains(LayoutRuntimeId(focused)) ? Fact(focused) : null,
            NoInputToHiddenItems = true, NoSelectionPatternRequirement = true });
        Observe(true); VerifyToolbarZoomDropdownSignature();
        using var capture = FlaUI.Core.Capturing.Capture.Rectangle(toolbarZoomDropdownBounds);
        Observe(true); VerifyToolbarZoomDropdownSignature(); capture.ToFile(Path.Combine(output, phase + ".png"));
    }

    private static JsonElement ToolbarZoomDropdownObservation(ToolbarZoomScene scene)
    {
        if (owner.AllowedControls.Length != 1) throw new InvalidOperationException("One fixed proof-reference allowlist row required, not arbitrary selectors.");
        var proof = owner.AllowedControls[0];
        if (proof.Role != "toolbar-zoom-dropdown-proof" || proof.AutomationId != "Editor.ZoomMode" || proof.ControlType != "ComboBox" || proof.Name != "Масштаб просмотра")
            throw new InvalidOperationException("Only the fixed source zoom proof reference is accepted.");
        var observed = Read<JsonElement>(QaPath(proof.ObservationFile));
        var age = DateTime.UtcNow - observed.GetProperty("ObservedUtc").GetDateTime().ToUniversalTime();
        if (age < TimeSpan.Zero || age > TimeSpan.FromSeconds(60) || observed.GetProperty("Pid").GetInt32() != owner.Pid
            || observed.GetProperty("WindowHandle").GetInt64() != owner.ToolbarZoomDropdownWindowHandle
            || observed.GetProperty("ReadyParentWindowHandle").GetInt64() != owner.WindowHandle
            || observed.GetProperty("ToolbarOverflowWindowHandle").GetInt64() != owner.ToolbarOverflowWindowHandle
            || observed.GetProperty("Root").GetProperty("RuntimeId").GetString() != LayoutRuntimeId(toolbarZoomDropdownRoot!)
            || observed.GetProperty("MainRoot").GetProperty("RuntimeId").GetString() != LayoutRuntimeId(root)
            || observed.GetProperty("ToolbarRoot").GetProperty("RuntimeId").GetString() != LayoutRuntimeId(toolbarOverflowRoot!)
            || observed.GetProperty("SourceOpener").GetProperty("RuntimeId").GetString() != LayoutRuntimeId(ToolbarSourceOpener())
            || observed.GetProperty("SourceOpener").GetProperty("ToggleState").GetString() != "On"
            || observed.GetProperty("SourceZoomCombo").GetProperty("RuntimeId").GetString() != LayoutRuntimeId(scene.Combo)
            || observed.GetProperty("SourceZoomCombo").GetProperty("ExpandCollapseState").GetString() != "Expanded"
            || observed.GetProperty("SourceZoomCombo").GetProperty("Value").GetString() != "100%"
            || observed.GetProperty("SourceZoomEditable").GetProperty("RuntimeId").GetString() != LayoutRuntimeId(scene.Edit)
            || observed.GetProperty("SourceZoomEditable").GetProperty("Value").GetString() != "100%")
            throw new InvalidOperationException("Fresh60s three-native-root/source-zoom runtime proof required.");
        return observed;
    }

    private static void ToolbarZoomDropdownPoint(AutomationElement focused, ToolbarZoomScene scene)
    {
        bool inDropdown = focused.Equals(scene.Items[9]);
        var native = new IntPtr(inDropdown ? owner.ToolbarZoomDropdownWindowHandle : owner.ToolbarOverflowWindowHandle);
        var bounds = inDropdown ? toolbarZoomDropdownBounds : toolbarOverflowBounds;
        var rect = focused.BoundingRectangle; var point = new POINT { X = rect.Left + rect.Width / 2, Y = rect.Top + rect.Height / 2 };
        if (rect.Width <= 0 || rect.Height <= 0 || !bounds.Contains(rect)) throw new InvalidOperationException("Actual Enter focus target must fit its exact bound native popup.");
        var hit = WindowFromPoint(point); GetWindowThreadProcessId(hit, out uint pid);
        if (pid != owner.Pid || hit != native && !IsChild(native, hit)) throw new InvalidOperationException("Enter target point obscured/outside its exact bound native popup.");
        var actual = automation.FromPoint(new Point(point.X, point.Y));
        var text = inDropdown ? scene.Items[9].FindAllChildren().Single() : null;
        if (!Within(actual, focused) && !(inDropdown && text!.Equals(actual))) throw new InvalidOperationException("Actual point must resolve to exact focus target or its proven100% Text child.");
    }

    private static void ToolbarZoomDropdownAction()
    {
        ValidateToolbarZoomDropdownRequest(); var scene = VerifyToolbarZoomDropdownSignature();
        var observed = ToolbarZoomDropdownObservation(scene); var focus = AllowedToolbarZoomFocus(automation.FocusedElement(), scene);
        if (focus is null || observed.GetProperty("Focus").ValueKind != JsonValueKind.Object
            || observed.GetProperty("Focus").GetProperty("RuntimeId").GetString() != LayoutRuntimeId(focus))
            throw new InvalidOperationException("Actual allowed Enter focus must match fresh observation; no focus setter or hidden item selection.");
        Events.Add(new { Action = "OnlyConfirmAlreadyFocused100Percent", TargetBefore = Fact(focus), NoSelectionOrValueSetter = true });
        void Validate()
        {
            Observe(true); var current = VerifyToolbarZoomDropdownSignature(); ToolbarZoomDropdownObservation(current);
            if (AllowedToolbarZoomFocus(automation.FocusedElement(), current) is not { } live || !live.Equals(focus)) throw new InvalidOperationException("Actual100% Enter focus changed.");
            ToolbarZoomDropdownPoint(focus, current);
        }
        Send([Keyboard(13), Keyboard(13, true)], "toolbar-zoom-dropdown-one-enter100", Validate);
    }

    private static void RecordAfterToolbarZoomDropdownInput()
    {
        var foreground = GetForegroundWindow(); GetWindowThreadProcessId(foreground, out uint pid);
        var dropdown = new IntPtr(owner.ToolbarZoomDropdownWindowHandle);
        Write("after-dispatch.json", new { owner.Pid, ReadyParentWindowHandle = owner.WindowHandle, owner.ToolbarOverflowWindowHandle, owner.ToolbarZoomDropdownWindowHandle,
            ForegroundHwnd = foreground.ToInt64(), ForegroundPid = pid, ForegroundIsReadyParent = foreground == Hwnd,
            DropdownStillExists = IsWindow(dropdown), DropdownVisible = IsWindowVisible(dropdown), NoPostTransitionUiaTraversal = true, NoAutomaticFollowupInput = true,
            NextStep = "Root removes dropdown binding and separately inspects original toolbar for Collapsed/100%, hidden dropdown and actual native frame.", ObservedUtc = DateTime.UtcNow });
    }
}
