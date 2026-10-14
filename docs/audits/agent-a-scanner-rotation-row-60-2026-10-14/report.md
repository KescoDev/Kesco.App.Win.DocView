# Agent A — A60 scanner / page rotation / row selection

Branch: `codex/agent-a-60-2026-10-14`. Base/task `7b719d36`, inherited product `6e94865c`. Original submission product/helper `83ebb9266d6c0955149f2a9af635833701fb4336`, tree `1cb4c7c869b75d277f0f82ebdce939245c24013e`; original product commits `a458487f`, `19f69f8c`, `83ebb926`. The review-fixes checkpoint below supersedes that submission. No integration merge or publication.

## Review fixes — R60-A01 / A03 / A02

Coordinator task `621feb40`. Current product pin **`c4c0b6a55632329e9f77c097f0242fc752c69e4f`**, tree **`59c9b206580173442b68587a9b589fb4df6c2ab9`**. Final executable helper pin **`3f287ab6032c4feb931c5444a189d2d926d20745`**, tree **`047d80599bc5f2c1f21318c264d80c61801bcfb9`**. `src/` and affected unit-test sources are identical between these pins; each receipt records its actual execution snapshot. Regression/seam commits `444af0e1`, `dda5d2c7`; fixes `c4c0b6a5`; helper synchronization `806ff345`, `3f287ab6`. The normal directory deadline remains 40 seconds; internal I/O/deadline boundaries let the WPF probe hold a directory read and use a 150 ms test deadline without changing product defaults. Canonical cache limits remain **16 MiB / 64 entries**; visible rows remain bounded at 128. No row-helper redesign.

**R60-A01:** navigation no longer cancels the scanner directory owner. Explicit source replacement/refresh and shutdown retain their cancellation/drain paths. A configured root has a stable directory identity immediately, so selecting it while discovery is pending does not manufacture an extra path root or rebind its selection during file admission. Returning to Work/Found/catalog clears the old filesystem selection, preventing a late metadata notification from selecting that old root again. Actual WPF proof holds the directory read *after* path resolution, selects another scanner and then Work, releases the read, and observes the complete nested tree without F5 or replacement of the selected list. Additional checks replace sources while an old reader ignores cancellation, verify late snapshots are rejected, and close with a held cancellable directory read.

**R60-A03:** a superseded/shutdown cancellation exits silently; a current folder deadline clears the old rows/action targets only after the navigation guard permits transition. The current selected path remains the recovery target and the status explicitly says its read timed out. A refused guard restores the prior path and configured scanner tree selection while retaining the previous folder session. Checks start with populated A, time out B at 150 ms, verify tree/grid/error/action identity, recover B with F5, select A successfully, inject a rejecting draft guard and verify retained ownership, then release a delayed old cancellation after a newer selection. The guard callback is injected; this is not a real edited user document or a hardware-input proof.

**R60-A02:** the LRU stores only canonical stored-orientation rasters. A ready row with zero temporary offset can restore that canonical raster after eviction. All other angles are derived directly from canonical pixels and are retained by the visible row, never used as a new canonical source. If only a reduced derived frame survives, one targeted canonical decode is allowed. Full-size 240×320 tests with 128 rows prove exact original dimensions/pixels after four turns and right/left, TIFF/PDF and stored angles 0–3, unchanged neighbor identities, unchanged data-reader counters and bounded bytes. A second eviction while a rotated row survives proves exactly one targeted decode, zero additional data reads, and lossless return to the original pixels. Small asymmetric-pixel and shared-cancellation59 tests remain in the affected suite.

**Before:** [review-before.json](review-before.json) contains the actual failed WPF assertions for discovery and timeout at `444af0e1`, plus the corrected full-size regression at `dda5d2c7`: 106 inherited cases passed and all 8 new TIFF/PDF cases failed with **240×320 expected / 180×240 actual**. An initial PDF fixture incorrectly used Pixels rather than PdfPoints; it was corrected before recording this eight-case result. Expected-failure processes exited with code 1 and drained without forced cleanup. Further GUI checks exposed the related stale root selection described above; those were fixed before the final checkpoint.

