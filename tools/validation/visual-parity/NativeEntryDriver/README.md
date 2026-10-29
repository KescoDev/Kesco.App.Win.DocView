# Ordinary native Main entry — API v1

Source/build-only handoff; medium review before root execution. No GUI/SQL/registry/
profile/settings action was executed by author. No product references; the project
links `../OwnedFixtureRunner/NativeMainPolicy.cs` and locks official FlaUI Core/UIA3
5.0.0. Caption activation links the same source helper as InteractionDriver;
DisplayScaleDriver/NativeMainPolicy/runner/profile workflow remain unchanged.

```powershell
dotnet restore tools/validation/visual-parity/NativeEntryDriver/NativeEntryDriver.csproj -p:Configuration=Release -p:DocViewTiffBackend=Native --source C:/Users/devadmin/.nuget/packages --locked-mode
dotnet build tools/validation/visual-parity/NativeEntryDriver/NativeEntryDriver.csproj -c Release -p:DocViewTiffBackend=Native --no-restore
```

Use OwnedFixtureRunner's explicit [NativeMain protocol](../OwnedFixtureRunner/NATIVE-MAIN.md)
for actual built DocView.exe/public Program/Main composition. Existing owners block
launch; never follow, activate or close another user's Main. The root observes the
created PID's actual HWND and creates:

```json
{
  "SchemaVersion": 1,
  "OwnerFile": "C:\\Dev\\StandRecovery-2026-10-28\\<case>\\supervisor\\owner.json",
  "OwnerSha256": "<exact receipt hash>",
  "MainWindowHandle": 123456,
  "WindowHandle": 123456,
  "ExpectedRootAutomationId": "DocView.MainWindow",
  "OutputDirectory": "C:\\Dev\\StandRecovery-2026-10-28\\<case>\\inspect-main-1",
  "Command": "Inspect"
}
```

```powershell
& tools/validation/visual-parity/NativeEntryDriver/Run-NativeEntry.ps1 -RequestFile C:/Dev/StandRecovery-2026-10-28/<case>/inspect-main-request.json
```

The driver validates job-before-resume receipt, current SID/session/PID/start/image,
complete bundle SHA/inventory, actual `DocView.MainWindow` ID and native target PID.
Child windows must have an actual native Owner chain to this Main. Every hop,
including Main, must remain in the exact created PID. Every ordinary observation/
action guard and caption revalidation freshly checks native ownership and the
known Main/root UIA IDs; initial binding alone cannot authorize a later child.
Target must be
visible/enabled/foreground on the interactive desktop. Inspect records UIA focus,
control facts and native desktop pixels. Main Inspect also writes the fresh primary
UI binding requested by the runner; a different PID/forwarded startup cannot count.

For one public action add `ObservationFile`, `ObservedControlType`, `ObservedName`
from its actual preceding snapshot. Fixed commands determine the only AutomationId;
there is no arbitrary selector/Invoke. Prior and live exact PID/HWND/ID/type/name
must match a unique enabled onscreen own-root control. Duplicate snapshot paths are
collapsed by the actual nonempty `RuntimeId.Value` integer array, joined with
invariant integer formatting; the property wrapper is never an identity key.
Snapshot and archive-choice deduplication share this check. Unsupported, empty or
failed RuntimeId reads fail closed instead of collapsing distinct controls into
one alias. Live candidates retain the existing runtime-equality check.

