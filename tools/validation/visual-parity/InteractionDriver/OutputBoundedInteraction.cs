using System.Text.Json;
using System.Security.Cryptography;
using FlaUI.Core.AutomationElements;

internal static partial class Program
{
    private static bool ParameterInput => request.Command is "parameters-page-all" or "parameters-page-span" or "parameters-page-list"
        or "parameters-pages-span23" or "parameters-pages-list23" or "parameters-apply-selected" or "parameters-apply-all" or "parameters-expand-page-mode";
    private static bool PageChoiceInput => request.Command is "parameters-choose-all" or "parameters-choose-span" or "parameters-choose-list";
    private static bool ApplyInput => request.Command is "apply-color-on" or "apply-annotations-off" or "apply-stamps-off" or "apply-format-off"
        or "apply-confirm";

    private static void VerifyParametersFixture(JsonElement ready)
    {
        if (target.ProcessName != "FixtureHost" || ready.GetProperty("FixtureMode").GetString() != "DiskInitial"
            || ready.GetProperty("OutputFixture").GetProperty("State").GetString() != "MultipleApply"
            || ready.GetProperty("OutputFixture").GetProperty("IsSealed").GetBoolean()
            || ready.GetProperty("LocalFixture").GetProperty("ActualRows").GetInt32() != 2
            || ready.GetProperty("LocalFixture").GetProperty("PublishedCount").GetInt32() != 0
            || ready.GetProperty("LocalFixture").GetProperty("Rows").GetArrayLength() != 2
            || ready.GetProperty("LocalFixture").GetProperty("Rows").EnumerateArray().Any(row => row.GetProperty("PageCount").GetInt32() != 3))
            throw new InvalidOperationException("Fixed parameter actions require the explicitly authored unsealed DiskInitial/MultipleApply two-row, three-page local profile with zero publication.");
    }

    private static bool ExactParameterControl(string id, string type) => ParameterInput && PopupChild && owner.ParameterSubmenuWindowHandle != 0 &&
        ((request.Command, id, type) switch
        {
            ("parameters-page-all" or "parameters-page-span" or "parameters-page-list" or "parameters-expand-page-mode", "Output.PageMode", "ComboBox") => true,
            ("parameters-pages-span23" or "parameters-pages-list23", "Output.Pages", "Edit") => true,
            ("parameters-apply-selected", "Output.ApplySelectedImages", "Button") => true,
            ("parameters-apply-all", "Output.ApplyAllImages", "Button") => true,
            _ => false
        });

    private static bool ExactApplyControl(string id, string role, string type) => ApplyInput && ChildMode && !PopupChild && role == "output-apply"
        && owner.ExpectedRootAutomationId == "Editor.Apply.Window" && owner.ParameterSubmenuWindowHandle == 0 &&
        ((request.Command, id, type) switch
        {
            ("apply-color-on", "Editor.Apply.Color", "CheckBox") => true,
            ("apply-annotations-off", "Editor.Apply.Annotations", "CheckBox") => true,
            ("apply-stamps-off", "Editor.Apply.Stamps", "CheckBox") => true,
            ("apply-format-off", "Editor.Apply.Format", "CheckBox") => true,
            ("apply-confirm", "Editor.Apply.OK", "Button") => true,
            _ => false
        });

    private static void ValidateParameterContext()
    {
        VerifyParameterSubmenu();
        if (ParameterSubmenuRectangle() != parameterSubmenuBounds) throw new InvalidOperationException("Bound parameter submenu moved or resized.");
        IntPtr parent = new(owner.ParentWindowHandle), submenu = new(owner.ParameterSubmenuWindowHandle), last = GetLastActivePopup(parent);
        if (last != IntPtr.Zero && last != parent && last != Hwnd && last != submenu
            && (owner.ChoicePopupWindowHandle == 0 || last != new IntPtr(owner.ChoicePopupWindowHandle)) && IsWindowVisible(last) && IsWindowEnabled(last))
            throw new InvalidOperationException("Unknown active modal/popup prevents fixed parameter input.");
        var focused = automation.FocusedElement();
        if (focused is null || focused.Properties.ProcessId.Value != owner.Pid)
            throw new InvalidOperationException("Missing or foreign actual focus prevents fixed parameter input.");
    }

