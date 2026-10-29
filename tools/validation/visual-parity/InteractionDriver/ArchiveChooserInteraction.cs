using System.Drawing;
using System.Text.Json;
using FlaUI.Core.AutomationElements;

internal static partial class Program
{
    private const string ArchivePersonCaption = "Тестовая организация DocView";
    private static bool ArchiveChooserRoute => request.Command.StartsWith("archive-person-", StringComparison.Ordinal);
    private static bool ArchiveChooserInput => ArchiveChooserRoute && request.Command != "archive-person-inspect";

    private static (string Id, string Role, string Type) ArchiveChooserTarget() => request.Command switch
    {
        "archive-person-open" => ("Save.New.FindAllPersons", "archive-person-open", "Button"),
        "archive-person-select-one" => ("Lookup.Item.1", "archive-person-row", "DataItem"),
        "archive-person-choose-one" => ("Lookup.Choose", "archive-person-choose", "Button"),
        "archive-person-apply" or "archive-person-enter-apply" => ("Lookup.Apply", "archive-person-apply", "Button"),
        "archive-person-cancel" or "archive-person-enter-cancel" => ("Lookup.Cancel", "archive-person-cancel", "Button"),
        "archive-person-tab" or "archive-person-shifttab" or "archive-person-escape" => ("Lookup.Text", "archive-person-keyboard", "Edit"),
        _ => throw new InvalidOperationException("Unknown fixed Archive chooser command.")
    };

    private static void ValidateArchiveChooserRequest()
    {
        if (!ArchiveChooserRoute) return;
        bool opening = request.Command == "archive-person-open";
        if (owner.Scenario != "Archive" || owner.ParameterSubmenuWindowHandle != 0 || owner.ChoicePopupWindowHandle != 0
            || owner.ParentWindowHandle == owner.WindowHandle || request.Key.Length != 0
            || opening && (ChildMode || owner.ExpectedRootAutomationId != "Save.New.Window")
            || !opening && (!ChildMode || owner.ExpectedRootAutomationId != "Lookup.Window"))
            throw new InvalidOperationException("Only the fixed Archive parent/person-child binding is permitted.");
        if (request.Command == "archive-person-inspect")
        {
            if (request.AutomationId.Length != 0 || request.Role.Length != 0) throw new InvalidOperationException("Chooser inspection accepts no selector.");
        }
        else
        {
            var expected = ArchiveChooserTarget();
            if (request.AutomationId != expected.Id || request.Role != expected.Role)
                throw new InvalidOperationException("Fixed chooser command selector/role mismatch.");
        }
    }

    private static void VerifyArchiveChooserFixture(JsonElement ready)
    {
        if (target.ProcessName != "FixtureHost" || ready.GetProperty("FixtureMode").GetString() != "ArchiveInitial"
            || ready.GetProperty("ProductView").GetString() != "DocView.Presentation.Wpf.DocumentSaveWindow"
            || !ready.GetProperty("ActualProductView").GetBoolean() || ready.GetProperty("NormalApplicationComposition").GetBoolean())
            throw new InvalidOperationException("Exact diagnostic ArchiveInitial actual Save view required.");
        var fixture = ready.GetProperty("ArchiveFixture");
        if (fixture.GetProperty("FixtureState").GetString() != "Empty" || fixture.GetProperty("ActualTypeId").GetInt32() != 0
            || fixture.GetProperty("ActualPersonIds").GetArrayLength() != 0 || fixture.GetProperty("RequisitesAccepted").GetBoolean()
            || fixture.GetProperty("HasResult").GetBoolean() || fixture.GetProperty("IsBusy").GetBoolean()
            || !fixture.GetProperty("DefaultsLoaded").GetBoolean() || !fixture.GetProperty("HasSource").GetBoolean()
            || fixture.GetProperty("Format").GetString() != "Tiff" || fixture.GetProperty("PreferenceReads").GetInt32() != 1
            || fixture.GetProperty("ForbiddenEffectsAttempted").GetInt32() != 0 || fixture.GetProperty("SqlCalls").GetInt32() != 0
            || fixture.GetProperty("NativeRpcCalls").GetInt32() != 0 || fixture.GetProperty("ActualWrites").GetInt32() != 0
            || fixture.GetProperty("CreationReviewReads").GetInt32() != 0 || fixture.GetProperty("InMemoryRememberCalls").GetInt32() != 0
            || fixture.GetProperty("SyntheticActorId").GetInt32() != 1 || fixture.GetProperty("SyntheticPersonId").GetInt32() != 1
            || fixture.GetProperty("SyntheticPersonCaption").GetString() != ArchivePersonCaption
            || fixture.GetProperty("SourceSha256").GetString() != "E179408078971D1F4FCDFE58821D3589DCB122CF97F892CB7216B63697E98AF8")
            throw new InvalidOperationException("Only pristine Empty/type0/persons-empty synthetic person1 fixture has chooser authority.");
    }