| Command | Root | Public route |
| --- | --- | --- |
| Inspect | Any known root below | Read-only |
| ActivateOwned | Any known root below | One legitimate owned native HTCAPTION click; see shared protocol |
| MaximizeOwnedMain | DocView.MainWindow only | Explicit root-owned standard WindowPattern maximize once; no client/document input |
| OpenDocumentMenu | DocView.MainWindow | Menu.Document Expand |
| OpenSendMenu | DocView.MainWindow | Menu.Send Expand |
| OpenSearch | DocView.MainWindow | Menu.Search Invoke |
| OpenSave | DocView.MainWindow | Only the Menu.Save MenuItem inside expanded Archive.Menu → Menu.Document; approved discovery may have preliminary effects |
| OpenSaveToolbar | DocView.MainWindow | Separate explicit source toolbar Button Menu.Save, name Сохранить документ в архив (F2); not a fallback for OpenSave |
| OpenDisk | DocView.MainWindow | Menu.ArchiveImageOutput Invoke; current own local TIFF uses local capture |
| OpenEmail | DocView.MainWindow | Menu.Email Invoke; root-attested existing EWS configuration required |
| Exit | DocView.MainWindow | Menu.Exit Invoke |
| Cancel | Found.Window | Found.Close Invoke |
| Cancel | Save.Native.Archive.Window | Save.Native.Archive.Cancel Invoke |
| SelectArchiveOne | Save.Native.Archive.Window | Only source-caption archive1/OTR-AGENT-W-DEV, then chooser-only Save.Native.Archive.Accept |
| Cancel | Save.New.Window | Save.New.Cancel Invoke |
| Cancel | Settings.News.Window | Settings.News.Close Invoke; normal close only, no ShowNews configuration change |
| Cancel | ArchiveOutput.Window / B15.Compose | Exact-root native Escape pair |

Open the actual top menu, inspect its visible items, then invoke the desired entry.
All actions use real public controls, without private callbacks/reflection.
SelectArchiveOne validates pinned preflight archive1/DOCVIEW-TEST-v1/owned paths, one
observed ComboBox `Save.Native.Archive.Selection` named `Выберите архив сохранения`,
and one observed Accept button. It selects only the actual visible caption
`Архив № 1 (OTR-AGENT-W-DEV)` through UIA SelectionItem if necessary, then rechecks
exact current Selection/IsSelected/caption immediately before chooser Accept.
Choice.ToString() returns `Choice`, so a unique actual UIA Text child is used if
needed; missing/ambiguous caption fails, never inferred from order/index. The
source caption is generated from ArchiveId/server and choice IDs are unique.
NativeSaveArchiveWindow.cs37 Accept only assigns Selected and closes; its native
continuation opens requisites. This is not document Save dispatch. No other
archive ID/server or generic Accept route is available. A quiet exclusive desktop
is required; UIA selection-plus-Accept is not an atomic CAS against concurrent input.
Save.New.Accept, B15.Send, ArchiveOutput.Save, recipient/picker, download/print/
scanner routes and A65 deferred IDs 37326/447 and 37327/448 are not exposed.

Main may expose two source controls with ID `Menu.Save`: the Document submenu
MenuItem and the toolbar Button. OpenSave permits only the MenuItem. Fresh
snapshots record actual integer RuntimeId and `DocumentMenuScope` observed from
the entirely same-PID control-view ancestor chain through Menu.Document then
Archive.Menu to the exact Main. The Document ancestor must actually be expanded.
OpenSave rechecks exact observation PID/start/HWND/age≤2minutes, type/name/runtime,
enabled/onscreen state and those same live ancestor RuntimeIds before Invoke.
Missing scope/runtime, collapsed menu, duplicate scoped items or provider
ancestry unavailable is BLOCKED; no name-only, first-index or toolbar fallback.

Root PowerShell must choose the unique fresh **scoped** observation, rather than
filtering only ID (which correctly remains duplicated). For the fixed OpenSave
request the selection predicate is:

```powershell
$menus = @($snapshot.Nodes | Where-Object { $_.AutomationId -ceq 'Archive.Menu' })
$documents = @($snapshot.Nodes | Where-Object {
    $_.AutomationId -ceq 'Menu.Document' -and $_.ControlType -ceq 'MenuItem'
})
if ($menus.Count -ne 1 -or $documents.Count -ne 1) {
    throw 'Fresh unique source menu/header ancestors required'
}
$nodes = @($snapshot.Nodes | Where-Object {
    $_.AutomationId -ceq 'Menu.Save' -and $_.ControlType -ceq 'MenuItem' -and
    $_.Name -ceq 'Сохранить...' -and
    $_.Enabled -eq $true -and $_.Offscreen -eq $false -and $_.RuntimeId -and
    $_.DocumentMenuScope -and $_.DocumentMenuScope.DocumentExpanded -eq $true -and
    $_.DocumentMenuScope.MainRuntimeId -ceq $snapshot.Root.RuntimeId -and
    $_.DocumentMenuScope.ArchiveMenuRuntimeId -ceq $menus[0].RuntimeId -and
    $_.DocumentMenuScope.DocumentMenuRuntimeId -ceq $documents[0].RuntimeId
})
if ($nodes.Count -ne 1) { throw 'Fresh unique Document-submenu Save item required' }
# Take type/name from that unique result; the driver independently matches its
# actual RuntimeId and complete observed/live source ancestry. Do not choose [0]
# from an ambiguous collection, rename the selector, or dispatch the toolbar.
```

