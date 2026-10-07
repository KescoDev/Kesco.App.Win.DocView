# Development tools

Run these commands from `C:\docView_migration\docView` in Windows PowerShell.
The .NET 10 SDK and Windows Desktop runtime are already available on this stand.

The main executable's `--demo-save` entry opens the standalone B13 save/fax UI over
the already marked physical SMB stand; `--demo-save-unc` uses its existing share.
Both return before native DB composition. Distinct pinned TEMP protocol roots keep
catalog/journal/artifacts between launches; never automatically delete them. No SMB
provisioning or schema check runs. Whole-stage supervised scenarios are still pending.

`Publish-DocViewStand.ps1 -SharedRuntime` creates a new separate Windows x64
distribution with single-file main/imaging EXEs and one private Core/Desktop
runtime. BrowserHost retains the native CEF resources/subprocess. It refuses
non-empty destinations, does not touch system .NET/env or run schema checks.
`Test-DocViewNativeContent.ps1` and `Test-DocViewContent.ps1` accept `-Executable`
only for receipt-validated packages in the dedicated sibling `publish` folder;
their supervisor and UI driver retain process/window identity and finite deadlines.
`Test-DocViewPublishedRuntime.ps1` checks loaded runtime origin on owned processes.
See [publication contract and evidence](../docs/deployment-stand.md).

`Test-DocViewEditorConflict.ps1` checks the guarded synthetic PDF's full revision
against an actual conditional metadata change. Original audit triggers remain on;
the parent restores only its own original/changed description and verifies the
source hash after success, failure or timeout. Five GUI checks cover dirty freeze,
Cancel, explicit Discard, fresh reopen and actual owner/worker shutdown. No DDL or
production objects are used. See [B12 acceptance](../docs/features/document-editor-acceptance.md).

`Initialize-DocViewSmbStand.ps1` prepares a separate save-simulator SMB share;
run it in elevated Windows PowerShell. It uses the already enabled SMB2/3 server,
restricted share/NTFS access and a marked isolated directory, without sharing
the original archive or changing SQL/firewall/protocols. Actual UNC IO is a
separate finite verification. See [SMB stand](../docs/smb-test-stand.md).

```powershell
dotnet build '.\Архив документов.sln'
.\tools\Invoke-DocViewUi.ps1 -Action self-test
.\tools\Test-DocViewShell.ps1
.\tools\Test-DocViewArchive.ps1
.\tools\Test-DocViewArchive.ps1 -SqlStand
```

The first test verifies UIA inspection, setting text, invoking a button, native
keyboard, mouse click and drag, rejected invalid targets/selectors/coordinates,
and a window PNG. The second verifies only new-shell startup, identities,
capture and normal close. Neither establishes DocView functional parity.

`Test-DocViewArchive.ps1` owns a new application process in explicit `--demo`
mode. It checks the first page and metadata selection, last-page boundary,
empty-folder/card clearing, page reset and normal asynchronous shutdown.
`-SqlStand` performs these actions through SQL using the DOCVIEW-TEST-v1 fixture.
It discovers fixture IDs with read-only queries; no fixed database identities are
assumed. A real database restore requires revising this test's data expectations.
Results include scenario/check names, screenshot paths and unexpected dialogs.
Screenshots use a fresh temporary directory; a supplied artifact directory must
not contain files with the same checkpoint names. Both tests require an unlocked
interactive desktop and must run sequentially. No application rows are written.

Find a DocView window, then use its explicit process ID and, for a dialog,
window handle from `list`:

```powershell
.\tools\Invoke-DocViewUi.ps1 -Action list
$targetProcessId = 1234 # Replace with the actual test application's PID.
.\tools\Invoke-DocViewUi.ps1 -Action inspect -ProcessId $targetProcessId
.\tools\Invoke-DocViewUi.ps1 -Action screenshot -ProcessId $targetProcessId `
    -OutputPath "$env:TEMP\docview-checkpoint-01.png"