    private static void VerifyArchiveChooserBinding()
    {
        VerifyArchiveChooserFixture(Read<JsonElement>(QaPath(owner.ReadyFile)));
        if (target.HasExited || target.StartTime.ToUniversalTime() != owner.ProcessStartedUtc.ToUniversalTime()
            || !target.MainModule!.FileName.Equals(Path.GetFullPath(owner.Executable), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Archive fixture process identity changed.");
        IntPtr parent = ChildMode ? new(owner.ParentWindowHandle) : Hwnd;
        GetWindowThreadProcessId(parent, out uint parentPid);
        // The asynchronous WPF picker uses Window.IsEnabled=false, not native ShowDialog.
        // Native WS_DISABLED is therefore not the authority for the parent content state.
        if (parentPid != owner.Pid || !IsWindowVisible(parent) || !ChildMode && !IsWindowEnabled(parent))
            throw new InvalidOperationException("Exact visible Save parent required; standalone parent must be enabled.");
        var actualParent = ChildMode ? parentRoot : root;
        if (actualParent is not null && (actualParent.Properties.ProcessId.Value != owner.Pid
            || actualParent.AutomationId != "Save.New.Window" || actualParent.ControlType.ToString() != "Window"))
            throw new InvalidOperationException("Actual Save.New.Window parent signature required.");
        if (actualParent is not null && actualParent.IsEnabled == ChildMode)
            throw new InvalidOperationException("Actual WPF Save parent must be disabled during its owned chooser and enabled alone.");
        if (ChildMode && GetWindow(Hwnd, 4) != parent)
            throw new InvalidOperationException("Lookup requires DIRECT native Owner equal to this ready Save parent.");
        if (GetLastActivePopup(parent) != Hwnd)
            throw new InvalidOperationException("Unknown active owned popup blocks chooser interaction.");
    }

    private static Rectangle ObserveArchiveChooser(bool stable)
    {
        if (Clock.Elapsed > TimeSpan.FromSeconds(22)) throw new TimeoutException("Archive chooser budget exhausted.");
        VerifyArchiveChooserBinding();
        GetWindowThreadProcessId(Hwnd, out uint pid);
        if (pid != owner.Pid || !IsWindowVisible(Hwnd) || !IsWindowEnabled(Hwnd) || GetForegroundWindow() != Hwnd
            || !GetCursorPos(out _) || !GetWindowRect(Hwnd, out var bounds) || bounds.Right <= bounds.Left || bounds.Bottom <= bounds.Top)
            throw new InvalidOperationException("Exact enabled Archive root/child foreground required.");
        var rectangle = Rectangle.FromLTRB(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
        if (stable && rectangle != originalBounds) throw new InvalidOperationException("Archive chooser bounds changed.");
        return rectangle;
    }

    private static AutomationElement ArchiveControl(string id, string type)
    {
        var matches = root.FindAllDescendants(cf => cf.ByAutomationId(id));
        if (matches.Length != 1 || matches[0].ControlType.ToString() != type || !WithinRoot(matches[0]) || matches[0].IsOffscreen)
            throw new InvalidOperationException("Exact visible Archive source control missing: " + id);
        return matches[0];
    }

    private static void VerifyArchiveChooserSignature()
    {
        VerifyArchiveChooserBinding();
        if (!ChildMode)
        {
            foreach (var (id, type) in new[] { ("Save.New.FindAllPersons", "Button"), ("Save.New.PersonInput", "Edit"), ("Save.New.Persons", "List"), ("Save.New.Accept", "Button") })
                ArchiveControl(id, type);
            if (ArchiveControl("Save.New.Persons", "List").FindAllDescendants(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.ListItem)).Length != 0)
                throw new InvalidOperationException("Chooser opening only permits an actually empty parent person list.");
            return;
        }
        foreach (var (id, type) in new[] { ("Lookup.Text", "Edit"), ("Lookup.Available", "DataGrid"), ("Lookup.Selected", "List"),
            ("Lookup.Choose", "Button"), ("Lookup.Apply", "Button"), ("Lookup.Cancel", "Button") }) ArchiveControl(id, type);
        var grid = ArchiveControl("Lookup.Available", "DataGrid");
        if (!grid.IsEnabled) throw new InvalidOperationException("Actual synthetic directory must finish loading.");
        var rows = grid.FindAllDescendants(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.DataItem));
        if (rows.Length != 1 || rows[0].AutomationId != "Lookup.Item.1" || !Within(rows[0], grid)
            || rows[0].IsOffscreen || !rows[0].IsEnabled || rows[0].BoundingRectangle.Width <= 0 || rows[0].BoundingRectangle.Height <= 0
            || !rows[0].FindAllDescendants().Any(node => node.Name == ArchivePersonCaption))
            throw new InvalidOperationException("Only the actual unique authored Person1 row is eligible.");
        var selected = ArchiveControl("Lookup.Selected", "List").FindAllDescendants(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.ListItem));
        if (selected.Length > 1 || selected.Any(item => item.Name != ArchivePersonCaption
            && !item.FindAllDescendants().Any(node => node.ControlType.ToString() == "Text" && node.Name == ArchivePersonCaption)))
            throw new InvalidOperationException("Detached selection must contain only authored Person1.");
        if ((request.Command is "archive-person-apply" or "archive-person-enter-apply") && selected.Length != 1)
            throw new InvalidOperationException("Apply requires the actual detached Person1 selection.");
    }