Obtain this snapshot after OpenDocumentMenu and use it once. The prior completed
Search/Disk checks need no repeat for this source-only selector correction.

`OpenSaveToolbar` is a separately selected fixed route, explicitly authorized by
root. `MainWindow.Layout.cs` creates ToolBar `Archive.MainToolbar` and borrows the
Save command into Button `Menu.Save` with exact AutomationName
`Сохранить документ в архив (F2)`. It does not silently replace a failed OpenSave
menu request or declare the unresolved WPF popup/menu ancestry accepted.

Fresh Main snapshots record `SaveToolbarBinding` for this Button: up to40 actual
same-PID control-view ancestors, their nonempty integer RuntimeIds, IDs/types and
root match. A valid binding requires exactly ToolBar `Archive.MainToolbar` and
the actual Main. Foreign ancestry stops at PID-only metadata; unsupported/missing/
repeated/wrong toolbar ancestry is invalid. Root must select the unique fresh
ID+Button+exact-name+runtime+valid-binding observation. The driver checks its
PID/start/HWND/age≤2minutes, enabled/onscreen state, Button RuntimeId and entire
live ancestor sequence/toolbar/Main RuntimeIds twice through the existing
pre-dispatch resolver/guard flow. There is no name-only/index/menu fallback.

```powershell
$buttons = @($snapshot.Nodes | Where-Object {
    $_.AutomationId -ceq 'Menu.Save' -and $_.ControlType -ceq 'Button' -and
    $_.Name -ceq 'Сохранить документ в архив (F2)' -and $_.RuntimeId -and
    $_.Enabled -eq $true -and $_.Offscreen -eq $false -and
    $_.SaveToolbarBinding -and $_.SaveToolbarBinding.Valid -eq $true -and
    $_.SaveToolbarBinding.MainRuntimeId -ceq $snapshot.Root.RuntimeId
})
if ($buttons.Count -ne 1) { throw 'Fresh unique bound Main Save toolbar Button required' }
# Use this unique result's type/name with Command=OpenSaveToolbar. Runtime and
# the entire actual ToolBar/Main ancestor sequence are revalidated by the driver.
```

All existing job/stand/bundle/foreground/focus/modal/held guards remain. This
entry can perform approved marked-test-stand discovery; it is not a SQL0 claim.
Archive1 chooser selection is still only SelectArchiveOne, and Save.New.Accept,
Send/Print/Scan and deferred A65/recovery/Completed routes remain forbidden.
Root may inspect/cancel requisites and use ordinary Menu.Exit; this source author
performed no GUI, build, SQL or profile action.

`ActivateOwned` is the sole foreground exception before a legitimate physical
owned-caption click. Exact job/bundle/SID/PID/start/primary Main UIA/known child
identity is still required. It uses the shared [caption protocol](../InteractionDriver/OWNED-CAPTION.md),
with no Settings activation, coordinates, AttachThreadInput, TOPMOST or focus-policy
bypass. Ordinary menu/key/control requirements are unchanged. Root performs a
fresh Inspect/primary UI binding after activation before later commands.

Every action rechecks exact foreground/root/focus/bounds, another Main owner,
unexpected modal/auth/security/picker UI and held Alt/Ctrl/Shift/Win/mouse/Escape.
It never releases user keys or retries. Only output Cancel uses native keyboard
input; requested/accepted Escape event counts and post-batch states are retained.
Other commands invoke actual enabled UIA Invoke/ExpandCollapse patterns.

