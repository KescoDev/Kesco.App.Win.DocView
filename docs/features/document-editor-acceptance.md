# B12 acceptance ledger

Logic and desktop connections are implemented; acceptance now follows the
[inventory](document-editing-logic-inventory.md) and all linked feature assignments.
Builds and existing tests do not close these entries.

| Area | Required evidence | Current status |
| --- | --- | --- |
| GPU display | CPU-only selection, cold probe, retry/teardown, real hardware permutation/scaling/performance | 42 selected GPU/CPU/imaging/process/architecture tests passed; QEMU has no exposed hardware GPU; hardware acceptance remains unverified |
| Page graph/history | Atomic batch, soft deletion/restore, order/import branch disposal, crop/axes, history budget | 14 DocumentEditingStateTests passed, including atomic annotation style/history and ordinal group identity |
| Notes | TIFF/PDF authoring, groups/visibility, opaque retention, independent native output reader | Real TIFF/PDF authored note output/reopen and GUI create/edit/delete/undo passed; Core local visibility/move/stale-drag tests passed. Broader opaque/Unicode/font and independent note fidelity pending |
| Application owner | Access/baseline races, one queue/shared owner, source leases, cancellation, shutdown, stale revision | 15 DocumentEditingSessionTests and 9 DocumentEditingHostTests passed with deterministic ports and real Application queue/access; production SQL rights separately pending |
| Native pipeline | Source prep/output/reopen, mixed formats, unsupported fidelity, source hashes, finite failure and cleanup | 9 EditingNativeWorkerTests passed; separate Windows WIC reader confirms TIFF output order/crop/rotation/DPI/all pixels. PDF independent text/resources and wider fidelity matrix pending |
| Core presentation | Selection/navigation/display/viewport, visible-only loads, dialogs, stale results, multi-view/inline guards | 13 geometry and 8 ViewModel tests passed: shared history/local selection, late-frame rejection, visible-only demand, resize coalescing, explicit retry, cancellation, note visibility/move/stale drag. Remaining dialogs/output/interaction matrix pending |
| DB stamps | Rights/catalog/placement/CAS/history, side effects and rendering receipts on synthetic stand data | 9 DocumentStampCatalogTests passed with simulated provider ports: disabled rows, selected-only artwork, permission/source races, malformed data, cancellation/deadline. Placement/CAS/SQL/chooser GUI pending |
| WPF GUI | Finite supervised actual completion, main/standalone editor, pages, notes, picker/menu/dialog cancellation, dirty leave | Ten inline-editor checks passed, including PDF/TIFF note CRUD/undo, group-dialog cancellation and 200-page TIFF navigation. Standalone/multi-view, picker and busy-close scenarios pending |
| Performance | Compressed 100 MB TIFF, bounded page/thumbnail allocations, idle work and input responsiveness | 116737622-byte/200-page TIFF passed: 8 realized rows, page-200 pixels, CPU, full-page cache off; opening 4643 ms, last-page workflow 5304 ms including automation. Idle/input latency and peak of short-lived editing workers remain unmeasured |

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
