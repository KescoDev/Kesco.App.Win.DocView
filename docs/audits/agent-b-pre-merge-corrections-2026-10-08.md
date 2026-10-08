# B-MERGE-R08 — correction handoff, 08.10.2026

**COMPLETE_SCOPED_CORRECTIONS / ready for coordinator review.** Published only to
`codex/agent-b-b13-b14`; integration/main and A refs remain with the coordinator.
This report does not authorize merge or replace validation of a future exact
merged SHA. Existing B13/B14 production/master/native transport gates remain.

Coordinator baseline: `205e70cca0ba1e9d6a438ef34a0ef701fed65811`.
Final validated code/proof ancestor: `f45a276bb8446b171ce92c3ca2862655c2a6e2c0`,
tree `bd6f51cca844110053e6650345de11382c4a851a`. Final tests, WPF composition,
worker and proof use that source. The following handoff commit changes only this
Markdown and its JSON receipt; no later code change is included. Exact changed
source hashes, tested binary hashes and check/source mappings are in the
[JSON receipt](agent-b-pre-merge-corrections-2026-10-08.json).

Accepted A product `2c02b540d599e7bebb695ae05d3bc891da826570` remains an ancestor.
A audit was read at exact `39393e47112bf3939097eb03508e30407c0de1ab`; its moving
HEAD and measurement roots were not imported or edited. User-owned
DocumentEditingHostService.cs matches the coordinator baseline blob
`abf9a00dd0f61be53ee2f8530d805368d6b83e76`; untracked experiments remain.

## M08-R1 — PASS

Original Release reproduction showed a missing frame for TIFF and PDF after
completed A → cancelled B → A and six first/last selections at 20 ms, with both
cache OFF and explicitly ON. The windows remained open and editable: past
`attemptedPage` equalled demand even though navigation had removed the frame.

EditorViewportLoadCoordinator now distinguishes successful publication from a
settled refusal. A publication is reusable only while the actual authorized
current frame exists and matches page/revision and its recorded viewport key.
Cancellation does not settle demand. A genuine refusal waits for changed page
intent or explicit Refresh; returning to a page is new intent. One event-driven
consumer and capacity-one wakeups remain; no retry timer or automatic Refresh.
Current page, revision, access and close gates were preserved.

Final actual WPF/native proof matched final page identity and pixel SHA256 to
the initial native A frame in all four TIFF/PDF × OFF/ON cases. Two independent
windows were open in each case. Close was initiated with a pending rendition
demand; eight windows reached actual Closed, with sixteen two-phase Closing
events. Each case left zero private files. Deterministic regressions also cover
cancelled B, rapid selection, resize/revision, independent view cancellation,
close/drain and codec refusal without an automatic retry spin. Default cache OFF
was not changed. The renderer hold is an explicit test seam before native rendering;
pixels are decoded by the actual production adapter, never synthesized by that seam.

## M08-R2 — PASS

The original trace was AcquisitionWorkflow → generic DeliveryCoordinator query
→ SingleFileAcquisitionSaveConsumer → correlated B13 RecoverAcquisitionAsync.
The producer returned NotStarted for its matching terminal Aborted journal, but
the generic query deliberately accepted only Accepted and converted it to Unknown.

The [additive contract note](../features/b13-b14/contracts-handoff.md) precedes
implementation in this batch. Ordinary mail/print/fax queries retain their existing
semantics. Acquisition opts into DeliveryReconciliation/DeliveryTerminalEvidence;
the real B13 producer creates evidence only after exact actor/backend/capture
correlation and terminal Aborted/NotStarted. Its private authority key also binds
backend and actor, including when a clean terminal record is reopened.

ReconcileVerifiedAsync records VerifiedNotStarted/TerminalAuthority by durable
CAS in the existing delivery journal. Missing, mismatched, unavailable, unverified
or nonterminal observations do not prove no effects; failed CAS returns Unknown.
The original B13 journal remains recovery authority and no second save store exists.
NotStarted/CleanupFailed stays visible and permits explicit recovery only. Retained
source cleanup can also be explicitly retried while business outcome stays Unknown.
Cleanup never admits a fresh import by itself. BeginNewImport is required after a
known clean outcome, and the next capture has a new intent; the old ID never repeats
preparation, save, business audit or dispatch.

