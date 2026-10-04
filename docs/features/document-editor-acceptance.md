# B12 acceptance ledger

Logic and desktop connections are implemented; acceptance now follows the
[inventory](document-editing-logic-inventory.md) and all linked feature assignments.
Builds and existing tests do not close these entries.

| Area | Required evidence | Current status |
| --- | --- | --- |
| GPU display | CPU-only selection, cold probe, retry/teardown, real hardware permutation/scaling/performance | 42 selected GPU/CPU/imaging/process/architecture tests passed; QEMU has no exposed hardware GPU; hardware acceptance remains unverified |
| Page graph/history | Atomic batch, soft deletion/restore, order/import branch disposal, crop/axes, history budget | 14 DocumentEditingStateTests passed, including atomic annotation style/history and ordinal group identity |
| Notes | TIFF/PDF authoring, groups/visibility, opaque retention, independent native output reader | Real TIFF/PDF authored note output/reopen passed as two of eight native tests; broader fidelity and independent reader pending |
| Application owner | Access/baseline races, one queue/shared owner, source leases, cancellation, shutdown, stale revision | 15 DocumentEditingSessionTests and 9 DocumentEditingHostTests passed with deterministic ports and real Application queue/access; production SQL rights separately pending |
| Native pipeline | Source prep/output/reopen, mixed formats, unsupported fidelity, source hashes, finite failure and cleanup | 8 EditingNativeWorkerTests passed with real isolated workers; TIFF transformed output/reopen and unchanged originals verified by same pipeline; independent reader and wider fidelity matrix pending |
| Core presentation | Selection/navigation/display/viewport, visible-only loads, dialogs, stale results, multi-view/inline guards | 13 EditorDisplayGeometryTests passed; event-driven viewport and remaining ViewModel scenarios pending |
| DB stamps | Rights/catalog/placement/CAS/history, side effects and rendering receipts on synthetic stand data | New tests pending |
| WPF GUI | Finite supervised actual completion, main/standalone editor, pages, notes, picker/menu/dialog cancellation, dirty leave | Test-DocViewEditor.ps1 passed seven inline-editor checks on guarded synthetic SQL fixtures with real PDF/TIFF; notes, standalone/multi-view, picker and busy-close scenarios pending |
| Performance | Compressed 100 MB TIFF, bounded page/thumbnail allocations, idle work and input responsiveness | New editor measurements pending |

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