**After:** final Managed and Native affected suites each pass **115/115**, zero failed/skipped. The final GUI receipts and complete check names are in [review-after.json](review-after.json); they are retained in Git rather than only TEMP hashes. `report.json` gives exact source/helper hashes and local artifact pointers. Historical 106/106 and 35-check results below describe the original submission, not review acceptance. Production domain SQL/UNC, actual user documents and hardware input remain unverified. No B menu hooks were delivered/imported at this checkpoint; combined menu/integration acceptance remains with the coordinator.

| Current validation | Result |
|---|---|
| Native WPF build | PASS; inherited CS9124 in ManagementFilters on rebuild |
| Managed affected tests | 115/115, 0 failed/skipped |
| Native affected tests | 115/115, 0 failed/skipped |
| Legacy actual WPF | 35 existing + 10 discovery + 10 timeout/guard = 55 PASS |
| Light actual WPF | 35 existing + 10 discovery + 10 timeout/guard = 55 PASS |
| Dark actual WPF | 35 existing + 10 discovery + 10 timeout/guard = 55 PASS |

[Intermediate failed receipts](review-intermediate.json) are retained and excluded from these PASS counts. The probe initially checked idle booleans while a directory intent could still be queued, and inspected guard restoration before the outer async tree-selection handler resumed. It now waits for reader admission, the captured intent and the dispatcher visual continuation. The final receipts explicitly show tree restoration **false before that continuation / true after it in all three themes**, one guard call, retained folder identity/100 rows on refusal; the timeout case has zero rows, the selected B identity and a completed task. No product source was changed for these probe synchronization fixes.

**STAND_RELEASED** after final checks: all owned processes drained normally, no forced cleanup, all per-invocation session mutexes returned, no held global guard. Await coordinator review; no further merge or publication was started.

## Original A60 implementation and evidence

## A60-01 — Scanner is a folder in the actual main tree

Cause: external scanner entries were still intercepted as commands, startup did not install their directory metadata, and folder source kind depended on the previously opened list. Refresh could discard the selected descendant and loaded file pages. Tree reconciliation after deleting a selected node could automatically select its parent and start a competing folder load.

`MainWindow.cs/Scanner57.cs/Startup.cs/FileFolders.cs` now initialize all configured sources eagerly, independently of workspace readiness, as directory-only metadata. A slow resolver does not disable the main navigation. The task is owned, cancelled and joined during shutdown; a stale startup resolver cannot replace a newer scanner revision. Configured root selection loads its immediate files; expansion does not open a command or change the list. Friendly captions retain internal path identities and multiple independent sources. Directory selection cancels/drains the preceding owner and publishes only the latest intent. F5 retains the folder session, loaded page count, sorting and stable directory identities. Missing source selection clears stale files with an explicit status; F5 can recover that same identity. Recursive watcher reconciliation preserves selection and suppresses automatic parent navigation on node removal. Removed selected directories clear their files.

Actual WPF proof uses three configured private local roots: root with 205 TIFF file entries, child/deep folders, an empty folder, second independent source and initially missing source. First 100 and subsequent 200 file entries remain bounded; Root F5 retains the paged list and scroll. Watcher add/delete, latest folder selection, missing source and recovery are checked against the actual tree/file grids. No image contents are read during directory discovery. Enumeration remains finite: sequential directory traversal, existing 10,000-directory safety bound, cancellation/deadline and explicit partial status.

Legacy reference: `C:\docView_migration\docView_old\Kesco.App.Win.DocView\FolderTree\FolderNodes\PathNodes\ScanerNode.cs`, constructor (root title versus directory name), `CreateRoot`, `LoadSubNodes`, `LoadDocs`; the latter calls `DocGrid.LoadScans(Path, clean)`. Legacy lazily enumerated children and chose its first configured server; eager discovery and independent multiple sources follow the current user/task contract rather than claiming those extensions existed in legacy.