.\tools\Invoke-DocViewUi.ps1 -Action invoke -ProcessId $targetProcessId -AutomationId 'Apply'
.\tools\Invoke-DocViewUi.ps1 -Action select -ProcessId $targetProcessId -AutomationId 'Document.1'
.\tools\Invoke-DocViewUi.ps1 -Action set-text -ProcessId $targetProcessId -AutomationId 'Input' -Text 'synthetic input'
.\tools\Invoke-DocViewUi.ps1 -Action key -ProcessId $targetProcessId -Key 'CTRL+A'
.\tools\Invoke-DocViewUi.ps1 -Action click -ProcessId $targetProcessId -X 100 -Y 160
.\tools\Invoke-DocViewUi.ps1 -Action drag -ProcessId $targetProcessId -X 100 -Y 160 -EndX 220 -EndY 160
```

`Apply`/`Input` are probe IDs, not implemented DocView commands. Inspect actual
controls before acting. A selector must resolve uniquely. `move`, `focus`,
`-Name`, `-WindowHandle` and `-TimeoutSeconds` are also supported. See the
[tool project contract](DocView.UiAutomation/README.md) for scope, ownership,
timeouts, coordinate/DPI semantics, privacy and screenshot limitations.

For each application scenario record its expected result, tested baseline/build,
important actions, screenshot checkpoints, outcome and unexpected dialogs. Keep
execution logs and screenshots in `%TEMP%` unless the user asks to commit them.

## Synthetic database records

`Initialize-DocViewStand.ps1` populates the explicitly authorized localhost SQL
Developer stand in one transaction using existing triggers/constraints. It creates
3 employees, 140 metadata documents, 3 document types and 4 folders plus required
person/language references. It makes no schema or SQL login/role changes. It refuses
other populated business tables and active notification subscriptions; a second
run inspects the existing fixture without adding duplicates. Run only on this test
stand, never as a migration or after restoring real data. See
[the data manifest contract](../docs/test-stand-data.md).

```powershell
.\tools\Initialize-DocViewStand.ps1
.\tools\Test-DocViewArchive.ps1 -SqlStand
```

## Schema import

`Import-DocViewSchemas.ps1` is a one-time, user-approved partial import utility,
not a production persistence provider or an automatic migration. It uses Windows
authentication to localhost, ScriptDom installed with SSMS 22, manifest/hash
validation, per-batch transactions and bounded dependency retries. It refuses
to run if any of the three target databases already exists. Current databases
have already been imported; do not rerun as a repair or enable CLR/security
objects automatically. See [the import report](../docs/database-import-result.md).

`Test-DocViewPreview.ps1` checks the populated SQL image workflow: PDF page/rotation/zoom,
RGB/G4/large TIFF, malformed file, recovery and owned worker shutdown. Create the
corpus once with `DocView.ImagingFixtures create <new-directory>`, then attach it
  using `Initialize-DocViewImages.ps1`. Files/manifests/screenshots stay outside Git.
  After basic and stress fixtures, use `Initialize-DocViewImages.ps1 -CompleteContent`
  to give the remaining metadata-only synthetic documents the small generated PDF
  (DIV-013). It requires the exact local synthetic stand, preserves prior rights,
  verifies hashes on repeat, and refuses active UDP subscriptions. No schema changes.
See [preview](../docs/features/document-preview.md) for measurements and limits.

Add `-Stress` after preparing `DocView.ImagingFixtures create-stress` and
`Initialize-DocViewImages.ps1 -Stress` to validate the 116.7 MB / 200-page document,
direct first/last navigation, page-number synchronization and returning to PDF.
`-Executable <absolute-path>` permits testing a Release build in the checkout.
The reproducible worker benchmark and its limits are documented in
[the 100 MB report](../docs/performance/tiff-100mb.md).

UIA select/invoke/close address the verified window directly and work without
foreground activation. Native keyboard/mouse still require it; `set-text` now
uses only the verified control's UIA ValuePattern and does not focus a window or inject global input;
they fail safely if Windows rejects activation. This does not prove native input
works merely because a semantic UI scenario passed.

The repeatable guard check requires the three existing stand databases, verifies
checksum rejection and existing-database rejection, and does not import data:

```powershell
.\tools\Test-DocViewSchemaImportGuards.ps1 `
    -SchemaDirectory 'C:\Users\Nick\Documents\DocView-Database-Schema-Tools_Token\DbSchemas'
```

