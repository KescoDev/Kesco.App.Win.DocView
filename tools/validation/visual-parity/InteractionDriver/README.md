# A66 bounded physical interaction driver — API v1

## Fixed Search horizontal thumb gesture

The separate `search-hscroll-to-end100` semantic command uses the same exact
owned Default/minimum Empty/physical100 List/job/runtime/foreground/focus/held
guards and cold public receipt1 (508viewport/556extent/48range/0offset). It
requires supported ScrollPattern, HorizontallyScrollable=true, current horizontal
percent0 and view-size508/556*100. Exactly one fixed SetScrollPercent(100,-1)
leaves the vertical axis untouched; no caller percentage/key/coordinates,
alternate route, retry or reverse. A CreateNew marker records the attempt.
Read-only UIA polling corroborates percent100; Root must obtain public receipt2
with actual offset48/barValue48/same extent and unchanged query/effects before
owned cleanup. Status is `FUNCTIONAL_UIA_HSCROLL_ONLY`, `THUMB_DRAG_NOT_RUN`;
this does not prove dragging. Physical raw-peer guards below are unchanged.

`search-hscroll-hover-thumb` and `search-hscroll-drag-right10` admit only an owned
Default-rendered WPF `SearchInitial` Empty/category0 fixture at actual physical100,
outer528x456/client512x417. The parent root is `Found.Window`; the only allowlisted
control is `Found.Options`/List with `Role="search-hscroll"`, its exact observed
Name and fresh60s driver snapshot/runtime identity. All optional child/popup HWNDs
and nonempty Key are denied. There are no supplied coordinates, values or sizes.
Created job/PID/start/helper-image/runner proof uses the existing sizing verifier.

Root atomically publishes fixed public observer requests in this own `view`
directory. Receipt1 is the cold source geometry before hover; receipt2 must follow
the one move and prove actual bar/track/thumb enabled, mouse over the actual thumb,
no dragging/capture and pointer at its fresh source-derived center. Both require
stable3, same PID/start/HWND and exact viewport508/extent556/range48/offset0. Only
the hover move tolerates the stock idle child-disabled input gate. No gate is set
or forced. Native client origin converts the public DIP rectangle at confirmed96DPI.

Each command requires unchanged own foreground/root/monitor/work area, physical
native and UIA hit inside the exact List, and existing before/after held-input
guards. Drag also requires the cursor still at the observed start. An actual raw
Thumb peer is mandatory before down, must be enabled and match the public
rectangle, and is rechecked inside final Send validation. An absent or
contradictory peer blocks; a public-only witness never authorizes drag. Only the
hover move may proceed without that raw peer. The endpoint is fixed10physical pixels
right, inside the actual thumb/track/root. One move batch or one down/move/up
batch only; a CreateNew per-case dispatch marker prevents repetition.

ScrollPattern support and horizontal properties are read and recorded only.
Neither Scroll nor SetScrollPercent is called. Root must request public receipt3
after the drag and check actual offset>0 and<=48, unchanged extent/viewport,
increased actual thumb X and unchanged authored query/selection/effect counters,
then close through the existing owned protocol. No reverse, retry, publisher or
behavior/visual acceptance is added. The observer accepts exactly samples1–3.

## Fixed Search capture sizes

`search-size-minimum` and `search-size-wide-client` resize only the exact created
Search root (`Found.Window` in `FixtureHost`, or genuine `OptionsDialog` in the
reviewed private legacy fixture). They take `Role="search-window-sizing"`,
`AutomationId` equal to that root ID, and an empty `Key`. No dimension, position,
window selector or activation parameter is accepted. Output/child/popup bindings
are denied. LongTitle remains an ordinary capture; these commands admit only
the authored Empty/Filled states.

The single `AllowedControls` entry must describe the actual root Window with its
exact fresh Name and the `ObservationFile` from this driver's immediately prior
`inspect` (`before.json`/`after.json`, within60seconds). The root runtime ID,
PID/HWND, class/name and actual source-control signature are verified again.
The fixed own case's `supervisor/owner.json` must bind the same helper image hash,
PID/start and runner, job-before-resume membership and kill-on-close policy.
Legacy uses the existing `activation-ready.json` native metadata adapter with
its own runtime log and genuine product hash; WPF uses `view/ready.json`.

