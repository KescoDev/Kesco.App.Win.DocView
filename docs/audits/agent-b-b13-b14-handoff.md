# B13/B14 implementation handoff — 2026-10-08

**Status: InProgress / partial handoff. The complete assignment is not closed.**
Product source: `4b0f1d7fa89e16ca42646c4cb05e5ec6ffb36bfe` on
`codex/agent-b-b13-b14`. This report distinguishes verified delivered code,
remaining implementation, and unavailable external authority. It must not be
used as production acceptance or evidence that all available work is finished.

## Delivered and verified

* Actual local TIFF/PDF export from the main menu: ordered selections/page ranges,
  reason/name/format/annotation choices, native preparation, exact finished-stream
  borrow, fresh local seals and existing NTFS CopyName publication. Partial and
  Unknown receipts retain cleanup; original/collision files remain unchanged.
* Mail/Print preparation bridges into accepted A consumers: actual finished native
  bytes, independent Email/Print rights and revocation, bounded print preview,
  ownership transfer including partial acquisition, no replay after Unknown.
* One held incoming file into original B13: actual object-handle preparation in
  the bounded worker, original requisites capture/review, original coordinator and
  journal. Actor/backend/immutable capture are correlated before recovery probing.
  Runtime/delivery-owner restart is verified with the retained original capture.
* Cleanup failure remains observable separately from business commit. Original
  recovery retries preparation/staging release, including a proven aborted save;
  save/completion views do not show complete resource release prematurely.
* Private fax → original B13 association: capture-only requisites preserves fax
  defaults, FaxSaveWorkflow rechecks current rights/association, one publication,
  exact retained-operation recovery, original retained. The demo unsaved list is
  updated only after confirmed association.
* Main menu exposes A mail/print/history/fax/incoming views in explicit demo mode;
  incoming and fax perform actual native file preparation and private B13 saves.
  Native transport IDs are not fabricated from simulator IDs. Parent shutdown
  awaits actual child windows and owned runtime drain.

Existing B13 phase/subset/remainder/image-delete paths were reused, not replaced.
Source-backed native master/full merge/document/form-delete and new external
transports were not invented. Output preferences remain inactive as in the
observed legacy `UseParametersToSave=false` path.

## Evidence and practical limits

Release WPF build, including helpers: zero errors/warnings. Focused format and
verify checks pass for changed projects. Test receipts are retained under
`%TEMP%/docview-b-b13-b14-tests`, outside Git:

| Receipt | Passed | Failed / skipped | Scope |
| --- | ---: | --- | --- |
| delivery-local-final.trx | 14 | 0 / 0 | Native local output and Mail/Print bridge |
| b13-b14-safety-native.trx | 188 | 0 / 0 | Output/ownership/dispatch/subset/delete/native annotation safety |
| accepted-a-b13-bridge.trx | 151 | 0 / 0 | Accepted A seam regressions and B13/native held imports |
| held-import-final.trx | 5 | 0 / 0 | TIFF/PDF, sync/async handles, renamed/replaced path, ownership |
| b13-cleanup-owner-final.trx | 39 | 0 / 0 | Cleanup, desktop recovery, dispatch and acquisition |
| fax-incoming-composition-final.trx | 10 | 0 / 0 | Final changed fax/incoming composition and guards |

Runs overlap and occurred at successive code checkpoints; do not sum them or
present every earlier run as a rerun against the final source. The final ten cases
cover the subsequent fax/capture changes. The representative TIFF case uses four
2048×2048 RGB pages, verifies a two-page output independently and returns staging
reservation to zero; it is not general performance acceptance.

Finite supervised GUI receipts under unchanged Local session guard:

* `docview-b-save-scoped-9b686440940e40c09dc46bf48b5e4884`: original Unknown save
  recovery after runtime reopen and captured non-main image deletion with lost
  response; no repeated save/delete, source/canonical preservation.
* `docview-b-fax-connected-877cd42ce835438c808726b78403364d`: actual main-menu local
  output, incoming and fax B13 save, unsaved association update, original hashes,
  actual child close and parent drain. Success=true, NativeExitCode=0,
  StandReleaseSuccess=true, first/cleanup failure null, SqlWrites=0.

The earlier first failures remain in TEMP: asynchronous duplicated handles needed
object-based ReOpenFile; fixture warning acceptance was missing; a collision test
used the wrong extension; initial UIA selectors matched duplicate traversal/native
dialog element types. Corrections did not relax guard or success conditions.
The first fax composition compile had type/constructor mistakes, corrected before
its passing tests and GUI. No evidence bundles/screenshots/TRX were committed.

## Remaining implementation — not external-contract excuses

1. Native archive release composition still needs complete fresh source facts,
   the original audit and physical metadata mark through the finished artifact.
   The legacy mark contract **is known**: `00714D50-<log:X4>#D-<image:X4>-<employee:X4>`
   for disk (`#E` for email), TIFF ImageDescription and PDF Keywords. Its new native
   writer is not implemented. Archive output stays disabled; local success does
   not cover this work.
2. Main incoming composition uses a per-window private runtime and an in-memory
   delivery journal. Durable service recovery with an exact retained capture is
   implemented/tested, but app-restart capture selection/authority and native
   window-reopen idempotency are not connected.
3. Atomic multi-file acquisition merge is not implemented; the B13 consumer
   explicitly refuses more than one held file before dispatch.
4. Full document-merge transfer preview/execution and native document/form delete
   are not complete. Existing image-delete verification is narrower.
5. Print Return needs the matching inspected UDC callback and its original B13
   capture. The optional hook is not enabled merely by simulated printing.
6. A's generic delivery reconciliation only accepts an Accepted producer result.
   A proven B13 NotStarted operation with retained cleanup remains conservative
   after cleanup: no fake Accepted receipt is produced to unlock a new import.
   Closing that UX requires the A-owned consumer contract, not a fabricated save.

## External acceptance gates

Original master/server/file CAS and full merge/delete effects require verified
legacy contracts. Native EWS/UDC/printer/scanner/fax and productive browser policy
remain gated; no substitute procedures, DB workflow or transport were added.
Native SQL2008R2 execution/production parity are not proved by private archives.
UNC/cloud/removable/general ancestor-replacement output are not enabled by the
local NTFS tests. Settings persistence is not reactivated without a source-backed
active workflow. Full-size cache remains OFF; schema/column checks remain OFF.

## Integration, contracts and workspace integrity

Exact accepted A merge/parents/conflicts are recorded in
[integration report](agent-b-b13-b18-integration.md). Guard438ee53 authority is
unchanged: StandLeaseGuard blob `8012ceb658a2d445f279dddeae4716f2b10674f1`.
Additive contracts were published before code: held-file registration, acquisition
fingerprint/recovery, cleanup observation, local/fax capture-only requisites.
See [contract handoff](../features/b13-b14/contracts-handoff.md).

Work from the old `docview-b-b13-b14` directory was preserved in this checkout;
the earlier transfer verification matched all 877 experiment files by SHA.
Untracked `experiments/` remains untouched and outside commits. Publication is
ordinary push only to this B branch. No main/A/integration branch, tags, submodules,
shared schema or production data were changed by this package. Registry stays
InProgress; remaining implementation above prevents a complete handoff.