`Test-DocViewFolderCreate.ps1` and `Test-DocViewFolderRename.ps1` launch the Release
WPF executable with `--demo` and verify modeless folder workflows through scoped
UIA. They cover validation, captured targets during navigation, refresh, cancellation
and owner shutdown; creation also checks nested selection/expansion. No SQL writes
or global input are used. Screenshots and scenario reports remain in a temporary
artifact directory. Build Release before running these scripts.

`Test-DocViewFolderDelete.ps1` uses the same Release/`--demo` scope. Seven UIA
checks cover disabled root deletion, No/Cancel without writes, a captured subtree
target while navigating, retained archive documents, refresh, parent selection
and owner close with confirmation open. Confirmation/result screenshots remain
outside Git. Run UI scenarios sequentially; real SQL cascade/rollback checks are
in FolderDeleteSqlStandTests and require the guarded synthetic stand.

`Test-DocViewFolderMove.ps1` checks the Release `--demo` destination dialog:
source capture, excluded descendants/root-before, cancel, subtree/documents,
Into/Before, root append, refresh/selection and owner close. Add `-NativeDrag -Verbose`
to exercise ordinary and Ctrl mouse drag on verified visible tree headers. This
coordinate fallback is recorded and needs foreground access; the default script
uses UIA. The driver supports `drag -Key CTRL`, releasing input in finally.
SQL concurrency/rollback checks remain in FolderMoveSqlStandTests. Run UI scripts
sequentially and keep screenshots/reports outside Git.

`Test-DocViewMigrationPlan.ps1` checks the maintained migration ledger: scenario
IDs/statuses/dependencies, code/test/evidence paths, 80 MainForm command registrations
and all ContextMode values against the pinned legacy checkout. It runs separately
from the database build gate and does not mark features complete or claim parity.
See [the implementation plan](../docs/migration-plan.md).

`Test-DocViewDocumentWork.ps1` проверяет B04.01 на --demo: неверный и неизвестный
код, отмена без записи, создание вложенного назначения, добавление, запрет
дубликата, обновление списка, расположение выбранного документа, закрытие владельца
с открытым дочерним редактором. Использует scoped UIA, не пишет SQL; PNG-checkpoints
before-add/added/placements и scenario.json сохраняет в TEMP либо ArtifactDirectory.

`Test-DocViewWorkBatch.ps1` запускает --demo и scoped UIA: multiple selection,
перенос, сохранение других папок, end-work cancel/keep/read, сохранность архива,
повторное включение в работу и закрытие с дочерним окном. Без SQL/внешних сообщений.
Артефакты move-confirmation/moved/end-confirmation/end-read и scenario.json — TEMP
или ArtifactDirectory. TogglePattern проверяет привязку флажка прочтения.

`Test-DocViewWorkHistory.ps1` проверяет --demo UIA историю: undo всей группы
документов, восстановление всех расположений после end-work, redo, очистку
памяти и выход. `-NativeKeys` выполняет replay сочетаниями Ctrl+Z/Ctrl+Y с явным
фокусом элемента проверенного окна. Скриншоты/JSON вне Git; SQL не изменяется.

`Test-DocViewSubstitution.ps1` запускает --demo-substitution: выбранный сотрудник,
запрет folder CRUD, single/batch work, end-work и отмену всех затронутых расположений с изоляцией
собственных записей. UIA scoped на созданный процесс, JSON/PNG остаются в TEMP.