Every call begins at actual ordinary outer576x485/client560x446, with normal
visible enabled root, exact foreground, no held modifiers/mouse buttons,
native/UIA owned hit proof and independent monitor100%/DPI96. Minimum first
queries only that HWND using `WM_GETMINMAXINFO` and `SendMessageTimeout` (500ms).
It requires actual min-track528x456 and unchanged native identity/bounds/DPI.
Unsupported/inconsistent results block before resizing; no source/binary
equivalence or public getter result is invented.

Exactly one `SetWindowPos` call uses
`ASYNCWINDOWPOS|NOMOVE|NOZORDER|NOOWNERZORDER|NOACTIVATE`. Minimum requests the
confirmed528x456 outer size. Wide derives outer size from fresh actual nonclient
extents for fixed1000x600 client. The rectangle must fit the current work area
without moving. There is no retry, raise, maximize or focus fallback.

The driver requires three stable source-control/native geometry samples within
3seconds, exact requested client size and unchanged monitor/work area/root
identity. Receipts are `minimum-runtime-query.json` (minimum only),
`resize-dispatch.json`, and `fixed-search-size.json`; partial failures remain
incomplete. After the exact new geometry is proved, normal snapshot guards use
that rectangle. This is geometry evidence, not WPF layout-validity, behavior or
visual acceptance. Root must take a fresh Inspector capture and independent
physical100 before/after proof, then use the existing owned cleanup protocol.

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

### Fixed parent layout input: first stage only

These commands accept only the actual ready `ArchiveOutput.Window` parent of a
Native Disk FixtureHost, state **Multiple** (two distinct local three-page rows,
both checked) or **PageCount1000** (one actual1000-page row). Source E179, actual
counts/availability, strong-ready receipt and zero prepare/seal/save/publication/
forbidden counters are checked. No child, submenu, choice popup, arbitrary key,
text/value or coordinate parameter is admitted. Role is exactly `output-layout`.

Each allowlist row points to a **new** parent inspection within60seconds. The
new driver snapshots include actual `RuntimeId` and `ToggleState`. Reinspect with
this build before every command; older snapshots lacking RuntimeId are refused.
Exact observed runtime identity/type/class/name, enabled/onscreen controls and
all original PID/start/executable/ready/foreground/focus/native hit/held-input
guards remain. Offscreen focus/value operations are refused. Header buttons
whose captions mention saving are never activated; the two exact annotation/
stamp combos admit only source focus/Tab navigation despite their harmless
`Сохранение ...` captions. Persistence/transport IDs remain unconditional denies.

| Fixed command | AutomationId / observed type | Operation |
| --- | --- | --- |
| layout-thumbnails-toggle | Editor.ShowThumbnails / Button | One physical click |
| layout-tab-edit / layout-tab-output | Output.Tabs / Tab | One physical click on the exact freshly observed source TabItem Редактирование/Выгрузка inside the source pair |
| layout-image-first / layout-image-second | Output.Images / Tree | Exact source image SelectionItem.Select; Multiple only |
| layout-focus-tree | Output.Images / Tree | Focus this visible tree; focus must remain in its already observed subtree |
| layout-focus-page / layout-focus-zoom | Editor.PageNumber / Editor.ZoomMode, ComboBox | Focus the unique visible observed Edit inside the actual combo |
| layout-focus-format / layout-focus-color / layout-focus-annotations / layout-focus-stamps | Editor.Format / Editor.Color / Editor.AnnotationOutput / Editor.StampOutput, ComboBox | Focus only, with owned observed focus retained inside that exact combo |
| layout-tab / layout-shifttab | Exact source focus anchor below | One Tab/Shift+Tab from the already focused observed source control; no automatic refocus |
| layout-zoom100 | Editor.ZoomMode / ComboBox | Guarded focus of its visible Edit, Ctrl+A, literal100%, one Enter |
| layout-inner-drag-left10 / layout-inner-drag-right10 | Editor.ThumbnailSplitter / Thumb, class GridSplitter | Fixed10DIP physical drag converted by actual GetDpiForWindow |

