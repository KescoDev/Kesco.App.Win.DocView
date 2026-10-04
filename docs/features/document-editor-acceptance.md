# B12 acceptance ledger

Logic and desktop connections are implemented; acceptance now follows the
[inventory](document-editing-logic-inventory.md) and all linked feature assignments.
Builds and existing tests do not close these entries.

Performance instrumentation assignment (before code): when Debug diagnostics are
enabled, the existing one-shot transport reads Windows peak working-set/commit
and CPU counters once after actual worker exit, before disposing its retained
process handle. This includes short-lived preparation/output workers; no process
polling, timers, paths, request contents or new authority. Unsupported/failed
counter queries report unavailable; telemetry must not replace the native result
or original exception. Native contract: [GetProcessMemoryInfo](https://learn.microsoft.com/en-us/windows/win32/api/psapi/nf-psapi-getprocessmemoryinfo)
and [PROCESS_MEMORY_COUNTERS](https://learn.microsoft.com/en-us/windows/win32/api/psapi/ns-psapi-process_memory_counters).
A disposable stand probe verified post-exit counter availability. The real-worker
regression and complete heavy GUI run now verify these fields through the common
redaction pipeline; measured values and limits are recorded below.

| Area | Required evidence | Current status |
| --- | --- | --- |
| GPU display | CPU-only selection, cold probe, retry/teardown, real hardware permutation/scaling/performance | 42 selected GPU/CPU/imaging/process/architecture tests passed; QEMU has no exposed hardware GPU; hardware acceptance remains unverified |
| Page graph/history | Atomic batch, soft deletion/restore, order/import branch disposal, crop/axes, history budget | 14 DocumentEditingStateTests passed, including atomic annotation style/history and ordinal group identity |
| Notes | TIFF/PDF authoring, groups/visibility, opaque retention, independent native output reader | TIFF/PDF Cyrillic multiline note roundtrip and GUI CRUD/undo passed; PdfPig confirms Unicode PDF note/normal appearance, unchanged searchable/vector base; malformed TIFF opaque bytes pass through and forbid rotation, unrepresentable CP1251 text refuses output. Official Unicode17 bidi corpus and sampled native typography passed; embedded RGB24 DIB keep/D4/Burn/unsupported matrix passed; wider font/DIB profiles pending |
| Application owner | Access/baseline races, one queue/shared owner, source leases, cancellation, shutdown, stale revision | 15 DocumentEditingSessionTests and 9 DocumentEditingHostTests passed; actual synthetic SQL revision-conflict and current stamp-rights revocation GUI passed; production integration remains unverified |
| Native pipeline | Source prep/output/reopen, mixed formats, unsupported fidelity, source hashes, finite failure and cleanup | 38 native tests passed in focused runs. WIC independently confirms TIFF order/crop/rotation/DPI/pixels and embedded-image Burn color/transparency; literal source-format records verify exact Keep and all eight physical D4 transformations. PdfPig confirms PDF order/boxes/rotation/text/fonts/vector paths and note appearance metadata. Mixed/client raster conversion, grayscale/bilevel TIFF and DSP/ordinary stamp decode/transparency/recovery passed. Wider fidelity matrix pending |
| Core presentation | Selection/navigation/display/viewport, visible-only loads, dialogs, stale results, multi-view/inline guards | 13 geometry and 22 ViewModel tests passed: shared history/local selection, late-frame rejection, visible-only demand, resize coalescing, explicit retry, cancellation, note visibility/move/resize/stale drag, captured output masks/scopes, legacy range selection, detached dialogs/author filter, prepared receipt after passive publication and leave deadline without orphaning accepted work |
| DB stamps | Rights/catalog/placement/CAS/history, side effects and rendering receipts on synthetic stand data | 9 catalog, 8 Application commit and 4 rollback SQL tests passed: actual receipts, DSP duplicate/removal, geometry restore, exact artwork beyond 8 KiB, caption/rights/page/revision guards, dirty refusal, concurrency, cancellation and uncertain-write quarantine. Empty-catalog chooser load/cancel/closure GUI passed; five actual DSP and six ordinary-catalog pointer/SQL/history/removal/ACL-revocation/shutdown GUI checks passed |
| WPF GUI | Finite supervised actual completion, main/standalone editor, pages, notes, picker/menu/dialog cancellation, dirty leave | 21 full-run checks using actual legacy-shaped context menus, with no bottom action panel, plus nine earlier targeted views checks passed: PDF/TIFF note CRUD/undo, group dialog, 200-page TIFF, picker/menu, standalone clean/dirty closure, simultaneous shared history/lifetime, actual TIFF import/PDF preparation and empty stamp chooser. All-page busy-close/drain/Discard passed |
| Performance | Compressed 100 MB TIFF, bounded page/thumbnail allocations, idle work and input responsiveness | 116737622-byte/200-page TIFF passed: 8 realized rows, page-200 pixels, cache off; opening 5094 ms, page-200 workflow 5674 ms including automation. Idle UI CPU 0 ms/5014 ms; acknowledged UIA range-input p95 10.8923 ms; busy preparation query 60.205 ms. Actual exited output-worker peak working set 87068672 bytes/peak commit 58720256 bytes; cold storage, physical-keyboard latency and whole-app allocation profiling remain gates |

No acceptance entry grants archive save (B13), physical DB-stamp export (B14/B17)
or production parity. Full-page cache remains off. Hardware tests unavailable on
this stand must stay explicit limitations; simulator results are separate evidence.

## Recorded stand run — 2026-10-04

59 new B12 tests passed in focused runs (14 Domain, 24 session/host, 8 native,
13 display geometry). The native source/output readbacks use the same codec
pipeline and therefore do not establish independent fidelity acceptance.
The supervised GUI run completed PDF rotate/undo/redo, cancelled dirty leave,
cancelled output-options dialog, explicit discard, TIFF flip/page navigation/
delete/undo, actual application/worker exit and unchanged fixture hashes.
The initial GUI run exposed an invalid automation selector for a non-control
DockPanel; using the actual return button fixed the scenario, and the complete
rerun passed. Transient screenshots/report are outside Git in
`%TEMP%/docview-editor-ui-1141e8c00a59449faee90dbdd1166ad5`.
These are stand results, not a matched legacy screenshot or production proof.

Follow-up: 77 B12 tests now passed (the above 59 plus 8 ViewModel, 9 stamp catalog
and 1 independent WIC output test). WIC is a separate Windows test-only reader;
production remains platform-neutral through its imaging ports. The extended
nine-check GUI run passed in approximately 111 seconds, with artifacts in
`%TEMP%/docview-editor-ui-cb88fbb159f349e68d2fa20e9ca206de`.

That GUI expansion exposed a real `Window.VerifyNotClosing` failure when the
groups dialog's load had already completed: synchronous disposal reentered Close
inside OnClosing. Final closure is now posted/awaited through the Dispatcher;
the same unsafe pattern was corrected in stamp chooser and standalone editor.
The groups Cancel regression passed for both PDF and TIFF; the other two window
paths still need their own GUI acceptance. One intervening rerun failed the
startup automation wait although its diagnostic tree showed loaded enabled
rows; the harness now reacquires the HWND root and gates on the actual target
row instead of the unrelated Refresh action. It does not suppress dialog failures.

The 100 MB/200-page extension found that active-page navigation left thumbnails
scrolled to the beginning. Legacy explicitly uses EnsureVisible; the new lane
now schedules one coalesced destination ScrollIntoView on navigation/reordering/
show, without snapping back on passive render notifications or decoding every
intermediate page. The full ten-check rerun passed in approximately 141 seconds:
`%TEMP%/docview-editor-ui-71ab4b04aa244295ba94ddb8c34de089`.
`editor-performance.json` records UI working set 381210624 bytes and process peak
446758912 bytes; the observed surviving native worker used 75509760 bytes with
75563008 peak. This does not capture peaks of already-exited one-shot editing
workers. Application logs for document 119 show two active renders at 580/611 ms
and sixteen thumbnail renders at 276–333 ms, with successful metadata reads at
178/203 ms. GUI elapsed includes process launches/UIA, cached OS file reads and
thumbnail completion; it is not pure decoder latency or a cold-storage benchmark.
All windows/workers actually exited and all three fixture hashes remained exact.

Independent PDF/fidelity follow-up: 81 B12 tests now pass. Test-only PdfPig 0.1.16
independently verifies reordered/cropped/rotated prepared PDF pages, retained
glyph/font names/vector paths, no base rasterization, and the Unicode note's
separate normal appearance/rectangle/content. This is structural interoperability,
not a second rendered-pixel PDF comparison or a complete font/bidi corpus.
The existing TIFF/PDF roundtrip now uses multiline Cyrillic text. Additional
guards verify exact opaque malformed TIFF annotation preservation for unchanged
output, explicit refusal of its rotation, and refusal of text outside the captured
Wang CP1251 repertoire, with unchanged source hashes and no partial artifacts.
Byte-identical passthrough initially exposed a test resolver assumption: a source
copy and prepared output can share a hash. The test now identifies a newly created
fixture file plus the output hash; it never substitutes the source as output proof.

Standalone follow-up: the complete thirteen-check GUI run passed in approximately
184 seconds (`%TEMP%/docview-editor-ui-c62b2d6b1da14fb1831179eda37b432b`).
It opened the independent document/editor windows, rotated/undid and actually
closed the clean editor, reopened it, cancelled the real native file picker and
thumbnail menu, then verified dirty-close Cancel and Discard. Every owned window
and worker exited, with unchanged fixture hashes. This covers the standalone
deferred-close fix; stamp chooser and simultaneous multi-view remain separate cases.

SQL follow-up: four new stamp tests plus eight existing signature/substitution
regressions passed on the guarded localhost stand. Historical restore initially
failed: the managed contract allowed original positive Zoom/requested angle,
but the provider's SQL still enforced initial 100/0. The explicit restore flag is
now passed into that same guarded transaction. Initial placement remains 100/0;
original triggers still choose the actual angle (NULL for DSP, randomized for
ordinary stamps). Exact 9000-byte artwork comparison detects a last-byte change;
caption padding, revoked rights, changed baseline/rotation and invalid page reject
without insertion. This brings focused new B12 acceptance to 85 tests.

All setup and mutations roll back. Catalog setup uses one-row SqlBulkCopy with
constraints checked and without FireTriggers for dbo.Штампы only: its original
administration trigger hardcodes two historical Windows logins. This is a test
fixture, not catalog-administration parity. Placement/deletion use the unchanged
original signature triggers; no schema, trigger definitions or credentials changed.

Further acceptance: 103 new focused B12 tests pass. Eight Application stamp tests
cover known-geometry restore without decoding, late cancellation after confirmation,
lost/malformed receipts, quarantine and explicit reconciliation, concurrent Busy,
dirty-owner refusal and changed-source cancellation. These use deterministic ports;
they do not replace the four real SQL cases above. Four native cases combine a
client BMP, archive TIFF and cropped vector PDF into ordered TIFF/PDF outputs,
retain source hashes, preserve PDF text/vector content and independently read
TIFF page dimensions. Explicit grayscale/bilevel TIFF has the requested sample
depth and original DPI. Six further Core tests cover detached dialog cancellation,
invalid text, stale captures, checked output masks/original targets, current-author
visibility and one-action note resize/undo. No archive save is implied.

`Test-DocViewEditor.ps1 -ViewsOnly` completed all seven targeted checks in 39 seconds
(`%TEMP%/docview-editor-ui-cb925b91f76a4bbbb82a713e14f81af7`),
including simultaneous inline/standalone shared undo and independent lifetimes,
reopening, picker/menu cancellation, dirty Cancel/Discard, empty stamp chooser
load/cancel and real process exit. Earlier attempts reached the shared-state
assertions but UIA Invoke on the background child raised ElementNotEnabled despite
its reported enabled state. Waiting for enabled alone did not resolve it; explicitly
activating the intended child before reopening did. This is an automation adjustment,
not a claimed application defect fix. The targeted option retains the same external
supervisor, deadlines, source hashes and process cleanup, and reports ViewsOnly=true
instead of claiming a repeat of the full native/notes/performance run.

Client-raster follow-up: 107 focused B12 tests now pass. Four additional native
cases convert explicit-density JPEG and baseline RGB8 PNG into rotated TIFF/PDF,
independently verify dimensions/DPI or PDF image resources, and retain source hashes.
The initial Skia-generated PNG was outside the current strict native feature gate;
the passing PNG fixture explicitly writes RGB8/pHYs/IDAT. This does not extend the
production PNG profile/precision/transparency contract or claim all PNGs are writable.

Eight targeted GUI checks subsequently passed in 44 seconds, including choosing
the real guarded TIFF in the native picker, importing all three pages into the PDF,
navigating to page six, preparing native output while remaining dirty, and undoing
the whole import/invalidation in one action. The common file dialog reuses IDs
for different control types; the finite external automation driver now supports
an explicit Edit/ComboBox/Button selector to avoid ambiguous matches. Archive
save remains untested and no source bytes changed.

Close-deadline regression: a suspended import proved that PrepareLeaveAsync ignored
its caller's cancellation while awaiting accepted command completion. The await now
observes the supplied token without cancelling/discarding those commands or releasing
their owner. The view remains attached, restores its resolving state and can review
the eventual imported draft. All 24 focused ViewModel/host tests passed after the
fix, including the previously failing test. Three additional native stamp cases
confirm the embedded DSP hash, 223x112 geometry and recorded density, white versus
bottom-left transparency, safe malformed input, cancellation and subsequent recovery.
Focused new B12 acceptance now totals 111 tests.

Typography follow-up: 24 additional tests passed (135 focused B12 tests total),
including 861948 official Unicode17 bidi cases inside two conformance tests and
22 wrapper/native typography checks. See annotation-text-layout-assignment.md for
scope and measurements; this is not font/GDI/independent PDF pixel parity.

Nine targeted GUI checks passed in ~65 seconds after fixing two harness defects:
navigation completion must include Prepare enabled, and UIA selected rows are read
through SelectionPattern.Current.GetSelection(). All 200 metadata rows were selected
and rotated; close was requested while native preparation remained busy, then waited
for completion and explicit Discard. Windows and decoder processes actually exited;
source hashes remained exact. Earlier foreground refusals ended without sending input;
the user subsequently confirmed the session was free and unlocked.

Legacy layout follow-up: the complete 19-check supervised GUI run passed
in ~227 seconds after the compact-toolbar correction. Artifact: %TEMP%/docview-editor-ui-c8601adf552b4ea685278b6ac9fe176b.
Actual inline/standalone bounds and original icons, PDF/TIFF note CRUD/undo, groups,
output dialog, lazy 200-page navigation, shared views, file picker/menu cancellation,
actual mixed import/preparation and busy-close of all 200 rotated pages were checked.
All owned windows/workers exited, all source hashes remained exact and no error/critical
application logs were found. Final all-page selection now waits for the active-page
transition to enable Rotate; the preceding attempt correctly refused a disabled control.
The UI launcher also preserves the original operation outcome when a redirected TEMP
file remains locked during cleanup; it does not mask an operation timeout with deletion.
Matched loaded-document legacy/high-DPI pixel comparison remains unverified.

DSP GUI follow-up: five supervised checks passed in ~31 seconds on guarded local
synthetic PDF 125. Artifact: %TEMP%/docview-stamps-ui-6c8498cb1d564f53a925b009c01b983c.
The real pointer preview and committed overlay were inspected; Escape cancelled
without writing, placement returned an actual SQL identity, undo removed it, redo
restored the same actor/page/position/zoom with a new identity, and the signature
panel removed the actor-owned DSP. Non-message history currently refreshes the
archive and clears its card; the scenario explicitly reselects the surviving row.

Two GUI defects were corrected: the transient pointer Grid now exposes an
accessibility peer; the main window gives pointer cancellation priority over its
global Escape handler, preserving the displayed document. Actual application and
native-worker exit, no error logs, zero remaining fixture signatures and unchanged
source SHA256 were verified. Cleanup is independently owned by the parent supervisor,
scoped to new DSP identities on the guarded fixture, and uses original SQL triggers.
This is not ordinary-catalog pointer coverage, physical stamped export or production parity.
User-directed composition correction: the additional bottom action panel and its
toolbar toggle were removed. Source InitializeComponent leaves only information/
progress below the viewport; crop and notes belong to BuildPagePanelContextMenu,
while deletion/order/import belong to BuildThumbnailContextMenu. Existing commands
are now reached through those actual context menus. The temporary Prepare action initially
sat in the upper document group; the final source correction below moves it into the page menu. Both editor
hosts reject the former panel/toggle in GUI layout assertions. No legacy code changed.

The complete 21-check run passed in ~293 seconds after this correction:
%TEMP%/docview-editor-ui-7707616b0a3643859408ec54ff1c24a2.
It includes reverse-fragment/Escape/crop/undo/redo in PDF and TIFF, note CRUD via
context menus, thumbnail deletion and real import, group/picker/menu cancellation,
shared inline/standalone windows and busy-close of 200 rotated TIFF pages. All own
processes exited, source hashes stayed exact and no error/critical logs occurred.
The preceding 21-check run before removing the panel also passed, but is not evidence
for the final visual layout. Global Escape now defers to the focused inline editor,
whose surface clears local gestures even with toolbar focus; it does not clear the card.

Three additional portable fragment tests passed: PDF fractional reverse selection
and one crop history entry, zero-area/cancel without mutations, outside endpoint
clamping and stale intent rejection on navigation. All 18 focused editor ViewModel
tests passed; total focused B12 acceptance is now 138 tests. Focused format/verify
and whole Release build passed with zero warnings/errors. Hardware GPU, wider
fidelity/performance gates and archive Save remain outside these results.

Full-source toolbar correction: one Apply action with two pre-captured scopes,
editable page/scale combos, range field/menu with the original 11x13 arrow and
fragment toggle. The extra Go, Apply and percentage fields are removed. Prepare
is explicit in the page menu; an unavailable archive rename action is omitted.
Format, colour and the short footer have no new instruction tooltips. Core range
tests cover clamping, overlaps, malformed input, removed pages and stable active
page/history; the output dialog retains original targets despite later selection.

The final-layout attempt reached real mixed output, but its prepared status was
overwritten by passive state publication. Native preparation itself completed in
865 ms; the owned supervisor reported failure and cleaned up. A new regression
test reproduced this before the fix, then passed after retaining still-valid
preparation evidence during same-graph publications; undo/revocation still invalidate
it. All 46 focused session/host/ViewModel regressions passed (22 ViewModel cases),
bringing focused B12 acceptance to 142. The earlier thumbnail test now waits for
the actual newer projection before requesting its viewport, as the UI does.
Final-layout full GUI completed all 21 checks in ~295 seconds:
`%TEMP%/docview-editor-ui-9c8dce07686741af8dada4ef445071ba`.
Inline/standalone screenshots were inspected. Native mixed preparation, its
status after passive updates and one-action undo now pass; the actual range field
and Enter select all 200 metadata pages. Close during preparation through explicit
Discard took 10792 ms; owned windows/workers exited, source hashes were exact and
no Error/Critical logs occurred. Full-page cache stayed off. For the 116737622-byte
TIFF, opening took 5280 ms and page-200 navigation 5490 ms including automation;
8 rows were realized. Observed UI working set/peak: 408633344/503648256 bytes;
the surviving worker: 74952704/75497472 bytes. This does not capture exited
editing-worker peaks, cold storage or independent PDF pixel/hardware-GPU parity.

Embedded-image/ordinary-stamp follow-up: 14 new real-worker cases passed (156 focused B12 tests total). The combined 55-case native/catalog/rollback-SQL/architecture run passed with no skips in 45 seconds. RGB24 Wang Keep retains every original byte; eight physical transforms have literal expected bounds/rotation and preserve DIB/reserved/group/index bytes. WIC independently confirms Burn colors and bottom-left transparency. Unsupported compression/huge dimensions/truncated rows refuse preview/Burn without output leaks; unsupported TIFF→PDF Keep does not discard the embedded resource. Six ordinary-stamp GUI checks passed (~46 s), including actual current-rights revocation; screenshots inspected and zero-signature/source-hash cleanup verified. Wider DIB/font profiles and performance limits remain explicit, with no production parity claim.

Source-conflict follow-up: five finite GUI checks passed (~33 s), artifact
`%TEMP%/docview-editor-conflict-ui-28911f023b2b4d818700ce73834febcc`. An actual
conditional synthetic description UPDATE with original triggers active invalidates
the full captured revision. The next mutation freezes the editor and retains its
dirty draft; Cancel retains the owner, explicit Discard drains it, and reopen gets
fresh history. Owned app/workers exit; parent cleanup confirms exact description
restored and source hash unchanged. Audit timestamps may advance; no whole-DB
restore or production conflict parity is claimed. Conflict screenshot inspected.

## B12 supported-capability stand acceptance — 2026-10-05

The complete 22-check GUI passed in approximately258 seconds:
`%TEMP%/docview-editor-ui-f6ee189e160c49d38a6b86d4eee37cf7`.
All source hashes remained exact and all owned processes exited. A prior run
failed while traversing a disappearing UIA popup; the failure screenshot showed
the menu already closed and crop recorded. The harness now captures the distinct
owned popup HWND while open and verifies its actual hidden/destroyed state after
Invoke/Escape. It does not force-close menus or suppress scenario failures.

157 focused B12 cases have passed, including the additional real exited-worker
counter/redaction case. The 18-case diagnostics/compliance/architecture/process
regression passed with no skips. The final heavy run records UI working set
382586880 bytes and its observed process peak486195200 bytes. Short-lived native
output-worker peaks are now actual Windows high-water counters, not surviving-
worker samples. They do not measure managed allocations or simultaneous total
application peak. Idle CPU reflects Windows counter resolution; input is UIA
SetValue/read acknowledgement, not physical keyboard-to-paint latency.

B12.01/.02 are StandVerified for the documented admitted format/annotation
profiles and CPU fallback. Unsupported profiles explicitly refuse processing,
rather than silently losing content. Remaining wider font/DIB and independent PDF
pixel corpus, hardware GPU, cold storage and production permission/visual checks
are named B20/production gates. Archive save/checkpoint belongs to B13, physical
DB-stamp export to B14/B17. These boundaries do not assert overall migration done.