## A60-02 — Only the selected page's thumbnail rotates

Cause: Preview applied a temporary page offset to the full frame, but thumbnail demand always passed zero. WPF also included the current full-frame angle in the whole-lane viewport identity, causing broad invalidation.

`PreviewViewModel.PageRotation59.cs/Session.cs`, `ViewportThumbnailViewModel.cs`, `ThumbnailRasterRotation60.cs` and WPF `ThumbnailLane.cs` now capture immutable per-page offsets. Prepared stored rotation and temporary page offset each apply once. Only the affected row/rendition changes; neighbors retain the same raster objects. Cached base raster pixels are rotated with bounded memory; a still-realized raster also works after LRU eviction. The lane retains its source identity. Stale/cancellation-ignoring work checks the current requested page angle before publication. No SQL or file-save mutation is added. Base-only thumbnail purpose is retained; the full-page overlay renderer is unchanged.

Regression proof: TIFF/PDF × stored angles 0–3; left/right/four turns; visible viewport exit/reentry; separate windows sharing prepared content; explicit new revision; old decoder ignoring cancellation; 128 visible rasters exceeding the 64-entry LRU. Asymmetric pixel markers prove orientation rather than only an angle counter. Prepared content reader counts do not increase on navigation/rotation; thumbnail decode counts do not increase for ready rasters, including the evicted-cache case. Existing ImageDisplay59 tests cover shared preparation cancellation, image invalidation, variant return and actual worker TIFF/PDF routes. Actual WPF GUI checks full frame and the realized target Image bitmap simultaneously, with unchanged neighbor frame identity.

Legacy reference: `Forms\MainFormDialog.cs`, `UpdateCommand_Rotate` and document-control virtual rotation/save availability. The detailed legacy image-control implementation resides outside this app source. No claim is made that its internal cache algorithm is reproduced. The page-local display and unchanged save semantics are the current acceptance contract.

## A60-03 — Row input without cell focus or viewport jump

Cause: `SelectionUnit.FullRow` alone does not prevent DataGridCell focus/CurrentCell scrolling. WPF's cell mouse handler runs even for handled mouse events; applying a custom selection gesture and then native selection would toggle twice.

Reusable `DocumentRowSelection60.Apply` rejects cell keyboard focus while keeping grid focus. Native FullRow selection owns mouse Ctrl/Shift/drag; the helper owns logical keyboard row navigation, preserves the horizontal track, and maintains a row anchor/cursor. Right-click on selected rows retains multi-selection; an unselected row is selected before its context menu. Interactive row controls and editable grids are excluded. SelectedItem updates preserve picker bindings. No theme or B menu implementation is changed.

Installations: `DocumentGridPresentation` (main Work/Found/catalog/shared/file hosts and Incoming), `FoundSearchWindow`, `SearchDocumentPickerWindow`, `SimilarDocumentsWindow`, `DocumentSaveTargetWindow` target/image grids and `LegacyLaunchChoiceWindow` document chooser. `DocumentLinksWindow`/`DocumentWorkWindow` use ListBox item selection. Editable output names/page ranges/checkbox grids, property/rights/settings/lookup tables and form contract/type choices retain their existing semantics. Additional narrow A-owned picker paths were declared in the handoff before editing.

Actual WPF proof clicks realized cells in a grid wider than the viewport at horizontal offset 250 and another column in the same row; both scroll offsets remain stable and cell focus is absent. Down/Home/End/PageUp, anchored multi-selection and selected-row right-click are checked. Modifier selection is explicitly injected through the helper; no hardware-input or every-secondary-window runtime claim. Legacy/Light/Dark use the same helper semantics. Other keyboard/context/double-click handlers remain available; they are not all separately replayed with hardware input.