Tab anchors are only Output.Images, Editor.PageNumber, Editor.ZoomMode, the four
header combos above, or source buttons Editor.OutputName, Editor.Apply,
Editor.ShowThumbnails. Buttons admit only Tab/Shift+Tab from observed focus;
these commands never click them or press Enter. Current focus must itself match
the fresh observation RuntimeId. The existing fixed page-one/page1000 route is
separate; it retains its own original generated-source contract and requires the
selector to be visible. No generic Enter or Escape route is added.

Image selection requires exactly two source document groups with disambiguated
captions `DOCVIEW-TEST-v1-A66 (1)`/`(2)`, one actual image child under each, two
distinct actual local registration identities in ready, and unique fresh runtime
IDs for each group/image/checkbox. Captions alone cannot select an ambiguous row.
Both live Included checkboxes must be observed On before Select. SelectionItem
Select avoids a mouse click on that embedded checkbox. Root **must** freshly
inspect afterwards and compare actual SelectedIdentity and unchanged Included
flags in its public fixture facts; no post-dispatch behavioral PASS is inferred.

Inner drag additionally binds exact observed Output.Tabs and Editor.PageScroll
runtime identities and source class/type/adjacent geometry. It verifies the
4DIP output inner splitter width at native DPI, owns both physical endpoints inside the same
native root and source tab, and prepositions the cursor through the original
mouse guards. The held interval is **one** down/fixed-move/up SendInput batch;
clear-held checks before/after are unchanged. Requested/accepted counts and
actual endpoints are retained. No retry or corrective release occurs after a
partial batch. Root must compare real column preferences/geometry after a fresh
inspection; input acceptance alone does not establish a drag or restoration.

Each input stops at native after-dispatch metadata. Root freshly inspects before
another action. The unnamed **outer** splitter, toolbar overflow popup, combo
dropdown popup, drag-Escape, arbitrary moves and offscreen setters remain outside
this stage. No popup is inferred from same-PID alone, and no desktop/provider
fallback is added. Product/FixtureHost changes, build and GUI execution were not
performed by this source slice; root review/build and actual verification follow.

### Second stage: identified outer drag and toolbar opener only

`layout-outer-drag-left10` / `layout-outer-drag-right10` add only the product's
source ID `Output.ImagesSplitter`, role `output-layout`, actual Thumb/GridSplitter.
They retain the same ready Native Disk Multiple/PageCount1000 scope and fresh
RuntimeId guards. The exact observed Output.Images TreeView must lie on its left
and Output.Tabs TabControl on its right. Actual5DIP splitter width, existing4DIP
tree-side margin, tab alignment/bottom5DIP margin and native DPI are checked.
The fixed endpoint must hit the corresponding source body pane within the same
native root. Preposition plus one down/move10DIP/up batch uses unchanged held-
input/native-hit/foreground guards, with no coordinate parameter, retry or
column Value setter. Root freshly verifies actual user-preferred width and
minimum/intermediate/wide restoration; accepted input is not that evidence.

`layout-toolbar-overflow-open` adds only exact `OverflowButton` / Button / class
Button, role `output-layout`, uniquely inside the freshly observed
`Editor.ViewToolbar` / ToolBar. Runtime identity/ancestry is rechecked by the
physical hit guard before each mouse batch. A supported Toggle pattern must be
Off before dispatch. One physical click then stops at native metadata.

This is an opener, **not popup authority**. Root must separately observe and
review the actual newly shown native popup HWND, PID/start/executable and Owner
chain before any future input extension. No toolbar popup inspection/input,
combo dropdown route, generic Button, unnamed outer selector, offscreen setter
or new child binding is added. Previous stage guards and hard denials remain.

### Dedicated six-control toolbar overflow binding

This separate scope starts with the root's actual native popup observation after
the opener. It supports **Multiple only**, retaining the exact ready Native Disk
two-local-row/unsealed/zero-publication source profile. The ownership JSON keeps
`WindowHandle` as the actual ready parent and adds `ToolbarOverflowWindowHandle`
for the distinct proven native popup. ParentWindowHandle, parameter/choice fields
must remain0. **Every other/generic command rejects this extra field.**