An async entry can open/close an owned window. The driver records dispatch and
foreground metadata, then requires a fresh root observation before further input;
it never redirects input automatically. Result is
`PUBLIC_UI_DISPATCHED_REQUIRES_FRESH_INSPECTION`, not behavioral PASS. EWS missing
returns code3/`BLOCKED_NATIVE_EWS_UNCONFIGURED` without invocation or invented config.
Failure/partial returns code2. Root validates the resulting ordinary forms.

Startup News is an explicitly known owned child: Inspect/ActivateOwned retain all
created-PID/Main native Owner-chain/SID/start/image/bundle/foreground/held guards.
Cancel requires the exact observed Settings.News.Close Button. Its source handler
in StartupNewsWindow calls Close; the owned OnClosing path cancels the pending read
and disposes its browser. It does not save settings or alter the database ShowNews
preference. No generic settings window or Close route is enabled. After close,
root freshly inspects the actual owned Main before the next menu action; dispatch
alone does not prove close/drain or turn the previous timed-out attempt into PASS.

Final narrow News exception: **only** Inspect/Cancel of Settings.News.Window may
run while foreground is its exact created-PID DocView.MainWindow. Both native
handles/UIA root IDs, start/image/bundle/SID/session and every same-PID native Owner
hop to Main remain required. News must expose an actually nonmodal Window pattern;
own Main must be visible/enabled. No foreign PID/foreground/auth/modal window is
allowed. For this exact case alone UIA focus may be inside the own Main (same PID),
with the same modal/security refusal checks; name/Apply/other child guards remain
strict. Cancel still invokes only the unique observed Settings.News.Close Button,
never keyboard/mouse, values, settings or a focus-policy API.

Startup News snapshots are **always metadata-only**, regardless of foreground,
with `PhysicalCaptureStatus: NOT_CAPTURED_STARTUP_NEWS_METADATA_ONLY` and no PNG.
News is not an A66 visual pilot, so Main/covered pixels can never be mislabeled as
a News capture or news visual PASS. The physical capture path for every other
root retains its original strict exact-foreground checks unchanged. Root waits
for actual News drain and freshly inspects each own Main menu/entry level before
the next automated action; prior no-input/timed-out cases remain incomplete.

External deadline28s, internal22s, UIA timeouts2s. Wrapper kills only its newly
created driver tree; native app lifetime remains with OwnedFixtureRunner. Main
titlebar Close/AltF4 normally minimizes; use exact owned Menu.Exit for normal drain.

## Explicit owned Main window management

`MaximizeOwnedMain` requires `RootOwnedMainWindowManagementAuthorized:true` and
fresh `RoleProofFile`/`RoleProofSha256` from the private read-only role binder.
The proof must match this exact owner receipt/hash, bundle, PID/start, Main HWND,
actual `DocView.MainWindow` Window role and live nonempty integer RuntimeId. A
blocked physical-header hit may coexist with valid role metadata: it authorizes
no header/client input. Binder failures lacking those actual fields fail closed.

Only this fixed command may observe/manage the actual created Main without
requiring it already foreground. All other command foreground guards remain
unchanged. Same job/bundle/SID/session/process/native-root checks, Default input
desktop, visible/enabled Main, nonmodal Window pattern and clear held input are
required. A last-active popup must be Main itself or exact same-PID owned,
enabled, nonmodal `Settings.News.Window` with no nested popup. Unknown modal,
auth/security or permission content refuses management.

A Normal Main with `CanMaximize=true` receives at most one standard
`WindowPattern.SetWindowVisualState(Maximized)` call. Already-maximized Main is
recorded with zero calls; this is not an activation workaround. Native
`IsZoomed`/ShowCmd3 and actual UIA Maximized state must corroborate afterward.
Before/after native placement/bounds, actual foreground and root facts are
retained. OS window management may naturally change foreground; no unchanged-
focus claim, forced-foreground API, client click, scale change, PNG, primary UI
acceptance binding, preference write, automatic restore or retry is added.

Afterward root must freshly run ordinary strict Main Inspect before News Close
or any public pilot menu command. Failed/timed-out management may leave window
state changed and remains partial. This source slice adds no client-header
activation route. Existing exact News cancellation, save/send/export denials and
profile/preflight policies remain unchanged. Root reviews/builds/runs separately;
the source author performed no build or GUI action.