Legacy reference: `Grids\DocGrid.cs` constructor `MultiSelect = true` and `LoadScans`, plus the `Grids\Grid.cs` row-selection wrapper. The unrelated editable/property cell tables are excluded. WPF causal source: [DataGridCell mouse/focus handler](https://raw.githubusercontent.com/dotnet/wpf/main/src/Microsoft.DotNet.Wpf/src/PresentationFramework/System/Windows/Controls/DataGridCell.cs) and [DataGrid CurrentCell scrolling](https://raw.githubusercontent.com/dotnet/wpf/main/src/Microsoft.DotNet.Wpf/src/PresentationFramework/System/Windows/Controls/DataGrid.cs).

## Validation and evidence

All commands run through `tools/validation/scanner-rotation-row-60/Invoke-Checks.ps1`, finite 300-second owned-process supervisor, hidden launcher, unique session-local mutex, private TEMP artifacts. Tests: `-Mode Tests -Backend Managed|Native`; GUI: `-Mode Gui -Backend Native -Theme Legacy|Light|Dark`. Native GUI builds the actual WPF project and probe, with zero build warnings/errors in the final Legacy run. No Full/soak, production writes, publication or external agent launch.

Final results and artifact paths, source SHA256 manifest and release/process evidence are recorded in `report.json`. Screenshots reside in each GUI artifact directory (`rotation-and-row.png`, `scanner-partial.png`, `scanner-recovered.png`). The initial final-Legacy attempt exposed the tree-parent race and is retained as failed evidence, not counted as PASS. The corrected final-pin run proves its repair. All successful owners finish normally without forced cleanup; their mutexes are returned. DatabaseActivity.ActiveCount is zero and global wait cursor is absent on GUI shutdown.

| Final-pin run | Result | Observed owned processes | Release |
|---|---|---:|---|
| Managed focused tests | 106/106, 0 failed/skipped | 39 | normal / mutex returned |
| Native focused tests | 106/106, 0 failed/skipped | 53 | normal / mutex returned |
| Native WPF Legacy | 35 checks PASS | 7 | normal / mutex returned |
| Native WPF Light | 35 checks PASS | 10 | normal / mutex returned |
| Native WPF Dark | 35 checks PASS | 4 | normal / mutex returned |

Dark screenshot was visually inspected: row highlight without a cell focus rectangle, partially scrolled wide list, friendly independent scanner captions, landscape rotated current thumbnail/full frame and portrait neighbors. Frames are synthetic, not evidence of real document readability. **STAND_RELEASED**: no A60 GUI owner or held guard remains.

## Boundaries / remaining acceptance

No A60 independent product work is deferred to B. The contract for B's menu hooks is in `docs/handoffs/agent-a-60/list-and-scanner-contract.md`; no hook patch has been delivered at this checkpoint, and no moving B product files were imported. Combined integration/menu validation follows coordinator review. SignalR investigation belongs to B and remains outside this result.

Production SQL Profiler, domain UNC/ACL behavior, real user images and hardware input are **NOT_VERIFIED**; fixture zero-reader counters and local WPF/watchers are not production parity. Inherited live SQL/SignalR gates are not closed here. Protected `DocumentEditingHostService.cs` was neither read, modified nor hashed: Git blob metadata remains `abf9a00dd0f61be53ee2f8530d805368d6b83e76`. Root untracked host file, `tools/validation/merge-only-09/` and the earlier preservation stash remain untouched. SQL120, shared-preparation cancellation59, write preflight, base-only thumbnails, fax pause, panel-local wait, SingleInstance, main-close minimization and publication profile are preserved.
# Menu-host continuation checkpoint

14.10.2026: independent A60 menu hosts implemented and pushed; final menu integration awaits B consumers.
See [menu-hosts-report.md](menu-hosts-report.md) for exact pins, 19 focused tests, 13 GUI checks and remaining gates.
This continuation does not replace or broaden the previously accepted scanner/rotation evidence above.