The popup must be visible/enabled, same exact PID/start/executable, and have a
direct native GW_OWNER to the ready ArchiveOutput.Window. Foreground must remain
that ready parent; popup foreground is not an allowed exception. Only FromHandle
of that exact popup may supply its UIA tree. Its actual root must be class Popup,
type Window, with empty name/AutomationId and its native rectangle. No logical
parent-tree or desktop fallback exists.

Its exact six direct source children are Editor.ZoomMode (ComboBox, Масштаб
просмотра), Editor.ZoomIn/ZoomOut (Buttons, Увеличить/Уменьшить),
Editor.RotateLeft/RotateRight (Buttons, Повернуть влево/Повернуть вправо), and
Editor.Fragment (Button, Выделить фрагмент). Only the actual zoom Edit
PART_EditableTextBox and unnamed icon Images may be further descendants. Parent
Editor.ViewToolbar's exact OverflowButton must support Toggle and stay On.
Unexpected controls, a changed popup rectangle/owner or an expanded zoom dropdown
block this scope. No unproven dropdown tree is traversed.

`inspect-toolbar-overflow` takes empty AutomationId/Role/Key. It records exact
popup facts/runtime IDs/focus, actual source opener and a popup rectangle PNG.
Its observation `WindowHandle` is the **popup** and `ReadyParentWindowHandle` is
the parent; root must use that pair when authoring the next allowlist. It is
read-only and declares no behavioral PASS.

Input role is only `output-toolbar-overflow`, with a fresh popup observation
within60seconds and unique exact RuntimeId/name/type/class for the actual target.
The observation must also contain the same source opener RuntimeId with Toggle
On. Physical points must hit this native popup or its native child and the exact
UIA target/descendant. Original held-input checks and parent foreground identity
checks apply before each batch. Offscreen controls/setters remain refused.

| Command | Exact observed selector | Fixed operation |
| --- | --- | --- |
| toolbar-overflow-focus-zoom | Editor.ZoomMode / ComboBox | Physical click on its actual visible source Edit, then require exact Edit focus |
| toolbar-overflow-zoom100 | Editor.ZoomMode / ComboBox | Same focus, Ctrl+A, literal100%, one Enter |
| toolbar-overflow-tab / toolbar-overflow-shifttab | One of the six source IDs or PART_EditableTextBox / actual type | One Tab/Shift+Tab from that already observed actual popup focus; no automatic refocus |
| toolbar-overflow-expand-zoom | Editor.ZoomMode / ComboBox | Only supported Collapsed ExpandCollapse.Expand, with fresh actual focus already in this combo |

The five buttons admit only Tab navigation, never click/Invoke/Enter. Parent
focus before a fixed zoom focus operation is accepted only on the actual source
overflow opener, not arbitrary parent controls. Every input stops at native
after-dispatch metadata with no post-transition UIA traversal. Root rebinds and
freshly inspects before another action. A newly created zoom dropdown requires
separate native proof/review; no dropdown input, generic key/value/coordinate,
new popup action or persistence/transport authority is granted here.

This source slice changes only driver orchestration. Product/FixtureHost, build,
GUI and Git mutations were not performed; root review/build precedes actual use.

### One proven noninteractive source tooltip decorator

The six-control toolbar signature may exclude **one** fully verified source
tooltip decorator, not windows by class alone. Its positive native HWND must
belong to the created PID and directly GW_OWNER to the exact bound toolbar popup.
FromHandle must expose the same empty-name/empty-ID Popup/Window runtime peer.
It must have exactly two descendants: ToolTip/ToolTip and TextBlock/Text, with
the same caption matching exactly one of the six actual source controls.
Both descendants must be nonfocusable; all three nodes must be unfocused and
support no interactive Invoke/Value/RangeValue/selection/expand/toggle/scroll/
transform/window/dock patterns. The native wrapper may report focusable, as
observed, but must not hold keyboard focus. Native identity/owner are rechecked.