    private static bool ExactArchiveChooserControl(string id, string role, string type)
    {
        if (!ArchiveChooserInput) return false;
        var expected = ArchiveChooserTarget();
        return id == expected.Id && role == expected.Role && type == expected.Type;
    }

    private static void ArchiveChooserAction()
    {
        Observe(true); VerifyArchiveChooserSignature();
        var selected = ResolveAllowed();
        if (request.Command is "archive-person-choose-one")
        {
            var row = ArchiveControl("Lookup.Item.1", "DataItem");
            if (!row.Patterns.SelectionItem.IsSupported || !row.Patterns.SelectionItem.Pattern.IsSelected.Value)
                throw new InvalidOperationException("Choose requires actual Person1 row selection from the preceding gesture.");
        }
        Events.Add(new { Action = "FixedSyntheticArchivePersonIntent", request.Command, Target = Fact(selected),
            Scope = "Person1 in-memory selection only; Save.New.Accept and every persistence/transport action remain denied" });
        if (request.Command is "archive-person-enter-apply" or "archive-person-enter-cancel"
            or "archive-person-tab" or "archive-person-shifttab" or "archive-person-escape")
        {
            void ValidateTarget()
            {
                VerifyArchiveChooserSignature();
                if (!ResolveAllowed().Equals(selected)) throw new InvalidOperationException("Archive focus target changed.");
                var bounds = selected.BoundingRectangle;
                CheckPoint(new POINT { X = (int)(bounds.Left + bounds.Width / 2), Y = (int)(bounds.Top + bounds.Height / 2) }, selected);
            }
            RequireClearInputState("archive-chooser-focus", "BeforeFocus", []); ValidateTarget();
            selected.Focus(); RequireExactFocus(selected);
            ushort key = request.Command switch { "archive-person-tab" or "archive-person-shifttab" => 9, "archive-person-escape" => 27, _ => 13 };
            Send(request.Command == "archive-person-shifttab" ? [Keyboard(16), Keyboard(key), Keyboard(key, true), Keyboard(16, true)] : [Keyboard(key), Keyboard(key, true)],
                request.Command, () => { RequireExactFocus(selected); ValidateTarget(); });
            return;
        }
        Click(selected);
    }

    private static void RecordAfterArchiveChooserInput() => Write("after-dispatch.json", new
    {
        owner.Pid, owner.WindowHandle, owner.ParentWindowHandle, ForegroundHwnd = GetForegroundWindow().ToInt64(),
        ObservedUtc = DateTime.UtcNow, NoPostTransitionTreeAccess = true,
        RequiresFreshRootBindingAndInspection = true, InputAcceptanceIsNotBehavioralPass = true
    });
}
