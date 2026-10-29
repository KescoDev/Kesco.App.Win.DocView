# A66 bounded physical interaction driver — API v1

This is a developer QA tool, with no product references. Only the root coordinator
runs it after desktop coordination. Building never launches a GUI. It does not
launch, activate, resize, move, kill, or close an arbitrary application. Its only
owned-fixture close protocol is `close.request`; legacy Escape can close the exact
root, in which case a missing after snapshot remains incomplete evidence.

Build using existing locally cached official packages (FlaUI Core/UIA3 **5.0.0**,
transitive hashes in `packages.lock.json`):

```powershell
dotnet restore tools/validation/visual-parity/InteractionDriver/InteractionDriver.csproj -p:Configuration=Release -p:DocViewTiffBackend=Native --source C:/Users/devadmin/.nuget/packages --locked-mode
dotnet build tools/validation/visual-parity/InteractionDriver/InteractionDriver.csproj -c Release -p:DocViewTiffBackend=Native --no-restore
```

Run only through the PowerShell 7 supervisor:

```powershell
& tools/validation/visual-parity/InteractionDriver/Run-Interaction.ps1 -RequestFile C:/Dev/StandRecovery-2026-10-25/<new-owned-case>/request.json
```

The default deadline is 28 seconds (5–28 configurable); the wrapper kills only its
new driver process tree, never the target. UIA connection/transaction timeouts are
2 seconds and the driver checks a 22-second internal budget. UIA/COM can still
block, so the external supervisor is required. A timeout is incomplete evidence.