Dialog checks do not assume every ordinary UIA control implements ClassName.
Before input/window-state arming they write read-only `dialog-guard-*.json` facts
with unsupported nodes' actual role, ID/name/native-handle availability and the
classification decision. Unsupported or empty classification on Window, Pane,
Custom or unknown roles fails closed. A supported ordinary Menu/Text/Button/etc.
role may exclude its unsupported ClassName metadata only; it never exempts a
relevant role or a visible known dialog class. Only PropertyNotSupportedException
receives this handling; timeouts, vanished providers and other failures still
abort. Main enabled/nonmodal/native last-active-popup and known News checks stay
mandatory. No input/foreground authority or retry is added by these diagnostics.

## Known profile backup, sealed postflight and explicit restore

Native Main uses real LOCALAPPDATA DocView; even cancel-only/Menu.Exit persists
layout. `Protect-NativeProfile.ps1` has explicit root-run Backup/SealAfter/Restore
actions, never called automatically. Every request contains `SchemaVersion:1`,
actual `UserSid`, `SessionId`, `ProfileRoot` equal to current user's
`%LOCALAPPDATA%\DocView`, and a fresh absolute StandRecovery `OutputDirectory`.
All ancestors reject reparse points. Existing DocView processes or exact IPC route
cause refusal through name enumeration, never connection/send. Errors fail closed.

```powershell
& tools/validation/visual-parity/NativeEntryDriver/Protect-NativeProfile.ps1 -Action Backup -RequestFile C:/Dev/StandRecovery-2026-10-28/<case>/backup-request.json
```

Only these five exact files are read/copied/restored; absence is explicit:

* display-profiles.json
* ExternalDisplay/external-columns-1.json
* ExternalDisplay/external-columns-2.json
* ExternalDisplay/external-columns-4.json
* ExternalDisplay/external-columns-5.json

Backup writes exact original bytes, SHA/length/time and `backup.json` only into QA.
Its pin is required by native preflight. ExternalDisplay extra filenames are
recorded for unexpected-file checks; unrelated contents are not read. Registry,
SQL, appsettings, NativeMail/NativePrint/save/recovery journals and unrelated
settings are untouched. No journal rollback can erase receipts or replay messages.

After owned Menu.Exit and a clean naturally drained job, SealAfter request adds
`BackupFile/Sha256`, `OwnerFile/Sha256`, `RunnerResultFile/Sha256`,
`OwnedChangesOnlyConfirmed:true`, and `ExpectedAfterFiles` containing five exact
`RelativePath,Exists,Sha256,Length,LastWriteUtcTicks` rows. Root supplies expected
hashes only after reviewing ownership of the case's changes. The script verifies
backup/job linkage, exact PID/start, code-zero natural exit, no forced cleanup,
active job0, result age≤2minutes, absent owners, stable expected file state and
unchanged extra filenames, then writes `after.json`. This is root attribution
plus file checks; snapshots alone cannot identify a writer. If unowned edits are
uncertain, do not seal/restore.

Restore request adds `BackupFile/Sha256` and `AfterFile/Sha256`. Any changed pinned
proof, owner, extra filename or sealed hash/length/time causes refusal. Read handles
deny ordinary writes to all current scoped files throughout restore. Changed/new
known files are moved individually into QA `preserved-*.bin`; expected moved bytes
are checked. Originals use CreateNew, never overwrite. Only the authored expected
row advances after each successful change; unrelated changes cannot be blessed by
a new whole snapshot.

Delete sharing permits preservation moves, so an atomic replacement can still
race them. A mismatched moved file aborts with bytes preserved in QA; a newly
appearing target makes CreateNew fail and leaves it untouched. This is explicit
partial recovery, not filesystem CAS; never blind retry. Final verification checks
exact baseline bytes/absence. Original timestamps are recorded, not restored;
empty directories are retained. Failure records preservation paths for review.

Read/write boundaries: UI driver reads owned pins/observations/exact own UI and
writes QA captures/receipts plus fixed public UI actions. Profile scripts affect
only the five bound settings/new QA artifacts and enumerate process/pipe names.
No DS/EWS values are dumped, and no rights/session/security/privacy changes occur.
Root first obtains actual safe DS metadata; attestations are not SQL/rights proof.