    private static void ParameterAction()
    {
        VerifyParametersFixture(Read<JsonElement>(QaPath(owner.ReadyFile)));
        ValidateParameterContext();
        var selected = ResolveAllowed();
        Events.Add(new { Action = "FixedLocalParameterIntent", request.Command, Target = Fact(selected), owner.ParameterSubmenuWindowHandle,
            Scope = "Unsealed local output row intent and detached graph options only; no publishing authority" });
        if (request.Command is "parameters-apply-selected" or "parameters-apply-all") { Click(selected); return; }
        if (request.Command is "parameters-pages-span23" or "parameters-pages-list23")
        {
            var comboMatches = parameterSubmenuRoot!.FindAllDescendants(cf => cf.ByAutomationId("Output.PageMode"));
            if (comboMatches.Length != 1) throw new InvalidOperationException("Exact source page-mode selector required.");
            string expectedMode = request.Command == "parameters-pages-span23" ? "Диапазон" : "Список страниц";
            RequireSelectedPageChoice(comboMatches[0], expectedMode);
            Click(selected); RequireParameterEditFocus(selected);
            void ValidateEdit()
            {
                if (!ResolveAllowed().Equals(selected)) throw new InvalidOperationException("Parameter edit changed.");
                RequireParameterEditFocus(selected); RequireSelectedPageChoice(comboMatches[0], expectedMode);
                ValidateParameterPoint(selected);
            }
            Send([Keyboard(17), Keyboard(65), Keyboard(65, true), Keyboard(17, true)], "parameter-pages-select-all", ValidateEdit);
            string literal = request.Command == "parameters-pages-span23" ? "2-3" : "2,3";
            Send(literal.SelectMany(c => new[] { Unicode(c), Unicode(c, true) }).ToArray(), "parameter-pages-fixed-" + literal, ValidateEdit);
            return;
        }
        // No arbitrary index, text search, Value setter or dropdown HWND discovery. If UIA
        // cannot expose all three observed source items inside this combo, this route is blocked.
        PageChoiceItems(selected);
        ValidateParameterPoint(selected);
        RequireClearInputState("parameter-mode-focus", "ImmediatelyBeforeFocus", []);
        selected.Focus(); RequireExactFocus(selected);
        void ValidateCombo()
        {
            if (!ResolveAllowed().Equals(selected)) throw new InvalidOperationException("Parameter page-mode combo changed.");
            PageChoiceItems(selected); RequireExactFocus(selected); ValidateParameterPoint(selected);
        }
        Send([Keyboard(36), Keyboard(36, true)], "parameter-mode-fixed-home", ValidateCombo);
        int steps = request.Command switch { "parameters-page-all" => 0, "parameters-page-span" => 1, "parameters-page-list" => 2, _ => throw new InvalidOperationException() };
        for (int i = 0; i < steps; i++) Send([Keyboard(40), Keyboard(40, true)], "parameter-mode-fixed-down", ValidateCombo);
        string caption = steps switch { 0 => "Все страницы", 1 => "Диапазон", _ => "Список страниц" };
        RequireSelectedPageChoice(selected, caption);
    }