All request, ownership, ready, observation and output paths must be absolute paths
below `C:\Dev\StandRecovery-*\`. Request and ownership receipts are authored by
the root coordinator for its newly owned QA fixture; they are assertions of
ownership, not discovery or independent proof that a process is safe. Never point
them at a production, protected, pre-existing foreign or authentication window.

Request JSON (exact API v1 property names; strings in angle brackets are observed
values, not usable selectors):

```json
{
  "Command": "inspect",
  "OwnershipFile": "C:\\Dev\\StandRecovery-2026-10-25\\<case>\\ownership.json",
  "OutputDirectory": "C:\\Dev\\StandRecovery-2026-10-25\\<case>\\inspect-1",
  "AutomationId": "",
  "Role": "",
  "Key": ""
}
```

`OutputDirectory` must not exist. The root fixture ownership receipt is:

```json
{
  "SchemaVersion": 1,
  "Purpose": "A66_ROOT_OWNED_FIXTURE",
  "RootCreatedProcess": true,
  "Pid": 12345,
  "WindowHandle": 123456,
  "ProcessStartedUtc": "<exact Process.StartTime.ToUniversalTime() in O format>",
  "Executable": "<exact owned helper executable path>",
  "ReadyFile": "C:\\Dev\\StandRecovery-2026-10-25\\<case>\\host\\ready.json",
  "ExpectedRootAutomationId": "<observed root ID; empty string is allowed>",
  "Scenario": "Search",
  "AllowedControls": []
}
```

`ReadyFile` must contain exact `Pid` and `WindowHandle`. For legacy fixtures that
only emit a runtime log, the root may write a ready adapter **after** observing and
binding the exact owned HWND; retain the original supervisor/runtime evidence.
The driver separately checks process start time, executable, HWND→PID, visibility,
foreground, stable physical window rectangle and root UIA ID. `FixtureHost` must
be the sibling diagnostic project's build; legacy image names must match
`Legacy*Fixture` with optional version suffix and live under the QA path.

First run `inspect` with no allowlist. It produces native-size desktop captures
`before.png`/`after.png`, corresponding UIA `.json` snapshots and `result.json`.
Each snapshot includes root, current in-root focus, nodes, enabled/offscreen/focus
properties, value/selected state, bounds and supported patterns. No patterns are
invoked. Obscuration of read-only screenshots must be assessed by the coordinator.

For a later one-operation input request add an allowlist item from that observation:

```json
{
  "Role": "search-category",
  "AutomationId": "<observed nonempty ID>",
  "ControlType": "TreeItem",
  "Name": "<exact observed name>",
  "ObservationFile": "C:\\Dev\\StandRecovery-2026-10-25\\<case>\\inspect-1\\before.json"
}
```

Input requests require exact matching `AutomationId` and `Role`. The observation's
`Pid`/`WindowHandle` must match; the exact ID must occur once with the authored
type/name in both observed and live trees. Missing, ambiguous, disabled, offscreen
or out-of-root controls are refused. Read-only Inspector passports are also accepted
as observations because they expose the same `Nodes`/ID/type/name fields.

| Command | Scope |
| --- | --- |
| `inspect` | Owned Search/Archive/Output fixture; read-only snapshots |
| `activate-owned` | One legitimate physical HTCAPTION click on the exact ready-bound owned fixture; optional own HWND_TOP raise without activation; no coordinates/selectors supplied |
| `click-safe-control` | Physical click on one observed allowlisted control |
| `context-menu` | Physical right-click only on observed Output `Editor.Page` Pane or `Editor.Thumbnail.<hex32>` ListItem |
| `inspect-child` | Read-only exact bound Output rename/Apply/menu child, native Owner chain required |
| `cancel-child` | Physical click only on observed `Output.Name.Cancel` or `Editor.Apply.Cancel` in its exact known child |
| `expand-parameters` | Only actual MenuItem Output.ImageParameters / Параметры изображения in a bound Editor.PageMenu or Editor.ThumbnailMenu; ExpandCollapse.Expand only |
| `keys` | One `Tab`, `ShiftTab`, `Escape`, `Up`, `Down`, `Left`, `Right`; selected control must already have focus except Escape (any in-root focus); arrows only `search-category` |
| `date` | Physical click on `archive-date` Edit, Ctrl+A, Unicode **25.10.2026**, no Enter/Accept |
| `close-request` | Write a new adjacent `close.request` for exact owned FixtureHost only |
| `display-inspect` | Exact root-owned `SystemSettings` PID/HWND, `Scenario: Display`, read-only selected scale ComboBox; no input/settings changes |

For `display-inspect`, use `AutomationId` from the root's actual observation of
the display-page scale ComboBox. The driver requires one matching ComboBox; it
does not invent IDs, open Settings, navigate pages, expand the combo or alter its
value. `ReadyFile` is unused only for this separate inventory command. The normal
root PID/start-time/image/foreground/expected-ID binding still applies.

Allowed role/type combinations:

| Scenario | Role | UIA ControlType |
| --- | --- | --- |
| Search | `search-category` | TreeItem / ListItem / TabItem |
| Search | `search-field` | Edit / ComboBox / Tree |
| Archive | `archive-date` | Edit |
| Archive | `archive-calendar` | Button |
| Output | `output-tab` | TabItem named exactly Editing / Output / Редактирование / Выгрузка / Вывод / Отправка |
| Output | `output-rename` | Button exactly Editor.OutputName; click-safe-control only |
| Output | `output-context-page` | Pane exactly Editor.Page; context-menu only |
| Output | `output-context-thumbnail` | ListItem exactly Editor.Thumbnail.<32 hexadecimal GUID characters>; context-menu only |
| Output | `output-child-cancel` | Button exactly Output.Name.Cancel / Editor.Apply.Cancel in the corresponding bound child; cancel-child only |
| Output | `output-parameters-menu` | MenuItem exactly Output.ImageParameters, name Параметры изображения; expand-parameters only |

There are no Enter/Space/accept/send/download/add-file/save/print/scanner commands.
An additional hard deny rejects effectful action IDs and names. Only safe tab
labels permit the word `Отправка`; the effectful Send button is never eligible.
The coordinator must bind a calendar role to the observed drop-down button rather
than another button. An open native calendar/popup that changes foreground to a
different HWND is refused; extend only after actual ownership observation/review.

Physical mouse input checks the exact root or native child at the point plus UIA
hit-test descent from the selected safe control before and after cursor movement.
Before every input batch the driver reads `GetAsyncKeyState` down-state bits and
refuses held generic/left/right Alt, Ctrl, Shift, either Win key, any of the five
mouse buttons, or a virtual key that its own batch will press. It then revalidates
root identity/foreground/rectangle/focus ownership and any physical hit point,
and checks the input states again immediately before `SendInput`. Physical clicks
also require that the cursor remains at the authored point. These checks reduce
the concurrent-input race; they do not reserve the desktop against a user pressing
a key after the last check. Coordinate a quiet desktop for each operation.

Each authored chord includes both down/up events. After the batch, the driver
records the checked keys/buttons again and fails with partial evidence if any
remain held. It never sends corrective releases, because those could release user
input. Input-state guards are retained in `Events` with their batch and phase.
Native `SendInput` requested and accepted counts are retained. Partial batches are
recorded and never retried; modifier state after partial input requires coordinator
assessment. The tool does not claim that an accepted event caused expected behavior.

`result.json` uses `Status: OBSERVED`; failures retain `failure.json` with
`FAILED_OR_PARTIAL`. The wrapper adds `driver-supervisor.json` with timeout/exit
and `OBSERVED_REQUIRES_REVIEW`, `FAILED_OR_PARTIAL` or `TIMED_OUT_INCOMPLETE`.
No artifact declares actual GUI success, parity acceptance, or functional PASS.
The root compares before/after focus/value/selection/captures and fixture receipts.

The additive caption activation protocol and source-only acceptance boundary are
specified in [OWNED-CAPTION.md](OWNED-CAPTION.md). Other commands retain their
original exact-foreground requirements; Settings is never an activation target.

## Narrow Output context/rename and child inspection extension

This extension is only the bounded C02/C03 developer GUI check, not a general A66
driver. Same fixture process/executable/start/ready, observed-selector uniqueness,
enabled/onscreen, foreground/focus, native hit point, UIA hit descent, held-input
and deadline guards remain. NativeEntryDriver/actual DocView.exe are not silently
added to this fixture driver's image allowlist. No GUI was run by the author.

Use existing `click-safe-control` with exact observed role `output-rename`,
AutomationId `Editor.OutputName`, ControlType Button. The actual ready-bound
parent root must be `ArchiveOutput.Window` or `B15.Compose`. No text is entered and
no rename Accept is exposed. For context menus, use `context-menu` plus exactly
`output-context-page`/Pane/Editor.Page, or `output-context-thumbnail`/ListItem/
Editor.Thumbnail.<actual observed hex32 GUID>. No arbitrary page/GUID is invented;
the original observation/allowlist/live single-match checks still apply.

`context-menu` calls the same physical click implementation with only right
down/up flags, after the same bounded mouse-move/point/cursor/held-input checks.
It never invokes an editor action. `Editor.Save`, save/export/mail/print/scanner/
import/delete/Apply/Accept are unavailable. Only the separately authorized fixed
parameter-header expansion below is added; parameter values remain read-only.

Root obtains the actual native child/popup HWND through its read-only owned-PID
window metadata. Child ownership JSON retains all fields and adds:

```json
{
  "WindowHandle": 234567,
  "ParentWindowHandle": 123456,
  "ExpectedRootAutomationId": "Output.Name.Window",
  "Scenario": "Output"
}
```

`WindowHandle` is the exact child. The original fixture ready PID/HWND must match
the process and **ParentWindowHandle**. Only commands `inspect-child`,
`cancel-child` and fixed `expand-parameters` accept this field. The parent must be actual known
ArchiveOutput.Window/B15.Compose with the same created PID/start/executable.
Every native Owner-chain hop must remain in that PID and lead to the exact ready
parent. Missing linkage is a blocker, including for read-only menu inspection.
There is no broad desktop UIA fallback or same-PID-only ownership inference.

Known child roots are exactly `Output.Name.Window`, `Editor.Apply.Window`,
`Editor.PageMenu`, `Editor.ThumbnailMenu`. Actual source `EditorOutputOptionsWindow`
declares Editor.Apply.Window and Editor.Apply.Cancel. This driver does not open
an Apply dialog; it can only inspect/cancel one already bound by root.

For menu popups, if FromHandle exposes an anonymous native popup wrapper, lookup
of the exact known Menu ID stays within descendants of that bound HWND. It must
be unique, type Menu and same PID; otherwise refuse. Popup children permit only
read-only `inspect-child` and the exact parameter-header Expand below. Their actual
native Owner chain is mandatory. Only these two known-menu commands may retain
the exact ready parent foreground, because WPF menus do not become foreground.
Name/Apply child Cancel still requires the actual child foreground; unchanged.

Rename/Apply children must be actual type Window and themselves enabled/visible/
foreground for input. Parent **identity** is revalidated, without requiring parent
content to be enabled: C03 deliberately disables Content while the rename child
is open. Before every physical batch the child-to-parent native Owner chain and
created process identity are rechecked through the normal Observe/RequireFocus
path. No auth/security/unknown dialog or generic child root is admitted.

For Cancel, add an actual observed child Button to its child ownership allowlist:
role `output-child-cancel`, exact ID Output.Name.Cancel or Editor.Apply.Cancel,
exact observed type/name/observation file. Request `cancel-child` with that exact
ID/role. No Output.Name.Accept, Editor.Apply.OK, text, Enter or arbitrary cancel
is supported. A disabled/ambiguous/missing child Cancel is refused.

Rename/context/cancel may open/close a window or change foreground. The driver
retains `after-dispatch.json` with exact foreground HWND/PID, whether it belongs
to the created process, target visibility and explicit fresh-inspection next step.
It performs no automatic post-transition UIA traversal/capture, even when the
parent remains foreground: root must first bind the actual popup/child owner
chain for explicit inspection. It never follows the new foreground with input. Status is
`INPUT_DISPATCHED_REQUIRES_FRESH_OWNED_INSPECTION`, not a behavior PASS. After Cancel
root performs fresh parent `inspect` with its original parent ownership JSON to
prove focus/name preservation/one-child count. Existing `inspect` behavior and all
other command guards remain unchanged.

### Only expand the source parameter header

`DocumentEditorSurface.Menus.cs` creates exactly MenuItem
`Output.ImageParameters`, Header `Параметры изображения`, with StaysOpenOnClick.
For `expand-parameters`, add the exact observed allowlist row (role
`output-parameters-menu`, type MenuItem, that fixed ID/name) and target the already
bound Editor.PageMenu/Editor.ThumbnailMenu child. The item must be uniquely live,
enabled/onscreen, in this native popup and actual UIA tree. Root/ready parent,
every same-PID native Owner hop, held input and visible hit-point ownership are
rechecked before dispatch. UIA focus must be in the bound menu or the exact
observed item must be owned; foreign focus/unexpected active popup/modal is refused.

The command calls **only ExpandCollapse.Expand**, never Invoke, mouse, value edit,
ApplySelected/All, rename, Accept or Enter. It records metadata only afterward,
without automatically inspecting/following a new popup or issuing more input.

For explicit read-only inspection of a separate nested parameter native popup,
keep ownership WindowHandle/ExpectedRootAutomationId bound to the known parent
menu and add `ParameterSubmenuWindowHandle` with the actual externally observed
nested HWND. This field is accepted **only** for `inspect-child`; it never enables
input. Native Owner chain must go nested HWND → bound menu HWND → ready Output
parent, every hop the same created PID. Direct-to-parent/absent/unprovable linkage
fails closed; there is no UIA desktop fallback or inferred window ownership.

The actual source opener must be expanded. Lookup is confined to FromHandle of
that exact native nested HWND and requires the unique visible source signature:
Output.Name/Edit, Output.PageMode/ComboBox, Output.Pages/Edit,
Output.ApplySelectedImages/Button and Output.ApplyAllImages/Button. Controls may
be disabled so their actual enabled state can be inspected; their types/PID and
physical rectangles must match this native popup. No invented submenu AutomationId
is used. Evidence records actual root facts and actual child properties/PNG only.
Without this explicit nested HWND binding, parameter descendants are omitted from
the primary menu snapshot; top header facts are retained. Unprovable provider or
native Owner chain is a tool blocker, never a C02 PASS. Root closes separate cases
through the existing fixture close.request; no menu-dismiss command was added.

Source freeze precedes the standalone Native tooling compile; no product refs,
native shim/product builds, GUI, SQL or real filesystem/mail/print actions are
performed by the author. Root medium review and actual owned runtime evidence
remain required before acceptance.

Source/build verification on 2026-10-27: offline locked restore and Native Release
build passed with zero warnings/errors. GUI execution was intentionally delegated
to the root coordinator; this tool has not yet established runtime acceptance.

### Fixed local-name actions (2026-10-29 source slice; runtime not accepted)

These additive commands require a freshly bound shown `Output.Name.Window`
child and its exact ready parent/native Owner chain. They additionally require
FixtureHost's unsealed **DiskInitial/Multiple** fixture with two real local rows,
zero published outputs. No other process/state is eligible. Existing exact
observation/selector/type/name, PID/start/exe/ready, enabled/onscreen/foreground,
UIA descent, hit-point and held-input guards remain mandatory.

| Command | Exact role / ID / type | Fixed operation |
| --- | --- | --- |
| rename-authored-value | output-rename-value / Output.Name.Value / Edit | Physical click, Ctrl+A, literal `A66-GUI-LOCAL-RENAMED` |
| rename-enter-value | output-rename-value / Output.Name.Value / Edit | Physical click then Enter; source multiline behavior remains observable |
| rename-escape | output-rename-value / Output.Name.Value / Edit | Physical click then Escape |
| rename-restore | output-rename-restore / Output.Name.Restore / Button | One physical click |
| rename-accept | output-rename-accept / Output.Name.Accept / Button | One physical click |
| rename-enter-accept | output-rename-accept / Output.Name.Accept / Button | Guarded UIA focus to this exact visible hit-tested button, then one Enter batch; no preceding button click |

No arbitrary text/value/key parameter is exposed. Each input command retains
before evidence and after-dispatch native metadata, then stops. Root must freshly
inspect/rebind the child or parent before further actions; no automatic input
follows a foreground transition. Compare actual row name/identity, untouched
neighbor and selected identity in fresh UIA evidence plus fixture ready/closed
facts. Enter inside the multiline value must not be relabelled as acceptance;
Enter on the exact Accept button is a distinct case. Disabled Restore is refused.

`Output.Name.Accept` is the sole exact Accept exemption and requires its fixed
command/role/type/child context; Save.New.Accept, ArchiveOutput.Save, B15.Send,
and all other persistence/transport commands remain denied. The separate fixed
local Apply extension below uses the actual `Editor.Apply.OK` ID, never Accept.
No build, GUI or runtime
PASS is implied by these instructions; root review and build-slot allocation
precede execution.

### Fixed navigation in the generated119/1000 Disk source

`page-one`, `page119`, and `page1000` accept only the root-observed
`output-page-number` / `Editor.PageNumber` / `ComboBox` selector. The target must
be FixtureHost's actual ready-bound `ArchiveOutput.Window` parent, no child or
submenu, with DiskInitial and exactly PageCount119 or PageCount1000. Page1000 is
refused for119. The driver checks the generated file's exact private expected
path, no reparse ancestors, byte budget/length and SHA256 against actual admission
facts, plus original E179/count/single-row/unsealed/zero-publication proof.

Within the exact observed ComboBox there must be one actual enabled, visible,
focusable Edit and its bounds must fit inside that ComboBox. The driver physically
clicks this viewport through the existing owned point/UIA hit guards, then sends
Ctrl+A, the fixed literal1/119/1000, and one Enter batch. Every batch revalidates
the exact combo/edit/focus and owned hit point, with existing process/foreground/
held-input guards. No arbitrary text, key, range, selector or Apply command is
added. Source generation and rename command behavior are unchanged.

After dispatch the driver retains native metadata and stops. Root must compare
fresh parent evidence with read-only fixture SourceCurrentPageNumber,
ActivePageId and CurrentRenderedPage facts and graph source-page mapping; text
alone does not prove navigation, readiness, unclipped display or overflow. These
commands do not establish physical150%, default rendering, Main entry or parity.

### Fixed local parameter and Color-only Apply extension (source awaiting review)

The following additive commands require the actual unsealed DiskInitial/MultipleApply
FixtureHost with exactly two admitted local rows, exactly three pages in each,
and zero publication. They accept no arbitrary key, value, caption or index.
Save.New.Accept, ArchiveOutput.Save and B15.Send are unconditional HARD_DENY,
including if a caller authors an allowlist entry. No product code is changed.

| Command | Exact role / ID / type | Fixed operation |
| --- | --- | --- |
| parameters-page-all | output-parameter / Output.PageMode / ComboBox | Source item Все страницы |
| parameters-page-span | output-parameter / Output.PageMode / ComboBox | Source item Диапазон |
| parameters-page-list | output-parameter / Output.PageMode / ComboBox | Source item Список страниц |
| parameters-pages-span23 | output-parameter / Output.Pages / Edit | Actual Span required, physical click then Ctrl+A and literal `2-3` |
| parameters-pages-list23 | output-parameter / Output.Pages / Edit | Actual List required, physical click then Ctrl+A and literal `2,3` |
| parameters-apply-selected | output-parameter / Output.ApplySelectedImages / Button | One physical click opens actual child |
| parameters-apply-all | output-parameter / Output.ApplyAllImages / Button | One physical click opens actual child |
| apply-color-on | output-apply / Editor.Apply.Color / CheckBox | Establish On with zero or one click |
| apply-annotations-off | output-apply / Editor.Apply.Annotations / CheckBox | Establish Off with zero or one click |
| apply-stamps-off | output-apply / Editor.Apply.Stamps / CheckBox | Establish Off with zero or one click |
| apply-format-off | output-apply / Editor.Apply.Format / CheckBox | Establish Off with zero or one click |
| apply-confirm | output-apply / Editor.Apply.OK / Button | Require actual Color-only mask, then one physical click |

Parameter commands use the separately bound ParameterSubmenuWindowHandle, same
five-control source signature, expanded opener, exact submenu→menu→ready parent
native owner chain, PID/start/exe/ready checks, fixed bounds and deadline. Input
allowlist observations must name that submenu HWND rather than the outer menu.
Each mouse/key batch checks actual native WindowFromPoint and UIA descent to its
exact target. The exact ready parent may remain foreground for these WPF popup
commands only. Unknown active modal/popup or foreign/missing focus is refused.
After the physical edit click, actual focus must be that exact Edit inside the
same submenu before Ctrl+A/literal input; parent focus cannot authorize typing.

Page-mode changes use guarded focus on the exact combo and fixed Home/Down
batches. All three source ListItem captions, their order and SelectionItem state
must be available inside that actual combo and in the submenu observation; the
Output.PageMode allowlist entry is also required for range/list text commands.
Missing/virtualized items are a tool blocker. No dropdown/desktop discovery,
unobserved index, Value setter or generic UIA selection fallback is provided.

Freshly bind the actual Editor.Apply.Window after an Apply button click. Its
four mask checkboxes and OK/Cancel buttons must be present uniquely. This route
does not supply an allPages alternative to EditorOutputOptionsDialogViewModel,
so Editor.Apply.ApplyToAll must be absent. Name/Apply modal input still requires
the actual child foreground; the popup foreground exception never applies.
Each checkbox command is separate; root obtains a fresh observation between
commands. Indeterminate states and failed state changes are refused without retry.
Confirm requires Color=On, Annotations/Stamps/Format=Off. This is a local graph
options action, not output publication.

Source semantics: PageMode All/Span/List and Pages are export intent. They do not
define Apply page scope. ApplySelectedImages targets checked images; ApplyAllImages
targets all admitted images. Both capture all included pages in each target. The
source samples active-page color into the template. Root must author and record
a genuinely different template/target color before GUI and compare actual graph
page settings, revisions and untouched neighbors afterward. Selected-page2/3
state must not be claimed as the scope of this cross-image Apply route.

Inputs stop at native after-dispatch metadata. Root must freshly inspect/rebind
after every operation, including the shown child and restored parent. One physical
click receipt proves one gesture, not internal command dispatch multiplicity.
Without existing passive diagnostics, internal command count remains NOT_OBSERVED.
Transforms and unrelated output intent must remain unchanged; publication must
remain zero. No GUI/build execution or visual/behavior PASS is implied by this
source slice; root review and a build slot precede execution. Earlier read-only
submenu documentation describes the historical commands; this is their sole
bounded input extension.

### Explicit native page-mode dropdown extension (source awaiting review)

The collapsed WPF ComboBox did not expose three descendant ListItems in the
retained actual run. The earlier Home/Down commands remain fail-closed under
their original condition. This extension provides a separate observed route;
it never manufactures hidden items or silently changes a selected model value.

1. With the exact original submenu ownership and fresh observation, command
   `parameters-expand-page-mode`, role `output-parameter`, ID `Output.PageMode`,
   type ComboBox requires the source combo actually Collapsed. It checks the
   existing five-control signature, opener, ready/process/native chain,
   bounds/modal/focus/hit/held-input guards, then calls only its actual
   ExpandCollapse.Expand. It stops at metadata without inspecting the dropdown.
2. Root observes the newly visible native same-PID popup and supplies optional
   `ChoicePopupWindowHandle` in addition to ParameterSubmenuWindowHandle. All
   handles must be distinct. Every native Owner hop must stay in the created PID
   and lead choice popup → exact submenu → exact menu → ready parent. Missing
   linkage is BLOCKED; no logical/desktop ownership inference is permitted.
3. `inspect-page-choices` performs read-only observation inside FromHandle of
   that exact choice HWND. The source combo must remain Expanded; the actual
   choice tree must contain one List, exactly three visible enabled ListItems in
   source order: `Все страницы`, `Диапазон`, `Список страниц`. Their names/types,
   SelectionItem states and contained pixel rectangles are mandatory. Exactly
   one must actually be selected. More/missing/virtualized/unowned items block.
4. Root authors one allowlist row from this new choice observation, role
   `output-page-choice`, type ListItem, fixed exact source caption and the actual
   observed AutomationId (which may be empty). Commands `parameters-choose-all`,
   `parameters-choose-span`, `parameters-choose-list` accept that dedicated role
   with request AutomationId and Key both empty. Their private resolver selects
   only the corresponding fixed caption/source ordinal and rechecks the entire
   observed/live three-item signature. Generic ResolveAllowed still rejects
   empty IDs. No arbitrary name, index, Value/Selection setter, or key exists.
5. The command physically clicks that actual visible ListItem once, through
   native WindowFromPoint plus exact UIA descent. Each batch rechecks source
   combo Expanded, popup signature, every native owner hop, bounds/visibility,
   unknown modal, focus ownership and held input. WPF may retain the exact ready
   parent foreground; the exception includes only the already bound menu,
   submenu and choice HWND. Name/Apply modal foreground rules are unchanged.
6. Dispatch stops at metadata. Root must freshly bind the original submenu
   without ChoicePopupWindowHandle after actual dropdown closure, then inspect.
   Facts include read-only `SelectedChoices` from the actual Selection pattern.
   Existing fixed Pages literal commands require both that fresh observation
   and the current collapsed combo to identify exactly the authored Span/List
   selection. They no longer require three hidden collapsed children. A missing
   Selection property/selected-item ownership remains BLOCKED without fallback.

The sole fixture scope remains DiskInitial/MultipleApply with two real local
three-page rows, unsealed and zero publication. Existing Apply/rename accepts,
hard persistence/transport denials, after-transition fresh binding, deadlines
and external supervision are unchanged. No build or GUI was executed by this
source author; review and allocated root build/GUI slots precede execution.

### Fixed Archive Person1 chooser extension (source awaiting review)

This route admits only root-created FixtureHost/ArchiveInitial/Empty with type0,
no initial persons/result/review, the pinned TIFF, synthetic actor1/person1 and
zero forbidden/native/SQL/archive effects. Fixture metadata is authored memory
data, never live directory or actor/rights acceptance. Save.New.Accept and every
save/send/print/scan action remain denied, including the Save review action.

Use the existing Run-Interaction.ps1 wrapper and a new request/output per action.
Each request has Key empty and an exact role/ID from this table. Root creates
AllowedControls from the immediately preceding exact-HWND observation (maximum
age60seconds), preserving observed name/type; no desktop lookup is supported.

| Command | AutomationId | Role | Type |
| --- | --- | --- | --- |
| archive-person-open | Save.New.FindAllPersons | archive-person-open | Button |
| archive-person-select-one | Lookup.Item.1 | archive-person-row | DataItem |
| archive-person-choose-one | Lookup.Choose | archive-person-choose | Button |
| archive-person-apply / archive-person-enter-apply | Lookup.Apply | archive-person-apply | Button |
| archive-person-cancel / archive-person-enter-cancel | Lookup.Cancel | archive-person-cancel | Button |
| archive-person-tab / archive-person-shifttab / archive-person-escape | Lookup.Text | archive-person-keyboard | Edit |

1. Bind the pristine ready Save.New.Window as Scenario Archive, parent handle0;
   freshly inspect its controls, then dispatch archive-person-open. It performs
   one physical click on FindAllPersons and stops at native metadata.
2. Root records the shown child HWND and rebinds it as Lookup.Window with
   ParentWindowHandle exactly the ready Save HWND. archive-person-inspect has
   no ID/role/key. Only a DIRECT native GW_OWNER link in the same exact created
   PID/start/executable is accepted. Parent must be visible with actual WPF/UIA IsEnabled=false; native WS_DISABLED is not required for this asynchronous modeless child;
   child must be visible/enabled/foreground and the parent's last active popup.
   No arbitrary Lookup.Window under another owner is accepted.
3. The actual child must expose its complete source grid/list/button signature,
   one visible Person1 row with authored caption Тестовая организация DocView,
   and no other detached person selection. Unexpected UIA type/virtualization
   or missing caption blocks the route without a hidden-item fallback.
4. Click the row, freshly inspect/rebind, then click Choose. Choose additionally
   requires actual SelectionItem selection on row1. Freshly inspect the detached
   selected list before Apply, which requires exactly that caption. Apply here
   changes only the parent draft's in-memory person IDs. Cancel may instead
   discard the detached draft. Each command rechecks foreground/direct ownership,
   signature, clear held inputs, fresh control facts and native/UIA hit position.
5. Enter variants focus only the exact observed Apply/Cancel button (no click),
   then send one Enter. Tab/ShiftTab/Escape focus the exact Lookup.Text control
   and send one fixed chord. These are observations of actual source behavior:
   Lookup.Text Enter normally searches; LookupWindow has no explicit Escape or
   IsCancel handler. Escape closure is not assumed. The two Tab commands each
   test one transition from the search field, not a complete traversal.
6. Every input stops at after-dispatch.json; no stale post-transition tree access
   or behavioral PASS occurs. Root freshly inspects the restored Save parent:
   apply should publish [1], cancel should retain [], enabled/foreground parent
   and focus Save.New.PersonInput must be observed independently. Closing via
   existing close.request additionally records archive-before-close-observation
   with actual model IDs/counters/windows/focus before normal owned cleanup.
   This close protocol does not substitute for user keyboard acceptance.

Use a fresh Empty fixture for each accept/cancel/keyboard branch. Native/SQL
effects remain denied by the existing fixture ports, and InMemoryRememberCalls
is synthetic only. Helper changes do not alter product/Core, source registration,
readiness, providers, output geometry or encoding. No build or GUI was executed
by this source author; root review/build and actual observations remain required.
