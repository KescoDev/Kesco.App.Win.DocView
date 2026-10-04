# B12 acceptance ledger

Logic and desktop connections are implemented; acceptance now follows the
[inventory](document-editing-logic-inventory.md) and all linked feature assignments.
Builds and existing tests do not close these entries.

| Area | Required evidence | Current status |
| --- | --- | --- |
| GPU display | CPU-only selection, cold probe, retry/teardown, real hardware permutation/scaling/performance | 42 selected GPU/CPU/imaging/process/architecture tests passed; QEMU has no exposed hardware GPU; hardware acceptance remains unverified |
| Page graph/history | Atomic batch, soft deletion/restore, order/import branch disposal, crop/axes, history budget | New tests pending |
| Notes | TIFF/PDF authoring, groups/visibility, opaque retention, independent native output reader | New tests pending |
| Application owner | Access/baseline races, one queue/shared owner, source leases, cancellation, shutdown, stale revision | New tests pending |
| Native pipeline | Source prep/output/reopen, mixed formats, unsupported fidelity, source hashes, finite failure and cleanup | New tests pending |
| Core presentation | Selection/navigation/display/viewport, visible-only loads, dialogs, stale results, multi-view/inline guards | New tests pending |
| DB stamps | Rights/catalog/placement/CAS/history, side effects and rendering receipts on synthetic stand data | New tests pending |
| WPF GUI | Finite supervised actual completion, main/standalone editor, pages, notes, picker/menu/dialog cancellation, dirty leave | New scenarios pending |
| Performance | Compressed 100 MB TIFF, bounded page/thumbnail allocations, idle work and input responsiveness | New editor measurements pending |

No acceptance entry grants archive save (B13), physical DB-stamp export (B14/B17)
or production parity. Full-page cache remains off. Hardware tests unavailable on
this stand must stay explicit limitations; simulator results are separate evidence.