    private static AutomationElement[] PageChoiceItems(AutomationElement combo)
    {
        var items = combo.FindAllDescendants(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.ListItem));
        string[] captions = ["Все страницы", "Диапазон", "Список страниц"];
        var allowed = owner.AllowedControls.Single(x => x.AutomationId == "Output.PageMode" && x.Role == "output-parameter");
        var observation = Read<JsonElement>(QaPath(allowed.ObservationFile));
        if (allowed.ControlType != "ComboBox" || combo.Name != allowed.Name || observation.GetProperty("Pid").GetInt32() != owner.Pid
            || observation.GetProperty("WindowHandle").GetInt64() != owner.ParameterSubmenuWindowHandle
            || observation.GetProperty("Nodes").EnumerateArray().Count(node => node.GetProperty("AutomationId").GetString() == "Output.PageMode"
                && node.GetProperty("ControlType").GetString() == "ComboBox" && node.GetProperty("Name").GetString() == allowed.Name) != 1
            || items.Length != 3 || !items.Select(item => item.Name).SequenceEqual(captions)
            || items.Any(item => !Within(item, combo) || !item.Patterns.SelectionItem.IsSupported)
            || captions.Any(caption => observation.GetProperty("Nodes").EnumerateArray().Count(node => node.GetProperty("ControlType").GetString() == "ListItem" && node.GetProperty("Name").GetString() == caption) != 1))
            throw new InvalidOperationException("Exact three source page-mode items must exist in both bound combo and observed submenu; no dropdown/desktop fallback.");
        return items;
    }

    private static void RequireSelectedPageChoice(AutomationElement combo, string caption)
    {
        string value = caption switch { "Все страницы" => "All", "Диапазон" => "Span", "Список страниц" => "List", _ => throw new InvalidOperationException("Unknown fixed source page mode.") };
        string sourceName = "PageChoice { Value = " + value + ", Caption = " + caption + " }";
        if (owner.ChoicePopupWindowHandle != 0 || !combo.Patterns.Selection.IsSupported || !combo.Patterns.ExpandCollapse.IsSupported
            || combo.Patterns.ExpandCollapse.Pattern.ExpandCollapseState.Value.ToString() != "Collapsed")
            throw new InvalidOperationException("Current collapsed source combo Selection property required after explicit dropdown closure.");
        var selection = combo.Patterns.Selection.Pattern.Selection.Value;
        if (selection.Length != 1 || selection[0].Name != sourceName || !Within(selection[0], combo)
            || !selection[0].Patterns.SelectionItem.IsSupported || !selection[0].Patterns.SelectionItem.Pattern.IsSelected.Value)
        {
            Write("selected-mode-mismatch.json", new { ReadOnly = true, ExpectedSourceName = sourceName, ActualSelection = selection.Select(Fact).ToArray() });
            throw new InvalidOperationException("Actual page-mode Selection property differs from the fixed authored intent; no hidden selector fallback.");
        }
        var allowed = owner.AllowedControls.Single(x => x.AutomationId == "Output.PageMode" && x.Role == "output-parameter");
        var observation = Read<JsonElement>(QaPath(allowed.ObservationFile));
        var observed = observation.GetProperty("Nodes").EnumerateArray().Where(node => node.GetProperty("AutomationId").GetString() == "Output.PageMode").ToArray();
        if (observation.GetProperty("Pid").GetInt32() != owner.Pid || observation.GetProperty("WindowHandle").GetInt64() != owner.ParameterSubmenuWindowHandle
            || observed.Length != 1 || observed[0].GetProperty("ControlType").GetString() != "ComboBox" || observed[0].GetProperty("Name").GetString() != combo.Name
            || !observed[0].TryGetProperty("SelectedChoices", out var selectedNames) || selectedNames.GetString() != sourceName)
            throw new InvalidOperationException("Fresh submenu observation must independently record the exact selected source mode.");
    }

    private static AutomationElement SourcePageModeCombo()
    {
        var matches = parameterSubmenuRoot!.FindAllDescendants(cf => cf.ByAutomationId("Output.PageMode"));
        if (matches.Length != 1 || matches[0].ControlType.ToString() != "ComboBox" || !Within(matches[0], parameterSubmenuRoot)
            || !matches[0].IsEnabled || matches[0].IsOffscreen || !matches[0].Patterns.ExpandCollapse.IsSupported)
            throw new InvalidOperationException("One actual visible enabled source page-mode ComboBox in the bound submenu required.");
        return matches[0];
    }

    private static void ExpandPageMode()
    {
        VerifyParametersFixture(Read<JsonElement>(QaPath(owner.ReadyFile)));
        if (!ParameterInput || request.Command != "parameters-expand-page-mode" || owner.ChoicePopupWindowHandle != 0)
            throw new InvalidOperationException("Source combo expansion requires the bound original submenu without an existing choice binding.");
        void Validate()
        {
            ValidateParameterContext();
            var combo = ResolveAllowed();
            if (!combo.Equals(SourcePageModeCombo()) || combo.Patterns.ExpandCollapse.Pattern.ExpandCollapseState.Value.ToString() != "Collapsed")
                throw new InvalidOperationException("Only the actual collapsed source combo may be expanded once.");
            ValidateParameterPoint(combo);
        }
        RequireClearInputState("page-mode-expand", "BeforeTargetRevalidation", []); Validate();
        RequireClearInputState("page-mode-expand", "ImmediatelyBeforeExpand", []);
        var selected = ResolveAllowed(); Validate();
        RequireClearInputState("page-mode-expand", "FinalBeforeExpand", []);
        selected.Patterns.ExpandCollapse.Pattern.Expand();
        Events.Add(new { Action = "ExpandOnlySourcePageMode", AutomationId = "Output.PageMode", Pattern = "ExpandCollapse.Expand", NoAutomaticPopupTraversal = true });
    }

    private static System.Drawing.Rectangle PageChoiceRectangle()
    {
        IntPtr choice = new(owner.ChoicePopupWindowHandle);
        GetWindowThreadProcessId(choice, out uint pid);
        if (pid != owner.Pid || !IsWindowVisible(choice) || !IsWindowEnabled(choice) || !GetWindowRect(choice, out var bounds)
            || bounds.Right <= bounds.Left || bounds.Bottom <= bounds.Top)
            throw new InvalidOperationException("Actual visible enabled same-PID bound choice popup HWND required.");
        return System.Drawing.Rectangle.FromLTRB(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
    }

    private static AutomationElement[] VerifyPageChoicePopup()
    {
        ValidateParameterContext();
        if (owner.ChoicePopupWindowHandle == 0 || pageChoiceRoot is null || pageChoiceRoot.Properties.ProcessId.Value != owner.Pid
            || PageChoiceRectangle() != pageChoiceBounds || SourcePageModeCombo().Patterns.ExpandCollapse.Pattern.ExpandCollapseState.Value.ToString() != "Expanded")
            throw new InvalidOperationException("Exact stable choice HWND and expanded source combo required.");
        // Actual WPF ComboBox popup exposes its three ListBoxItems directly under Popup,
        // with PageChoice record names and visible Text captions; no List/SelectionItem peer.
        if (pageChoiceRoot.ControlType.ToString() != "Window" || pageChoiceRoot.ClassName != "Popup")
            throw new InvalidOperationException("Exact WPF source choice Popup peer required.");
        var items = pageChoiceRoot.FindAllDescendants(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.ListItem));
        string[] captions = ["Все страницы", "Диапазон", "Список страниц"];
        string[] values = ["All", "Span", "List"];
        if (items.Length != 3) throw new InvalidOperationException("Exactly three actual source choices required.");
        for (int i = 0; i < items.Length; i++)
        {
            var item = items[i]; var bounds = item.BoundingRectangle;
            string sourceName = "PageChoice { Value = " + values[i] + ", Caption = " + captions[i] + " }";
            var text = item.FindAllDescendants(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.Text));
            if (item.ClassName != "ListBoxItem" || item.Name != sourceName || item.AutomationId.Length != 0
                || text.Length != 1 || text[0].Name != captions[i] || !Within(item, pageChoiceRoot)
                || !item.IsEnabled || item.IsOffscreen || bounds.Width <= 0 || bounds.Height <= 0 || !pageChoiceBounds.Contains(bounds))
                throw new InvalidOperationException("Exact visible source choice record/caption/order/type/geometry required.");
        }
        return items;
    }

    private static AutomationElement ResolveFixedPageChoice()
    {
        if (!PageChoiceInput || request.AutomationId.Length != 0 || request.Role != "output-page-choice" || request.Key.Length != 0)
            throw new InvalidOperationException("Fixed choice command accepts only its dedicated role and no arbitrary ID/key.");
        int ordinal = request.Command switch { "parameters-choose-all" => 0, "parameters-choose-span" => 1, "parameters-choose-list" => 2, _ => throw new InvalidOperationException() };
        var items = VerifyPageChoicePopup(); var selected = items[ordinal];
        var allowed = owner.AllowedControls.SingleOrDefault(item => item.Role == "output-page-choice" && item.Name == selected.Name && item.ControlType == "ListItem")
            ?? throw new InvalidOperationException("Exact fixed source choice is absent from its observed popup allowlist.");
        var observation = Read<JsonElement>(QaPath(allowed.ObservationFile));
        var observedItems = observation.GetProperty("Nodes").EnumerateArray().Where(node => node.GetProperty("ControlType").GetString() == "ListItem").ToArray();
        if (observation.GetProperty("Pid").GetInt32() != owner.Pid || observation.GetProperty("WindowHandle").GetInt64() != owner.ChoicePopupWindowHandle
            || observedItems.Length != 3 || !observedItems.Select(node => node.GetProperty("Name").GetString()).SequenceEqual(items.Select(item => item.Name))
            || observedItems[ordinal].GetProperty("AutomationId").GetString() != selected.AutomationId || allowed.AutomationId != selected.AutomationId)
            throw new InvalidOperationException("Actual source choice ID/name/type/order must match fresh observation from this exact native popup.");
        return selected; // Empty IDs are permitted only here for this fixed caption/order source signature.
    }

    private static void ChoosePageMode()
    {
        VerifyParametersFixture(Read<JsonElement>(QaPath(owner.ReadyFile)));
        var selected = ResolveFixedPageChoice();
        Events.Add(new { Action = "FixedVisiblePageChoiceIntent", request.Command, Target = Fact(selected), owner.ChoicePopupWindowHandle });
        Click(selected); // One physical gesture; root must freshly bind/inspect the original submenu afterward.
    }

    private static void SnapshotPageChoicePopup(string phase)
    {
        VerifyPageChoicePopup();
        var nodes = pageChoiceRoot!.FindAllDescendants();
        if (nodes.Length > 100) throw new InvalidOperationException("Choice popup node budget exceeded.");
        Write(phase + ".json", new { SchemaVersion = 1, owner.Pid, WindowHandle = owner.ChoicePopupWindowHandle, owner.ParentWindowHandle,
            owner.ParameterSubmenuWindowHandle, ParentMenuWindowHandle = owner.WindowHandle, SourceCombo = Fact(SourcePageModeCombo()),
            ActualRoot = Fact(pageChoiceRoot), Nodes = nodes.Select(Fact).ToArray(), WindowBoundsPx = pageChoiceBounds, ReadOnly = !PageChoiceInput, ObservedUtc = DateTime.UtcNow });
        VerifyPageChoicePopup();
        using var capture = FlaUI.Core.Capturing.Capture.Rectangle(pageChoiceBounds);
        VerifyPageChoicePopup(); capture.ToFile(Path.Combine(output, phase + ".png"));
    }

    private static void ValidateParameterPoint(AutomationElement control)
    {
        ValidateParameterContext();
        var bounds = control.BoundingRectangle;
        if (!control.IsEnabled || control.IsOffscreen || !parameterSubmenuBounds.Contains(bounds) || bounds.Width <= 0 || bounds.Height <= 0)
            throw new InvalidOperationException("Fixed parameter target must remain visibly within its native submenu.");
        CheckPoint(new POINT { X = (int)(bounds.Left + bounds.Width / 2), Y = (int)(bounds.Top + bounds.Height / 2) }, control);
    }

    private static void RequireParameterEditFocus(AutomationElement edit)
    {
        RequireExactFocus(edit);
        if (edit.ControlType.ToString() != "Edit" || !Within(automation.FocusedElement(), parameterSubmenuRoot!))
            throw new InvalidOperationException("Actual focused edit must be inside the same bound parameter submenu before literal input.");
    }

    private static void ApplyAction()
    {
        VerifyParametersFixture(Read<JsonElement>(QaPath(owner.ReadyFile)));
        Observe(true); VerifyOutputBinding(); VerifyApplySignature();
        var selected = ResolveAllowed();
        Events.Add(new { Action = "FixedLocalApplyIntent", request.Command, Target = Fact(selected), Scope = "Detached local graph options; no Save/Send/Accept authority" });
        if (request.Command == "apply-confirm")
        {
            VerifyApplyColorOnlyMask();
            Click(selected); return;
        }
        if (!selected.Patterns.Toggle.IsSupported) throw new InvalidOperationException("Actual Apply checkbox Toggle state is required.");
        string wanted = request.Command == "apply-color-on" ? "On" : "Off";
        string before = selected.Patterns.Toggle.Pattern.ToggleState.Value.ToString();
        if (before is not ("On" or "Off")) throw new InvalidOperationException("Indeterminate Apply checkbox refused.");
        if (before != wanted) Click(selected); // At most one actual click; never a generic Toggle/property setter.
        Observe(true);
        if (!ResolveAllowed().Equals(selected) || selected.Patterns.Toggle.Pattern.ToggleState.Value.ToString() != wanted)
            throw new InvalidOperationException("Actual Apply checkbox did not reach the fixed state; no retry.");
        Events.Add(new { Action = "FixedApplyMaskObserved", Id = selected.AutomationId, Before = before, Wanted = wanted, ClickCount = before == wanted ? 0 : 1 });
    }

    private static void VerifyApplyColorOnlyMask()
    {
        foreach (var (id, wantedState) in new[] { ("Editor.Apply.Color", "On"), ("Editor.Apply.Annotations", "Off"), ("Editor.Apply.Stamps", "Off"), ("Editor.Apply.Format", "Off") })
        {
            var check = root.FindAllDescendants(cf => cf.ByAutomationId(id)).Single();
            if (!check.Patterns.Toggle.IsSupported || check.Patterns.Toggle.Pattern.ToggleState.Value.ToString() != wantedState)
                throw new InvalidOperationException("Confirmation requires the fixed Color-only mask already established in the actual child.");
        }
    }

    private static void VerifyApplySignature()
    {
        if (!ApplyInput || root.AutomationId != "Editor.Apply.Window" || root.ControlType.ToString() != "Window")
            throw new InvalidOperationException("Only the actual source Apply child is eligible.");
        foreach (var (id, type) in new[] { ("Editor.Apply.Color", "CheckBox"), ("Editor.Apply.Annotations", "CheckBox"), ("Editor.Apply.Stamps", "CheckBox"),
            ("Editor.Apply.Format", "CheckBox"), ("Editor.Apply.OK", "Button"), ("Editor.Apply.Cancel", "Button") })
        {
            var matches = root.FindAllDescendants(cf => cf.ByAutomationId(id));
            if (matches.Length != 1 || matches[0].ControlType.ToString() != type || !WithinRoot(matches[0]) || matches[0].IsOffscreen)
                throw new InvalidOperationException("Complete actual cross-image Apply checkbox/button signature required.");
        }
        if (root.FindAllDescendants(cf => cf.ByAutomationId("Editor.Apply.ApplyToAll")).Length != 0)
            throw new InvalidOperationException("This fixed cross-image route must not contain the separate editor all-pages scope choice.");
    }

    private static bool PageNavigationInput => request.Command is "page-one" or "page119" or "page1000";
    private static void VerifyPageNavigationFixture(JsonElement ready)
    {
        if (!PageNavigationInput || target.ProcessName != "FixtureHost" || ready.GetProperty("FixtureMode").GetString() != "DiskInitial")
            throw new InvalidOperationException("Fixed page navigation requires the explicit local Disk FixtureHost.");
        var fixture = ready.GetProperty("OutputFixture"); var local = ready.GetProperty("LocalFixture");
        string? state = fixture.GetProperty("State").GetString();
        int count = state switch { "PageCount119" => 119, "PageCount1000" => 1000, _ => throw new InvalidOperationException("Only explicit generated119/1000 datasets permit fixed page navigation.") };
        if (request.Command == "page1000" && count != 1000 || fixture.GetProperty("IsSealed").GetBoolean()
            || local.GetProperty("ActualRows").GetInt32() != 1 || local.GetProperty("PublishedCount").GetInt32() != 0
            || local.GetProperty("Rows")[0].GetProperty("PageCount").GetInt32() != count)
            throw new InvalidOperationException("Actual admitted count/unsealed owned single-row navigation scope required.");
        var source = local.GetProperty("GeneratedPageCountSource");
        string path = QaPath(source.GetProperty("Path").GetString()!);
        string expected = Path.Combine(Path.GetDirectoryName(QaPath(owner.ReadyFile))!, "local-output-fixture", "input", $"DOCVIEW-TEST-v1-A66-{count}.tif");
        long bytes = source.GetProperty("Bytes").GetInt64(); string? hash = source.GetProperty("Sha256").GetString();
        if (!path.Equals(expected, StringComparison.OrdinalIgnoreCase) || source.GetProperty("PageCount").GetInt32() != count
            || source.GetProperty("OriginalSha256").GetString() != "E179408078971D1F4FCDFE58821D3589DCB122CF97F892CB7216B63697E98AF8"
            || bytes <= 0 || bytes > 20 * 1024 * 1024 || new FileInfo(path).Length != bytes
            || hash != local.GetProperty("ActualAdmittedSourceSha256").GetString() || local.GetProperty("ExpectedAdmittedPageCount").GetInt32() != count)
            throw new InvalidOperationException("Exact generated source path/count/byte/hash contract required.");
        for (string? current = path; current is not null; current = Path.GetDirectoryName(current))
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) throw new IOException("Generated navigation source must not traverse reparse points.");
        using var stream = File.OpenRead(path);
        if (Convert.ToHexString(SHA256.HashData(stream)) != hash) throw new IOException("Generated source hash differs from actual admission receipt.");
    }

    private static AutomationElement PageNumberEdit(AutomationElement combo)
    {
        var edits = combo.FindAllDescendants(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.Edit));
        if (edits.Length != 1 || !Within(edits[0], combo) || !edits[0].IsEnabled || edits[0].IsOffscreen || !edits[0].Properties.IsKeyboardFocusable.Value)
            throw new InvalidOperationException("Exact observed page ComboBox must contain one actual enabled/visible focusable Edit.");
        var bounds = edits[0].BoundingRectangle;
        if (bounds.Width <= 0 || bounds.Height <= 0 || !combo.BoundingRectangle.Contains(bounds)) throw new InvalidOperationException("Page editable viewport must remain inside the exact ComboBox.");
        return edits[0];
    }

    private static void NavigateFixedPage()
    {
        if (!PageNavigationInput || ChildMode || owner.ParameterSubmenuWindowHandle != 0 || owner.ExpectedRootAutomationId != "ArchiveOutput.Window"
            || request.AutomationId != "Editor.PageNumber" || request.Role != "output-page-number" || request.Key.Length != 0)
            throw new InvalidOperationException("Only fixed parent page-selector commands without arbitrary value/key are permitted.");
        VerifyPageNavigationFixture(Read<JsonElement>(QaPath(owner.ReadyFile)));
        Observe(true); VerifyOutputBinding();
        var combo = ResolveAllowed(); var edit = PageNumberEdit(combo);
        string literal = request.Command switch { "page-one" => "1", "page119" => "119", "page1000" => "1000", _ => throw new InvalidOperationException() };
        Events.Add(new { Action = "FixedGeneratedSourcePageIntent", Command = request.Command, Literal = literal, Combo = Fact(combo), EditableViewport = Fact(edit),
            Scope = "Actual page selector navigation only; actual current/rendered page requires independent root observation" });
        Click(edit); RequireExactFocus(edit);
        void ValidatePageEdit()
        {
            if (!ResolveAllowed().Equals(combo) || !PageNumberEdit(combo).Equals(edit)) throw new InvalidOperationException("Exact observed page selector/edit changed.");
            RequireExactFocus(edit);
            var bounds = edit.BoundingRectangle;
            CheckPoint(new POINT { X = (int)(bounds.Left + bounds.Width / 2), Y = (int)(bounds.Top + bounds.Height / 2) }, edit);
        }
        Send([Keyboard(17), Keyboard(65), Keyboard(65, true), Keyboard(17, true)], "page-selector-select-all", ValidatePageEdit);
        Send(literal.SelectMany(c => new[] { Unicode(c), Unicode(c, true) }).ToArray(), "page-selector-fixed-literal", ValidatePageEdit);
        Send([Keyboard(13), Keyboard(13, true)], "page-selector-single-enter", ValidatePageEdit);
    }

    private const string AuthoredRename = "A66-GUI-LOCAL-RENAMED";
    private static bool RenameInput => request.Command is "rename-authored-value" or "rename-restore" or "rename-accept" or "rename-enter-value" or "rename-enter-accept" or "rename-escape";
    private static bool ExactRenameAccept(string id, string role, string type) => RenameInput && ChildMode && !PopupChild
        && owner.Scenario == "Output" && owner.ExpectedRootAutomationId == "Output.Name.Window" && owner.ParameterSubmenuWindowHandle == 0
        && (request.Command is "rename-accept" or "rename-enter-accept") && id == "Output.Name.Accept" && role == "output-rename-accept" && type == "Button";

    private static void VerifyRenameFixture(JsonElement ready)
    {
        if (target.ProcessName != "FixtureHost" || ready.GetProperty("FixtureMode").GetString() != "DiskInitial"
            || ready.GetProperty("OutputFixture").GetProperty("State").GetString() != "Multiple"
            || ready.GetProperty("LocalFixture").GetProperty("ActualRows").GetInt32() != 2
            || ready.GetProperty("LocalFixture").GetProperty("PublishedCount").GetInt32() != 0
            || ready.GetProperty("OutputFixture").GetProperty("IsSealed").GetBoolean())
            throw new InvalidOperationException("Rename input only permits the explicit unsealed two-row owned local Disk fixture; no publication authority.");
    }

    private static void RenameAction()
    {
        if (!RenameInput || !ChildMode || owner.ExpectedRootAutomationId != "Output.Name.Window" || owner.ParameterSubmenuWindowHandle != 0)
            throw new InvalidOperationException("Only the exact shown name child permits bounded rename actions.");
        if (request.Key.Length != 0) throw new ArgumentException("Fixed rename commands accept no arbitrary key.");
        VerifyRenameFixture(Read<JsonElement>(QaPath(owner.ReadyFile)));
        Observe(true); VerifyOutputBinding();
        AutomationElement selected = ResolveAllowed();
        Events.Add(new { Action = "BoundedLocalRenameIntent", Command = request.Command, Target = Fact(selected), AuthoredValue = request.Command == "rename-authored-value" ? AuthoredRename : null,
            Scope = "Detached local output name only; real source, graph and publishing commands unavailable", owner.ParentWindowHandle, owner.WindowHandle });
        if (request.Command is "rename-restore" or "rename-accept") { Click(selected); return; }
        if (request.Command == "rename-enter-accept")
        {
            // Focus only; clicking the default button here would accidentally submit twice.
            RequireClearInputState("rename-focus-accept", "BeforeFocusRevalidation", []);
            Observe(true); selected = ResolveAllowed(); RequireFocus();
            void ValidateAcceptFocusTarget()
            {
                var bounds = selected.BoundingRectangle;
                CheckPoint(new POINT { X = (int)(bounds.Left + bounds.Width / 2), Y = (int)(bounds.Top + bounds.Height / 2) }, selected);
            }
            ValidateAcceptFocusTarget();
            RequireClearInputState("rename-focus-accept", "ImmediatelyBeforeFocus", []);
            selected.Focus(); RequireExactFocus(selected);
            Send([Keyboard(13), Keyboard(13, true)], "rename-enter-exact-accept", () => { RequireExactFocus(selected); ValidateAcceptFocusTarget(); });
            return;
        }
        Click(selected); RequireExactFocus(selected);
        if (request.Command == "rename-authored-value")
        {
            Send([Keyboard(17), Keyboard(65), Keyboard(65, true), Keyboard(17, true)], "rename-select-all", () => RequireExactFocus(selected));
            Send(AuthoredRename.SelectMany(c => new[] { Unicode(c), Unicode(c, true) }).ToArray(), "rename-fixed-authored-value", () => RequireExactFocus(selected));
        }
        else
        {
            ushort key = request.Command == "rename-enter-value" ? (ushort)13 : (ushort)27;
            // The source TextBox is multiline: Enter here retains actual newline behavior.
            Send([Keyboard(key), Keyboard(key, true)], request.Command, () => RequireExactFocus(selected));
        }
    }
}