Regressions cover real held malformed input and original durable B13 abort, CAS
failure, disk journal reopen, wrong actor/backend/fingerprint/missing journal,
ordinary NotStarted query rejection, Unknown, actual Accepted paths, retained
cleanup with repeated refusal, explicit successful cleanup and new-intent UI gates.
The real B13 consumer is also tested across repeated original-owner cleanup and
delivery-owner restart with zero dispatches. FileDeliveryAttemptStore itself and
Domain DeliveryReceipt were not changed; no extra ownership transfer was needed.

## M08-D1 — PASS

The exact A corpus source is 877,338,012 bytes, eight 12000×16000 gray raster images
(192 MP each), SHA256
`175B989B08DE6BB6B02EED95838F0ABC5FEA46FB052777F288C1E3A2C9A3A8B2`.
It remains outside Git and was borrowed read-only. The original native worker was
rebuilt from a private archive of coordinator baseline 205e70c, separately from the
current checkout. Its repeated diagnosis used current host/proof binaries with
that explicitly identified old worker, not a purported all-old composition.

| Measurement | Original worker | Corrected worker |
| --- | --- | --- |
| Preparation | Failure, DocumentContentException | Ready, all 8 pages |
| Retained preparation worker exit | 4 | 0 |
| Peak committed bytes | 558,612,480 | 119,713,792 |
| Peak working set bytes | 474,218,496 | 144,613,376 |
| Preparation worker wall time, ms | 4,977 | 4,452 |
| Private files after cleanup | 0 | 0 |

Controlled comparison supports cumulative PDFium document resource retention as
the cause: ClosePage left the shared document alive across the entire inspection.
InspectPdf now closes the count-probe document and opens/closes one document per
page under the same immutable prepared-file seal. Every reopen checks the original
page count. PdfNativeGeometry.Read remains the strict original reader of distinct
MediaBox/CropBox, effective bounds and rotation; no size-only shortcut, source
rewrite, higher quota or wider production timeout was introduced. Per-decoder
quota remains 512 MiB/one process; proof outer job is 1 GiB/sixteen processes.

Final native checks cover all eight strict mega page facts, the original 1000-page
vector PDF and its pinned source digest, ordinary/vector source preservation,
distinct rotated/cropped boxes, independently read output crop/rotation/text,
malformed refusal and subsequent valid import. Cancellation was requested after
observing the worker-created partial copy; cancellation was observed and both
cancelled and vector private roots had zero files. The whole owned job reached
zero active processes. This is focused correctness evidence, not a full benchmark
or a new claim about production document/transport parity.

## Final verification and retained evidence

- Final focused tests: **75 passed, 0 failed, 0 skipped**, `r08-final-source.trx`,
  source f45a276. Earlier overlapping 63/43 runs are not added to this count.
- Focused whitespace format/verify and PowerShell AST parse passed. Release WPF/
  worker/proof composition passed. The proof supervisor has one CS8632 warning
  from its unchanged linked BrowserProcessJob helper under nullable-disabled tooling;
  no product build warning or error was introduced.
- Final WPF/native result, inner normal exit code 0, outer normal exit code 0,
  no external forced cleanup, whole-tree proof and pipe drain passed. Outer retained
  supervisor observed 128 own processes; the inner supervisor's 81 captured native
  workers exited 0. That retained subset does not replace aggregate tree exit proof.
  Stand lease was returned with StandReleaseSuccess=true.
- Guard core blobs remain `8012ceb658a2d445f279dddeae4716f2b10674f1` and
  `974e976e9e10a3ee3d4c63f3354284cfb416d845`; the wrapper uses Local session mutex.
  Schema/column checks stayed OFF. No production SQL, schema change, native transport
  activation, external send or new server-visible DB write pattern was involved.

Evidence roots are under the executing operator's TEMP, never Git:
`docview-b-r08-baseline-121a610f1e754bca9f9bdd611fe97106` (original product failures),
`docview-b-r08-original-pdf-9eac9cbaae1c478983b46eb111b8e55d` (old-worker diagnosis),
`docview-b-r08-final-a543f12dbe534b8986ff401c4eb55247` (final proof), and
`docview-b-r08-tests` (TRX). Failed trials remain separate: initial harness worker
path, an unsuitable degenerate-box refusal fixture accepted by PDFium, and the
cancel-before-workspace harness assumption. These are retained as failed trials,
not silently relabelled successful checks. The final cancellation proof observes
actual worker copy creation, and the malformed regression uses truncated PDF.
