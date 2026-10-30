using System.Drawing;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;

internal static partial class Program
{
    private static string LayoutRuntimeId(AutomationElement element)
        => element.FrameworkAutomationElement.RuntimeId.Value is int[] { Length: > 0 } values
            ? string.Join(",", values) : throw new InvalidOperationException("Actual integer UIA runtime identity required.");
    private static bool LayoutInput => request.Command is "layout-thumbnails-toggle" or "layout-tab-edit" or "layout-tab-output"
        or "layout-image-first" or "layout-image-second" or "layout-focus-tree" or "layout-focus-page" or "layout-focus-zoom"
        or "layout-focus-format" or "layout-focus-color" or "layout-focus-annotations" or "layout-focus-stamps"
        or "layout-tab" or "layout-shifttab" or "layout-zoom100" or "layout-inner-drag-left10" or "layout-inner-drag-right10"
        or "layout-outer-drag-left10" or "layout-outer-drag-right10" or "layout-toolbar-overflow-open";

    private static void ValidateLayoutRequest()
    {
        if (LayoutInput && (owner.Scenario != "Output" || ChildMode || owner.ExpectedRootAutomationId != "ArchiveOutput.Window"
            || owner.ParameterSubmenuWindowHandle != 0 || owner.ChoicePopupWindowHandle != 0 || request.Role != "output-layout" || request.Key.Length != 0))
            throw new InvalidOperationException("Fixed layout input requires its ready-bound Disk parent, no popup/child and no arbitrary key.");
    }

    private static void VerifyLayoutFixture(JsonElement ready)
    {
        if (target.ProcessName != "FixtureHost" || ready.GetProperty("FixtureMode").GetString() != "DiskInitial")
            throw new InvalidOperationException("Fixed layout routes require actual owned Disk FixtureHost.");
        var fixture = ready.GetProperty("OutputFixture"); var local = ready.GetProperty("LocalFixture");
        string? state = fixture.GetProperty("State").GetString();
        int expected = state switch { "Multiple" => 2, "PageCount1000" => 1, _ => throw new InvalidOperationException("Only Multiple/PageCount1000 admit fixed layout input.") };
        if (fixture.GetProperty("IsSealed").GetBoolean() || local.GetProperty("ActualRows").GetInt32() != expected
            || local.GetProperty("WorkerConfiguredBackend").GetString() != "Native" || !local.GetProperty("ReadyChecksPassed").GetBoolean()
            || !local.GetProperty("ObservableEditorReadinessSatisfied").GetBoolean() || local.GetProperty("PublishedCount").GetInt32() != 0
            || local.GetProperty("prepareCalls").GetInt32() != 0 || local.GetProperty("sealCalls").GetInt32() != 0 || local.GetProperty("saveCalls").GetInt32() != 0
            || fixture.GetProperty("ForbiddenOperationCount").GetInt32() != 0
            || local.GetProperty("SourceSha256").GetString() != "E179408078971D1F4FCDFE58821D3589DCB122CF97F892CB7216B63697E98AF8")
            throw new InvalidOperationException("Native ready/unsealed/source-only fixture scope does not match.");
        var rows = local.GetProperty("Rows").EnumerateArray().ToArray();
        if (rows.Length != expected || rows.Any(row => row.GetProperty("Availability").GetString() != "Available"
            || row.GetProperty("PageCount").GetInt32() != (expected == 2 ? 3 : 1000)))
            throw new InvalidOperationException("Exact real admitted row/page counts required.");
        if (expected == 2)
        {
            if (local.TryGetProperty("AlignmentProfile", out var alignment) && alignment.ValueKind == JsonValueKind.String
                && alignment.GetString() == "LegacyMultipleFitPage")
            {
                VerifyAlignedLayoutFixture(fixture, local, rows);
                return;
            }
            var identities = rows.Select(row => row.GetProperty("DocumentIdentity").GetProperty("LocalRegistrationId").GetGuid()).ToArray();
            if (identities.Any(id => id == Guid.Empty) || identities.Distinct().Count() != 2
                || rows.Any(row => row.GetProperty("DocumentIdentity").GetProperty("ArchiveDocumentId").ValueKind != JsonValueKind.Null
                    || !row.GetProperty("Included").GetBoolean() || row.GetProperty("DocumentCaption").GetString() != "DOCVIEW-TEST-v1-A66"))
                throw new InvalidOperationException("Multiple must retain two distinct authored local identities and checked rows.");
        }
        if (request.Command is "layout-image-first" or "layout-image-second" && expected != 2)
            throw new InvalidOperationException("Image switching only admits the exact two-row Multiple fixture.");
    }