`Test-DocViewMessages.ps1` — read-only --demo сценарий: сообщения/страницы,
счётчики, hidden/show, очистка при multiple selection/смене папки и shutdown.
Только scoped UIA; контрольные PNG и scenario.json — в TEMP/ArtifactDirectory.

Test-DocViewMessageRead.ps1 проверяет ручное read/unread для всех текущих
сотрудников --demo-substitution, mixed selection, общую историю и сохранение
выделения/счётчиков. -NativeKeys дополнительно проверяет Space в проверенном HWND:
прочтение и отсутствие обратного unread. -Automatic запускает --demo-auto-read:
пятиисекундный deadline, смена выделения, отсутствие повторного auto после ручного
unread и закрытие с ожидающим deadline. Синтетические данные только в памяти;
скриншоты и JSON-результат сохраняются в TEMP/ArtifactDirectory, вне Git.

Test-DocViewMailingLists.ps1 — синтетический UIA-сценарий create/edit/share/delete,
проверки обязательного имени, дубликатов, подтверждения удаления и закрытия
владельца с child draft. Запускает --demo. Не отправляет сообщений и не пишет SQL.
Артефакты в TEMP; пустой
PrintWindow checkpoint сам по себе не подтверждает визуальную корректность.

`Test-DocViewMessageSend.ps1` runs --demo composer UIA: directory/list selection,
create-list-from-checked, empty-send refusal, Send, SendAndDel, GotoNext and owned
shutdown with a nested editor. `-MissingRecipient` tests DIV-003 and preserved work.
No SQL or external messages; screenshot/report files stay in TEMP.
The SQL application's explicit `--stand-message-delivery` flag emulates only the
missing master launcher on the guarded synthetic dataset; it is never auto-selected.

`Test-DocViewNotifications.ps1` runs `--demo-notifications`: a simulated external
rename emits a real loopback UDP packet, WPF preserves document/message paging and
read state, and closing drains owned work. Foreground failure is reported separately;
semantic UIA may still run, but does not establish native activation. Artifacts stay
in TEMP. TimeProvider unit tests verify the approved 60-second scheduling without waiting.

`Test-DocViewArchive.ps1 -SqlNotifications -Configuration Release` runs the explicit
SQL notification mode on the guarded local stand without a native sender. It checks
normal archive navigation/shutdown, the unavailable-sender diagnostic and zero
registration rows. The IPv4 settings belong only to the child test process; no
machine/user environment or firewall settings are changed.

Test-DocViewSearchEditor.ps1 runs the complete B08 simulator editor/saved-query lifecycle with UI Automation, fixed restrictions, explicit overwrite/delete, found removal and owned work child shutdown. Screenshots remain in TEMP; see docs/features/search-validation.md.

`Test-DocViewSearchEditor.ps1` now runs under `Invoke-DocViewUiScenario.ps1` with
a 240-second overall deadline, finite per-action/state waits, last-action/state
reports and separately bounded failure diagnostics. The supervisor owns its worker
tree; it verifies the application executable and process creation time before
cleaning up any surviving application. `Test-DocViewUiScenarioTimeout.ps1`
deliberately stops progress at an open dropdown and verifies timeout failure and
process cleanup. Reports and screenshots remain in the supplied TEMP directory.
`-DeadlineKind Step` validates a stuck action independently of the overall
deadline. A new artifact directory is required. The UI driver's `close` posts
standard WM_CLOSE to the already validated process/window instead of trusting
WindowPattern.Close acknowledgement; the scenario must still assert actual
window/process termination. Screenshots and native input require an interactive,
connected and unlocked desktop. An accessible UIA tree can coexist with a black
PrintWindow result in a disconnected RDP session; this is not visual acceptance.
This harness check and functional GUI success do not establish legacy visual
parity; [legacy-ui-composition.md](../docs/legacy-ui-composition.md) defines the
mandatory current layout acceptance.