Only those three freshly proven RuntimeIds are removed from the direct-control
and descendant signature checks. They never enter input allowlists or become
targets. `VerifiedTooltips` retains native HWND/owner/PID/caption/source-control
and all three runtime IDs/facts in the read-only popup snapshot. No tooltip is
closed. Source opener On, exact parent foreground, physical hit/focus/held-input
guards and every other signature restriction remain. Unknown dialogs, menus,
IME, changed tooltip contents or interactive/focused nodes still stop the route.

### Final narrow zoom-dropdown confirmation:100% Enter only

After root separately proves the actual zoom dropdown, add
`ToolbarZoomDropdownWindowHandle` alongside the ready parent WindowHandle and
ToolbarOverflowWindowHandle. The three HWNDs must be distinct, same owned
PID/start/executable, with direct native dropdown→toolbar→ready-parent ownership.
Ready parent remains foreground. Parameter/menu bindings stay0. Every generic
and previous toolbar command rejects the extra dropdown HWND.

`inspect-toolbar-zoom-dropdown` is read-only; request AutomationId/Role/Key are
empty. Both popups come only from their exact native FromHandle roots. The
toolbar keeps its six source controls, source opener supported/On, and the zoom
combo supported/**Expanded** with actual combo/Edit value100%. This expanded
proof is separate from the unchanged Collapsed requirement of old toolbar routes.
Parent traversal stops at unbound popup/control nodes. Only the exact dropdown
runtime subtree already proven from its native handle and fully proven source
tooltips may be excluded from the parent toolbar signature.

The dropdown signature is exactly12 direct ListBoxItem/ListItems in source order:
По ширине, По высоте, Вся страница, Физический размер,10%,25%,33%,50%,75%,100%,
200%,500%. Every item has one same-caption TextBlock/Text child and a distinct
runtime identity. The Physical item is disabled. Hidden first items are metadata
only: no selection-pattern support is required or used.100% must be enabled and
visible within the exact native dropdown. No other choice can receive input.

The only input is `toolbar-zoom-dropdown-enter100`; its request selector/role/key
also remain empty. Ownership AllowedControls contains exactly one **proof file
reference**, not an input selector:

```json
{
  "Role": "toolbar-zoom-dropdown-proof",
  "AutomationId": "Editor.ZoomMode",
  "ControlType": "ComboBox",
  "Name": "Масштаб просмотра",
  "ObservationFile": "<fresh inspect-toolbar-zoom-dropdown after.json>"
}
```

The observation must be within60seconds and match all three native root runtime
IDs, source opener On identity, expanded100% combo and editable runtime IDs and
actual focused target. Enter is allowed only when focus is already either the
visible100% ListItem or the actual toolbar Edit containing100%. There is no focus
setter, click, hidden selection, arbitrary value/key or coordinate input. Native
point ownership and exact UIA hit, source focus, parent foreground and original
held-key guards are rechecked, then exactly one Enter down/up batch is sent.

After dispatch only native metadata is recorded. Root removes the dropdown field
and separately inspects the original toolbar owner for Collapsed/value100%,
dropdown hidden and actual matching native frame. This tool never follows a
post-transition dropdown or declares that accepted input confirmed the result.

Expanded WPF zoom combos may also expose logical ListBoxItem proxies with runtime
IDs different from the actual native dropdown items. Only direct children of the
exact source Editor.ZoomMode ComboBox, supported Expanded and value100%, may be
excluded from the **parent metadata walk**: same PID, native-handle ValueOrDefault0, empty ID,
class ListBoxItem/type ListItem, with unique captions in a monotonic subsequence
of the declared12-name order (at most12; virtualization may expose a subset).
These proxies are recorded in `ExcludedLogicalZoomAliases` and are never walked,
selected or used as input targets. Unknown names/types/windows or ListItems
outside this exact combo retain the original diagnostic and stop. Native
FromHandle items remain authoritative; actual alias focus is recorded separately
and explicitly rejected for Enter, even if its caption says100%.

Logical-proxy HWND metadata may be unsupported. Its recorded evidence is exactly
`NativeHandleEvidence=UNSUPPORTED_OR_ZERO`; default0 never claims an observed
actual native handle0. Any nonzero value fails this read-only exclusion. This
provider handling grants no input/focus authority: exact native FromHandle proof
remains mandatory and logical aliases stay explicitly ineligible for Enter.