    private static void VerifyAlignedLayoutFixture(JsonElement fixture, JsonElement local, JsonElement[] rows)
    {
        // This separately authored profile admits only the three existing view-only validation actions.
        if (request.Command is not ("layout-zoom100" or "layout-inner-drag-left10" or "layout-inner-drag-right10"))
            throw new InvalidOperationException("Aligned profile only admits fixed zoom100 and paired inner viewport drags.");
        const string caption = "DOCVIEW-TEST-v1-A66-local.tif";
        const string sourceHash = "E179408078971D1F4FCDFE58821D3589DCB122CF97F892CB7216B63697E98AF8";
        var profile = local.GetProperty("AuthoredLegacyAlignment");
        var sources = profile.GetProperty("Sources").EnumerateArray().ToArray();
        string expectedRoot = Path.Combine(Path.GetDirectoryName(QaPath(owner.ReadyFile))!, "local-output-fixture");
        if (!Path.GetFullPath(local.GetProperty("Root").GetString()!).Equals(expectedRoot, StringComparison.OrdinalIgnoreCase)
            || profile.GetProperty("Profile").GetString() != "LegacyMultipleFitPage" || profile.GetProperty("SelectedKey").GetString() != "b"
            || profile.GetProperty("DisplayMode").GetString() != "FitPage" || profile.GetProperty("FitModeCommandDispatches").GetInt32() != 1
            || !profile.GetProperty("PageContentUnchanged").GetBoolean() || !profile.GetProperty("FramePresent").GetBoolean()
            || profile.GetProperty("ActiveSourcePageIndex").GetInt32() != 0 || profile.GetProperty("CurrentPageNumber").GetInt32() != 1
            || sources.Length != 2 || sources.Select(source => source.GetProperty("Key").GetString()).Distinct().Count() != 2
            || fixture.GetProperty("SqlCalls").GetInt32() != 0 || fixture.GetProperty("ActualMailSends").GetInt32() != 0
            || fixture.GetProperty("ActualArchiveWrites").GetInt32() != 0 || fixture.GetProperty("ActualOwnedLocalDownloads").GetInt32() != 0)
            throw new InvalidOperationException("Exact authored aligned profile/frame/zero-effect proof required.");
        var registrations = new HashSet<Guid>();
        foreach (var source in sources)
        {
            string? key = source.GetProperty("Key").GetString();
            if (key is not ("a" or "b") || source.GetProperty("Caption").GetString() != caption
                || source.GetProperty("Bytes").GetInt64() != 3796 || source.GetProperty("Sha256").GetString() != sourceHash)
                throw new InvalidOperationException("Exact public source A/B caption/bytes/hash required.");
            string expectedPath = Path.Combine(expectedRoot, "input", key, caption);
            if (!Path.GetFullPath(source.GetProperty("Path").GetString()!).Equals(expectedPath, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Aligned source path differs from its exact new owned fixture binding.");
            string path = QaPath(expectedPath);
            using var input = File.OpenRead(path);
            if (input.Length != 3796 || Convert.ToHexString(SHA256.HashData(input)) != sourceHash)
                throw new InvalidOperationException("Actual owned aligned source bytes changed.");
            Guid registration = source.GetProperty("RegistrationId").GetGuid();
            if (registration == Guid.Empty || !registrations.Add(registration)) throw new InvalidOperationException("Distinct authored registrations required.");
        }
        if (rows.Any(row => row.GetProperty("DocumentIdentity").GetProperty("ArchiveDocumentId").ValueKind != JsonValueKind.Null
            || !registrations.Contains(row.GetProperty("DocumentIdentity").GetProperty("LocalRegistrationId").GetGuid())
            || row.GetProperty("DocumentCaption").GetString() != caption || !row.GetProperty("Included").GetBoolean())
            || rows.Select(row => row.GetProperty("DocumentIdentity").GetProperty("LocalRegistrationId").GetGuid()).Distinct().Count() != 2)
            throw new InvalidOperationException("Two actual checked local rows must match the authored A/B registrations.");
        Guid selected = sources.Single(source => source.GetProperty("Key").GetString() == "b").GetProperty("RegistrationId").GetGuid();
        var selectedRow = rows.Single(row => row.GetProperty("DocumentIdentity").GetProperty("LocalRegistrationId").GetGuid() == selected);
        if (local.GetProperty("SelectedIdentity").GetProperty("LocalRegistrationId").GetGuid() != selected
            || profile.GetProperty("DocumentIdentity").GetProperty("LocalRegistrationId").GetGuid() != selected
            || !selectedRow.GetProperty("CurrentFrameMatchesActive").GetBoolean()
            || selectedRow.GetProperty("ActivePageId").GetGuid() != profile.GetProperty("FramePage").GetGuid()
            || selectedRow.GetProperty("Revision").GetInt64() != profile.GetProperty("FrameRevision").GetInt64())
            throw new InvalidOperationException("Initial selected registration B must own the actual current native frame.");
    }

    private static bool IsLayoutAnchor(string id, string type) => request.Command switch
    {
        "layout-thumbnails-toggle" => id == "Editor.ShowThumbnails" && type == "Button",
        "layout-tab-edit" or "layout-tab-output" => id == "Output.Tabs" && type == "Tab",
        "layout-image-first" or "layout-image-second" or "layout-focus-tree" => id == "Output.Images" && type == "Tree",
        "layout-focus-page" => id == "Editor.PageNumber" && type == "ComboBox",
        "layout-focus-zoom" or "layout-zoom100" => id == "Editor.ZoomMode" && type == "ComboBox",
        "layout-focus-format" => id == "Editor.Format" && type == "ComboBox",
        "layout-focus-color" => id == "Editor.Color" && type == "ComboBox",
        "layout-focus-annotations" => id == "Editor.AnnotationOutput" && type == "ComboBox",
        "layout-focus-stamps" => id == "Editor.StampOutput" && type == "ComboBox",
        "layout-inner-drag-left10" or "layout-inner-drag-right10" => id == "Editor.ThumbnailSplitter" && type == "Thumb",
        "layout-outer-drag-left10" or "layout-outer-drag-right10" => id == "Output.ImagesSplitter" && type == "Thumb",
        "layout-toolbar-overflow-open" => id == "OverflowButton" && type == "Button",
        "layout-tab" or "layout-shifttab" => id == "Output.Images" && type == "Tree"
            || type == "ComboBox" && id is "Editor.PageNumber" or "Editor.ZoomMode" or "Editor.Format" or "Editor.Color" or "Editor.AnnotationOutput" or "Editor.StampOutput"
            || type == "Button" && id is "Editor.OutputName" or "Editor.Apply" or "Editor.ShowThumbnails",
        _ => false
    };
    private static bool LayoutHarmlessCaption(string id, string type) => LayoutInput && request.Role == "output-layout"
        && type == "ComboBox" && (id is "Editor.AnnotationOutput" or "Editor.StampOutput") && IsLayoutAnchor(id, type);

    private static JsonElement LayoutObservation()
    {
        var allowed = owner.AllowedControls.Single(a => a.AutomationId == request.AutomationId && a.Role == "output-layout");
        var observation = Read<JsonElement>(QaPath(allowed.ObservationFile));
        var age = DateTime.UtcNow - observation.GetProperty("ObservedUtc").GetDateTime().ToUniversalTime();
        if (age < TimeSpan.Zero || age > TimeSpan.FromSeconds(60) || observation.GetProperty("Pid").GetInt32() != owner.Pid
            || observation.GetProperty("WindowHandle").GetInt64() != owner.WindowHandle)
            throw new InvalidOperationException("Fresh60s observation of the exact root required for every fixed layout command.");
        return observation;
    }

    private static void RequireObservedLayoutNode(AutomationElement element, JsonElement observation)
    {
        string runtimeId = LayoutRuntimeId(element);
        var matches = observation.GetProperty("Nodes").EnumerateArray().Where(node => node.TryGetProperty("RuntimeId", out var id) && id.GetString() == runtimeId).ToArray();
        if (runtimeId.Length == 0 || matches.Length != 1 || matches[0].GetProperty("Name").GetString() != element.Name
            || matches[0].GetProperty("ControlType").GetString() != element.ControlType.ToString()
            || matches[0].GetProperty("ClassName").GetString() != element.ClassName || !WithinRoot(element) || !element.IsEnabled || element.IsOffscreen)
            throw new InvalidOperationException("Exact unique observed runtime identity/name/class/type and visible owned control required.");
    }

    private static void LayoutPoint(AutomationElement element)
    {
        var bounds = element.BoundingRectangle;
        if (bounds.Width <= 0 || bounds.Height <= 0 || !originalBounds.Contains(bounds)) throw new InvalidOperationException("Fixed layout control must fit the owned root bounds.");
        CheckPoint(new POINT { X = (int)(bounds.Left + bounds.Width / 2), Y = (int)(bounds.Top + bounds.Height / 2) }, element);
    }

    private static AutomationElement LayoutEditable(AutomationElement combo)
    {
        var edits = combo.FindAllDescendants(cf => cf.ByControlType(ControlType.Edit));
        if (edits.Length != 1 || !Within(edits[0], combo) || !edits[0].IsEnabled || edits[0].IsOffscreen
            || !combo.BoundingRectangle.Contains(edits[0].BoundingRectangle)) throw new InvalidOperationException("One actual visible editable child within the exact source combo required.");
        RequireObservedLayoutNode(edits[0], LayoutObservation()); return edits[0];
    }

    private static AutomationElement[] LayoutTabs(AutomationElement tabs)
    {
        var items = tabs.FindAllDescendants(cf => cf.ByControlType(ControlType.TabItem));
        if (items.Length != 2 || items.Count(item => item.Name == "Редактирование") != 1 || items.Count(item => item.Name == "Выгрузка") != 1)
            throw new InvalidOperationException("Exact source Disk tab pair required inside Output.Tabs.");
        foreach (var item in items) RequireObservedLayoutNode(item, LayoutObservation());
        return items;
    }

    private static AutomationElement[] LayoutImages(AutomationElement tree)
    {
        var all = tree.FindAllDescendants(cf => cf.ByControlType(ControlType.TreeItem));
        var documents = all.Where(item => !all.Any(other => !other.Equals(item) && Within(item, other))).ToArray();
        if (documents.Length != 2) throw new InvalidOperationException("Two exact source local-document groups required.");
        var images = new AutomationElement[2];
        for (int index = 0; index < 2; index++)
        {
            var groups = documents.Where(item => item.Name == $"DOCVIEW-TEST-v1-A66 ({index + 1})").ToArray();
            if (groups.Length != 1) throw new InvalidOperationException("Source identity-disambiguated document group missing/ambiguous.");
            var children = groups[0].FindAllDescendants(cf => cf.ByControlType(ControlType.TreeItem));
            if (children.Length != 1 || children[0].Name != "DOCVIEW-TEST-v1-A66" || !children[0].Patterns.SelectionItem.IsSupported)
                throw new InvalidOperationException("One actual image TreeItem within this source identity group required.");
            var checks = children[0].FindAllDescendants(cf => cf.ByControlType(ControlType.CheckBox));
            if (checks.Length != 1 || checks[0].Name != "DOCVIEW-TEST-v1-A66" || !checks[0].Patterns.Toggle.IsSupported
                || checks[0].Patterns.Toggle.Pattern.ToggleState.Value.ToString() != "On")
                throw new InvalidOperationException("Actual checked Included checkbox must remain unchanged before source selection.");
            RequireObservedLayoutNode(groups[0], LayoutObservation()); RequireObservedLayoutNode(children[0], LayoutObservation());
            RequireObservedLayoutNode(checks[0], LayoutObservation()); images[index] = children[0];
        }
        return images;
    }

    private static void OutputLayoutAction()
    {
        ValidateLayoutRequest(); VerifyLayoutFixture(Read<JsonElement>(QaPath(owner.ReadyFile))); VerifyOutputBinding();
        var selected = ResolveAllowed(); var observation = LayoutObservation();
        Events.Add(new { Action = "FixedOutputLayoutIntent", request.Command, request.AutomationId, Target = Fact(selected), Scope = "Authored Native Disk layout/selection/navigation only; no publishing, arbitrary keys, values or coordinates" });
        if (request.Command == "layout-thumbnails-toggle") { Click(selected); return; }
        if (request.Command is "layout-tab-edit" or "layout-tab-output")
        {
            string caption = request.Command == "layout-tab-edit" ? "Редактирование" : "Выгрузка";
            var tab = LayoutTabs(selected).Single(item => item.Name == caption); LayoutPoint(tab); Click(tab); return;
        }
        if (request.Command is "layout-image-first" or "layout-image-second")
        {
            var images = LayoutImages(selected); var image = images[request.Command == "layout-image-first" ? 0 : 1];
            RequireClearInputState("layout-image-select", "BeforeSourceRevalidation", []); Observe(true); LayoutPoint(image);
            var current = LayoutImages(ResolveAllowed())[request.Command == "layout-image-first" ? 0 : 1];
            if (!current.Equals(image)) throw new InvalidOperationException("Source image identity changed before selection.");
            var imageBefore = Fact(image);
            RequireFocus(); RequireClearInputState("layout-image-select", "ImmediatelyBeforeSelect", []);
            image.Patterns.SelectionItem.Pattern.Select(); // Never click/toggle the embedded Included checkbox.
            Events.Add(new { Action = "ExactSourceImageSelectionItemSelect", ImageBefore = imageBefore, IncludedCheckboxesBefore = "Both source checkboxes observed On", ActualAfterRequiresFreshRootInspection = true }); return;
        }
        if (request.Command is "layout-inner-drag-left10" or "layout-inner-drag-right10") { DragInnerFixed(selected); return; }
        if (request.Command is "layout-outer-drag-left10" or "layout-outer-drag-right10") { DragOuterFixed(selected); return; }
        if (request.Command == "layout-toolbar-overflow-open")
        {
            VerifyLayoutOverflowButton(selected);
            Click(selected); return; // Stop at native metadata; no popup traversal/input.
        }
        if (request.Command is "layout-tab" or "layout-shifttab")
        {
            var focus = automation.FocusedElement();
            if (focus is null || !Within(focus, selected)) throw new InvalidOperationException("Current keyboard focus must already be within the exact selected source control.");
            RequireObservedLayoutNode(focus, observation);
            if (!observation.TryGetProperty("Focus", out var observedFocus) || observedFocus.ValueKind != JsonValueKind.Object
                || observedFocus.GetProperty("RuntimeId").GetString() != LayoutRuntimeId(focus))
                throw new InvalidOperationException("Fresh observed focus identity required; no automatic refocus for Tab.");
            void ValidateFocus() { if (!ResolveAllowed().Equals(selected)) throw new InvalidOperationException("Source Tab anchor changed."); RequireExactFocus(focus); LayoutPoint(focus); }
            if (request.Command == "layout-tab") Send([Keyboard(9), Keyboard(9, true)], "layout-single-tab", ValidateFocus);
            else Send([Keyboard(16), Keyboard(9), Keyboard(9, true), Keyboard(16, true)], "layout-single-shifttab", ValidateFocus);
            return;
        }
        var targetControl = request.Command is "layout-focus-page" or "layout-focus-zoom" or "layout-zoom100" ? LayoutEditable(selected) : selected;
        RequireClearInputState("layout-fixed-focus", "BeforeSourceRevalidation", []); Observe(true); LayoutPoint(targetControl);
        RequireObservedLayoutNode(targetControl, LayoutObservation()); RequireFocus();
        RequireClearInputState("layout-fixed-focus", "ImmediatelyBeforeFocus", []); targetControl.Focus();
        if (request.Command is "layout-focus-page" or "layout-focus-zoom" or "layout-zoom100") RequireExactFocus(targetControl);
        else
        {
            RequireFocus(); var focused = automation.FocusedElement();
            if (focused is null || !Within(focused, selected)) throw new InvalidOperationException("Focus did not remain in the exact source tree/combo.");
            RequireObservedLayoutNode(focused, observation);
        }
        if (request.Command != "layout-zoom100") return;
        void ValidateZoom() { if (!ResolveAllowed().Equals(selected) || !LayoutEditable(selected).Equals(targetControl)) throw new InvalidOperationException("Source zoom editor changed."); RequireExactFocus(targetControl); LayoutPoint(targetControl); }
        Send([Keyboard(17), Keyboard(65), Keyboard(65, true), Keyboard(17, true)], "layout-zoom-select-all", ValidateZoom);
        Send("100%".SelectMany(character => new[] { Unicode(character), Unicode(character, true) }).ToArray(), "layout-fixed-zoom100", ValidateZoom);
        Send([Keyboard(13), Keyboard(13, true)], "layout-zoom-single-enter", ValidateZoom);
    }

    private static void DragInnerFixed(AutomationElement splitter)
    {
        if (splitter.ClassName != "GridSplitter") throw new InvalidOperationException("Exact source inner GridSplitter class required.");
        var bounds = splitter.BoundingRectangle;
        if (bounds.Width <= 0 || bounds.Height <= 0 || !originalBounds.Contains(bounds)) throw new InvalidOperationException("Actual inner splitter bounds must fit inside the exact owned root.");
        uint dpi = GetLayoutWindowDpi(Hwnd);
        if (dpi == 0 || Math.Abs(bounds.Width - 4d * dpi / 96d) > 1) throw new InvalidOperationException("Actual native DPI and source4DIP output inner splitter width required.");
        int delta = (int)Math.Round(10d * dpi / 96d) * (request.Command == "layout-inner-drag-left10" ? -1 : 1);
        var start = new POINT { X = bounds.Left + bounds.Width / 2, Y = bounds.Top + bounds.Height / 2 };
        var end = new POINT { X = start.X + delta, Y = start.Y };
        var tabs = root.FindAllDescendants(cf => cf.ByAutomationId("Output.Tabs"));
        var pages = root.FindAllDescendants(cf => cf.ByAutomationId("Editor.PageScroll"));
        if (tabs.Length != 1 || pages.Length != 1 || tabs[0].ClassName != "TabControl" || tabs[0].ControlType != ControlType.Tab
            || pages[0].ClassName != "ScrollViewer" || pages[0].ControlType != ControlType.Pane || !Within(pages[0], tabs[0]) || !Within(splitter, tabs[0]))
            throw new InvalidOperationException("Source inner splitter and page must belong to the exact ready Output tabs.");
        RequireObservedLayoutNode(tabs[0], LayoutObservation()); RequireObservedLayoutNode(pages[0], LayoutObservation());
        var pageBounds = pages[0].BoundingRectangle;
        if (Math.Abs(pageBounds.Left - bounds.Right) > 1 || Math.Abs(pageBounds.Top - bounds.Top) > 1
            || Math.Abs(pageBounds.Bottom - bounds.Bottom) > 1 || !tabs[0].BoundingRectangle.Contains(end.X, end.Y) || !originalBounds.Contains(end.X, end.Y))
            throw new InvalidOperationException("Actual source page/splitter geometry must bound the fixed drag endpoint.");
        void ValidateDrag(bool cursorAtStart)
        {
            if (!ResolveAllowed().Equals(splitter) || splitter.BoundingRectangle != bounds || pages[0].BoundingRectangle != pageBounds) throw new InvalidOperationException("Source drag geometry changed.");
            CheckPoint(start, splitter); GetWindowThreadProcessId(WindowFromPoint(end), out uint endPid);
            var endpointWindow = WindowFromPoint(end);
            if (endPid != owner.Pid || endpointWindow != Hwnd && !IsChild(Hwnd, endpointWindow)
                || !Within(automation.FromPoint(new Point(end.X, end.Y)), tabs[0])) throw new InvalidOperationException("Fixed endpoint must remain in the same owned native root and source tabs.");
            if (cursorAtStart && (!GetCursorPos(out var cursor) || cursor.X != start.X || cursor.Y != start.Y)) throw new InvalidOperationException("Cursor moved from the exact source splitter before drag.");
        }
        int x = GetSystemMetrics(76), y = GetSystemMetrics(77), width = GetSystemMetrics(78), height = GetSystemMetrics(79);
        if (width <= 1 || height <= 1) throw new InvalidOperationException("Native virtual desktop geometry unavailable.");
        INPUT Move(POINT point) => Mouse((int)Math.Round((point.X - x) * 65535d / (width - 1)), (int)Math.Round((point.Y - y) * 65535d / (height - 1)), 0xC001);
        Send([Move(start)], "layout-inner-drag-position", () => ValidateDrag(false));
        // The authored held interval is one batch; existing clear-held guards are never relaxed.
        Send([Mouse(0, 0, 2), Move(end), Mouse(0, 0, 4)], "layout-inner-drag-fixed10", () => ValidateDrag(true));
        Events.Add(new { Action = "FixedInnerDragDispatched", DeltaDip = delta * 96d / dpi, NativeDpi = dpi, Start = new { start.X, start.Y }, End = new { end.X, end.Y }, NoRetry = true, ActualGeometryRequiresFreshRootInspection = true });
    }
    [DllImport("user32.dll", EntryPoint = "GetDpiForWindow")] private static extern uint GetLayoutWindowDpi(IntPtr hwnd);

    private static void VerifyLayoutOverflowButton(AutomationElement button)
    {
        if (!LayoutInput || request.Command != "layout-toolbar-overflow-open" || request.AutomationId != "OverflowButton"
            || button.AutomationId != "OverflowButton" || button.ControlType != ControlType.Button || button.ClassName != "Button")
            throw new InvalidOperationException("Only the exact observed source OverflowButton opener is permitted.");
        var toolbars = root.FindAllDescendants(cf => cf.ByAutomationId("Editor.ViewToolbar"));
        if (toolbars.Length != 1 || toolbars[0].ControlType != ControlType.ToolBar || toolbars[0].ClassName != "ToolBar" || !Within(button, toolbars[0]))
            throw new InvalidOperationException("OverflowButton must remain inside the exact source Editor.ViewToolbar.");
        var buttons = toolbars[0].FindAllDescendants(cf => cf.ByAutomationId("OverflowButton"));
        if (buttons.Length != 1 || !buttons[0].Equals(button)) throw new InvalidOperationException("One exact source toolbar overflow opener required.");
        RequireObservedLayoutNode(toolbars[0], LayoutObservation()); RequireObservedLayoutNode(button, LayoutObservation());
        var observedButton = LayoutObservation().GetProperty("Nodes").EnumerateArray()
            .Single(node => node.GetProperty("RuntimeId").GetString() == LayoutRuntimeId(button));
        if (!button.Patterns.Toggle.IsSupported || button.Patterns.Toggle.Pattern.ToggleState.Value.ToString() != "Off"
            || observedButton.GetProperty("ToggleState").GetString() != "Off")
            throw new InvalidOperationException("Observed toolbar overflow must remain closed before the fixed opener click.");
    }

    private static void DragOuterFixed(AutomationElement splitter)
    {
        if (splitter.AutomationId != "Output.ImagesSplitter" || splitter.ClassName != "GridSplitter" || splitter.ControlType != ControlType.Thumb)
            throw new InvalidOperationException("Only the source-identified outer images GridSplitter is eligible.");
        var bounds = splitter.BoundingRectangle;
        if (bounds.Width <= 0 || bounds.Height <= 0 || !originalBounds.Contains(bounds)) throw new InvalidOperationException("Actual outer splitter bounds must fit the exact owned root.");
        uint dpi = GetLayoutWindowDpi(Hwnd);
        if (dpi == 0 || Math.Abs(bounds.Width - 5d * dpi / 96d) > 1) throw new InvalidOperationException("Actual native DPI and source5DIP outer splitter width required.");
        var trees = root.FindAllDescendants(cf => cf.ByAutomationId("Output.Images"));
        var tabs = root.FindAllDescendants(cf => cf.ByAutomationId("Output.Tabs"));
        if (trees.Length != 1 || tabs.Length != 1 || trees[0].ClassName != "TreeView" || trees[0].ControlType != ControlType.Tree
            || tabs[0].ClassName != "TabControl" || tabs[0].ControlType != ControlType.Tab || !WithinRoot(trees[0]) || !WithinRoot(tabs[0]))
            throw new InvalidOperationException("Exact source tree-left/tab-right anchors required for outer drag.");
        RequireObservedLayoutNode(trees[0], LayoutObservation()); RequireObservedLayoutNode(tabs[0], LayoutObservation());
        var treeBounds = trees[0].BoundingRectangle; var tabBounds = tabs[0].BoundingRectangle;
        if (Math.Abs(bounds.Left - treeBounds.Right - 4d * dpi / 96d) > 1 || Math.Abs(tabBounds.Left - bounds.Right) > 1
            || Math.Abs(tabBounds.Top - bounds.Top) > 1 || treeBounds.Left >= bounds.Left || treeBounds.Top < bounds.Top
            || treeBounds.Bottom > bounds.Bottom || Math.Abs(bounds.Bottom - tabBounds.Bottom - 5d * dpi / 96d) > 1)
            throw new InvalidOperationException("Actual source outer tree/margins/splitter/tabs geometry required.");
        int delta = (int)Math.Round(10d * dpi / 96d) * (request.Command == "layout-outer-drag-left10" ? -1 : 1);
        var start = new POINT { X = bounds.Left + bounds.Width / 2, Y = bounds.Top + bounds.Height / 2 };
        var end = new POINT { X = start.X + delta, Y = start.Y };
        var endpointAnchor = delta < 0 ? trees[0] : tabs[0];
        if (!endpointAnchor.BoundingRectangle.Contains(end.X, end.Y) || !originalBounds.Contains(end.X, end.Y))
            throw new InvalidOperationException("Fixed outer drag endpoint must be inside the actual source body pane and root.");
        void ValidateDrag(bool cursorAtStart)
        {
            if (!ResolveAllowed().Equals(splitter) || splitter.BoundingRectangle != bounds || trees[0].BoundingRectangle != treeBounds || tabs[0].BoundingRectangle != tabBounds)
                throw new InvalidOperationException("Source outer drag geometry changed.");
            RequireObservedLayoutNode(trees[0], LayoutObservation()); RequireObservedLayoutNode(tabs[0], LayoutObservation());
            CheckPoint(start, splitter);
            var endpointWindow = WindowFromPoint(end); GetWindowThreadProcessId(endpointWindow, out uint endpointPid);
            if (endpointPid != owner.Pid || endpointWindow != Hwnd && !IsChild(Hwnd, endpointWindow)
                || !Within(automation.FromPoint(new Point(end.X, end.Y)), endpointAnchor)) throw new InvalidOperationException("Fixed endpoint must remain in the exact owned native root and source body pane.");
            if (cursorAtStart && (!GetCursorPos(out var cursor) || cursor.X != start.X || cursor.Y != start.Y)) throw new InvalidOperationException("Cursor moved from source outer splitter before drag.");
        }
        int x = GetSystemMetrics(76), y = GetSystemMetrics(77), width = GetSystemMetrics(78), height = GetSystemMetrics(79);
        if (width <= 1 || height <= 1) throw new InvalidOperationException("Native virtual desktop geometry unavailable.");
        INPUT Move(POINT point) => Mouse((int)Math.Round((point.X - x) * 65535d / (width - 1)), (int)Math.Round((point.Y - y) * 65535d / (height - 1)), 0xC001);
        Send([Move(start)], "layout-outer-drag-position", () => ValidateDrag(false));
        Send([Mouse(0, 0, 2), Move(end), Mouse(0, 0, 4)], "layout-outer-drag-fixed10", () => ValidateDrag(true));
        Events.Add(new { Action = "FixedOuterDragDispatched", DeltaDip = delta * 96d / dpi, NativeDpi = dpi,
            Start = new { start.X, start.Y }, End = new { end.X, end.Y }, NoRetry = true, PreferredWidthRequiresFreshRootObservation = true });
    }
}