`Test-DocViewCatalog.ps1` checks B09 through the source shared tree/DocGrid,
Links popup and grouping/date dialogs with independent 240/35-second overall/step
deadlines. Geometry and PNG checkpoints accompany functional checks and owned
shutdown; matching the legacy runtime baseline remains a separate acceptance.
`Write-DocViewUiScenarioState.ps1` publishes shared JSON without excluding the
supervisor reader. `Test-DocViewUiScenarioState.ps1` verifies 200 writes while
that reader holds the file open. All outputs remain outside Git.

`Test-DocViewContent.ps1` checks B10 variants, actual loaded thumbnail pixels,
copy completion via UDP, independent windows and real CEF loopback rendering.
It also closes during pending HTTP and simulated rendering; actual process exit
is required. Metadata/codec are explicit demo adapters; production URLs are deferred.
`Test-DocViewNativeContent.ps1` verifies guarded local SQL metadata, real PDF/TIFF,
200-page lazy visuals, rotation/restoration, native worker exit and unchanged sources.
Both use an independent overall/per-step supervisor; screenshots/reports stay in TEMP.
Run separately from heavy suites. Details: [B10 validation](../docs/features/document-content-progress.md).

`Test-DocViewEditor.ps1` checks the real B12 inline editor with guarded local
synthetic SQL fixtures: PDF rotate/undo/redo, dirty-leave Cancel/Discard,
output-options cancellation and TIFF flip/navigation/delete/undo. Its independent
480/70-second overall/step supervisor treats an unclosed dialog or menu as a
failure. Success requires actual application/native-worker exit, clean logs and
unchanged source hashes. Run on the interactive desktop separately from heavy
suites; screenshots/reports remain in TEMP. Archive save, hardware GPU, broader
legacy visual parity are separate checks:
[B12 acceptance](../docs/features/document-editor-acceptance.md).
The scenario also creates/edits/deletes/undoes notes in PDF and TIFF, verifies
actual group-dialog cancellation, and measures the guarded 100 MB/200-page TIFF
editor with full-page cache explicitly off. Timing includes UI automation and
does not represent cold-disk throughput; realized visual count and process
memory are saved beside screenshots.
The full run also records a five-second idle CPU sample, acknowledged range-field
UIA input latency and actual exited editing-worker high-water counters from Debug
logs. These are not cold-storage, physical-keyboard or whole-application allocation
measurements. Context-menu closure uses the captured distinct owned popup HWND;
the script never traverses the destroyed popup peer or force-closes it to pass.
Use `-ViewsOnly` for the shorter supervised standalone/multi-view, native picker,
menu and stamp chooser regression. It reports this narrower scope explicitly and
still requires actual window/process exit and unchanged fixture hashes.

`Read-DocViewTiffFixture.ps1` is a bounded independent Windows WIC test reader,
used only for small private `docview-edit-native-*` TEMP fixtures. A test-owned
child-process deadline covers its decoding; it checks native TIFF output pixels,
page order and density independently of LibTiff.NET. It is not an application
codec or PDF/annotation interoperability proof.

`Test-DocViewTypeLookup.ps1` follows selected-types → three-section chooser →
return/cancel/OK, flags/duplicate removal and close of all nested owned windows.
It uses the same independent 240/35-second supervisor and 25-second state waits.
Screenshots/geometry accompany five workflow checks; matched legacy baseline is
still required. Run GUI timing checks separately from heavy imaging/test suites.


`Test-DocViewStamps.ps1` runs the real DSP pointer/Escape, SQL receipt, undo/redo
and signature-panel removal on unsigned synthetic PDF 125. `-RegularCatalog`
instead uses the actual ordinary chooser, selected-only artwork, placement and
current-rights revocation between selection and pointer submission. Run separately from
other GUI/SQL mutation scenarios. The independent 240/45-second supervisor and
parent-owned guarded cleanup handle unexpected forms and worker failures. Only
new actor-owned rows of the selected stamp kind for the exact fixture image may be removed; existing
signatures cause refusal. Source hash and actual process/worker shutdown are
required. Screenshots, results and cleanup receipt stay in TEMP. The optional
ordinary mode retains one named reusable synthetic catalog/ACL fixture as documented
in [stand rules](../docs/agent-reference/stand-data.md#ordinary-stamp-gui-fixture).
Original placement/removal triggers stay active; physical export and production
parity are not claimed. Exact ListItem selection avoids selecting the inner caption
Text element; owned dialog lookup handles Windows UIA nesting beneath its owner.
Editor scenarios use the actual legacy-shaped page and thumbnail context menus
for crop, notes, deletion and import. There is no alternate bottom action panel.
A page AutomationPeer supplies the keyboard Shift+F10 target; owned menu opening,
enabled item, invocation and actual dismissal are checked under the independent
scenario deadline. Both inline and standalone layout assertions reject the former
bottom panel/toggle. PDF/TIFF reverse-fragment, Escape and crop undo/redo are included.
The source toolbar uses one Apply action, editable page/scale combos and a compact
multiple-selection range field/menu. Page entry is confirmed by Enter; the final
200-page selection uses `1-200` without decoding all selected pages. Prepare is
an explicit page-menu action, separate from archive Save. Layout assertions also
reject extra Go/Apply buttons and format/colour/status instruction tooltips.

Combined-branch validation is orchestrated by
`validation/combined/Invoke-CombinedTests.ps1` (full unfiltered SQL/save opt-in run,
finite parent, raw TRX outside Git) and `validation/combined/Invoke-CombinedGui.ps1`
(serial existing scenarios, exact child exits, finite watchdogs). The shared
scenario command resolver uses actual source-style menus in the owned PID; lazy
message metadata is enumerated through ItemContainerPattern. See
[combined findings](../docs/audits/combined-validation/findings.md).

`validation/combined/Test-CombinedWebSelection.ps1` serves synthetic selection HTML
from one owned loopback helper. A finite readiness handshake delays JavaScript's
real HTTP/stdio callback until the rendered Chromium window is captured. Native
HWND enumeration finds only the owned selector; its authoritative returned caption,
actual selector closure, BrowserHost exit and normal owner exit are asserted.
Neither transport uses a production page or persists its capability.

`validation/main-workspace/Test-MainWorkspace.ps1` runs one connected owned
simulator workspace: real Work/Catalog/code-search/Found navigation, compact
page/rotation/zoom/variants, lazy thumbnail toggle, explicit copy event, message
paging/placements, owner-grant cancel/reopen, native splitter input, minimum
viewport fitting, native resize/maximize/restore and manual-profile reopen.
UIA screen points are translated to the existing native driver's outer-HWND
offsets. Geometry comes from actual child/pager bounds; a DockPanel has no peer.
Its unchanged independent supervisor has 360-second overall /35-second state bounds.
Optional `-BoundsOnly` runs just the affected extreme bottom drag, nonzero image
viewport and minimum-close/manual-intent check after a narrow layout change;
it does not stand in for the connected scenario or full test suite.

`validation/main-workspace/Test-WorkspacePropertiesReadOnly.ps1` uses the exact
existing synthetic SQL fixture guard and SELECT-only diagnostic queries. It
does not seed metadata/persons, edit ACL/credentials, apply properties or sign.
The existing application's session initialization contract stays unchanged.
It checks native PDF/signature surface/clean inline editor, Properties menu and
toolbar on the current authorized card, cancel/reopen and unchanged document125;
real root/decoder normal exit0. Supervisor bounds are240/35 seconds.
`Measure-WorkspaceWindowState.ps1` is diagnostic only, not a replacement PASS
for the historical maximize failure. All evidence stays in private TEMP; see
[A-DEV-03 validation](../docs/features/agent-a-main-workspace-validation.md).
