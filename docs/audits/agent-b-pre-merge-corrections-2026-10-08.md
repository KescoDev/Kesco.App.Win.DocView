# B-MERGE-R08 — correction handoff, 08.10.2026

## B-MERGE-R08-R2-WIRING follow-up — COMPLETE_SCOPED / ready for review

Coordinator task `068764118666a69644c6d8185e7269e28f8e0b5a` was obtained by
ordinary fast-forward, preserving untracked experiments and user-owned source.
M08-R1/M08-D1 acceptance remains scoped; neither accepted matrix was repeated.
Integration/main, A refs and production gates remain with the coordinator.

Product correction: `cad51035bcacbd5c899730119c9a72cde362ccb1`.
Final tested proof/source ancestor: `b0f496a026833d1ca702fd6802a72782128a7990`,
tree `353f45217864abd8a80ec5804e1728aa12cd40a4`. The latter changes only proof
assertions/documentation; the WPF product correction is identical to cad5103.
The following handoff commit changes only this report and its JSON receipt.
Historical f45a276 evidence/checkpoints below are preserved, not retested or
represented as new final-source runs. The JSON `R2WiringFollowUp` supplies the
new exact source/binary identities and each check's actual tested ancestor.

DemoIncomingDesktop now exposes its fixed backend/actor RecoveryAuthority without
IO, starting lazy initialization or waiting synchronously. These same configured
constants construct the consumer and window. ReconcileWithEvidenceAsync awaits
the existing EnsureAsync and delegates the original request/token, preserving
the entire DeliveryReconciliation and terminal evidence. No receipt-only query
manufactures proof, and generic delivery reconciliation is unchanged. Searching
all src implementations found only this wrapper and the original B13 consumer;
the factory already passes the wrapper unchanged. No other wrapper needs a fix.

Final Windows composition regression passed **44 assertions, zero failures**:
33 in the initial process and 11 after real process exit/reopen. Both construct
the actual DemoIncomingDesktop, run its production lazy initialization, and use
its CreateWindow/AcquisitionFeatureFactory/IncomingFilesWindow, real directory
source and FileDeliveryAttemptStore. The narrowly controlled fixture replaces
only the already-created concrete consumer with the same B13 consumer borrowing
the existing runtime artifact provider and original ProcessDocumentSaveJournal,
plus private admission/preparation/staging/cleanup and approved-capture callbacks.
The actual DocumentSaveCoordinator creates Aborted on second-admission refusal.
Its initial result is Rejected with cleanup debt; original journal recovery
correctly produces NotStarted. No terminal proof is synthesized in the fixture.

Observed actual receipt/buttons: Unknown blocks import/new intent; two explicit
recoveries produce NotStarted/CleanupFailed and continue blocking new intent;
explicit successful original cleanup produces clean NotStarted and enables only
NewImport. That button clears the old capture; the next Import captures a
different intent (its controlled review is cancelled). Original B13 preparation
count stays one, admission count two, dispatch count zero. The original journal
is Aborted/CleanupPending=false and the delivery attempt durably records matching
fingerprint/VerifiedNotStarted/TerminalAuthority. A new process recovers the
protected original capture, reads authority before lazy initialization, reopens
the original clean verified attempt and exposes the same UI eligibility with
zero imports, preparations, admissions or dispatches. Missing/wrong actor/wrong
capture queries carry no evidence; malformed captures and generic unproven
NotStarted remain Unknown. Existing persisted Accepted receipt remains Accepted.

GUI evidence limit: the controlled abort drives the actual incoming window and
its buttons, but substitutes approved requisites and B13 technical fault ports;
the 128-byte input is a synthetic held-file fixture, not a PDF codec fixture.
This is the permitted narrow seam of the same production wrapper, not a claim
that the main menu/requisites dialog exposes deterministic abort fault controls.
The actual main-menu/requisites/Accepted reply-loss path was checked separately
with unchanged Test-DocViewIncomingRestart.ps1 at final source b0f496a: **PASS**,
two normal application exits, protected original recovery after source rename,
one canonical image, source unchanged, zero SQL writes. Earlier cad5103 Accepted
run overlaps and is not counted again; its binary hashes are retained separately.

Focused existing tests at cad5103: **23 passed, zero failed/skipped**,
`r08-wiring-final.trx`. They cover acquisition workflow, terminal evidence/CAS,
cleanup/new-intent eligibility, original B13 abort and original held-file restart.
No corresponding production or test source changed in b0f496a. Focused format
and verify, PS AST parse and Release WPF/proof build passed. The unchanged linked
supervisor helper retains its previous tooling-only CS8632 warning; product/proof
build has zero warnings/errors. No full suite, viewport/PDF matrix or benchmark.

Initial and reopen proof windows reached actual Closed. Both inner jobs report
normal exit 0 and ActiveProcesses=0 before disposal; outer owned-tree supervisors
report normal exit 0, whole-tree proof, pipes drained and no forced cleanup.
The final main-menu run also has normal whole-tree exit/drain. All three cases
returned their stand lease; editing roots contain zero private files. Durable
original save journals stay in their unique TEMP scopes and delivery attempts
in the original configured private LocalAppData demo scopes. No foreign process
was stopped. Guard438ee53 blobs, Local mutex, cache OFF and schema checks OFF
remain intact; user-owned DocumentEditingHostService.cs and experiments remain.

Final private raw roots: `docview-b-r08-wiring-verified-6124b4e9125143be9ef94dd042038d9b`
and `docview-b-r08-wiring-accepted-verified-1aa2324a1bb14adaa4c1e37cd44d4f46`.
Two earlier wiring trials reported raw Success=true despite a caught fixture
assertion incorrectly expecting initial NotStarted instead of Rejected; those
trials are explicitly **INVALID_HARNESS_ASSERTION**, never accepted as PASS.
b0f496a fixes that expectation and independently retains all callback assertion
failures across the workflow's conservative exception boundary. Final raw
receipts contain no failed assertion. Prior R08 evidence below remains unchanged.

## Historical R08 handoff — preserved evidence at f45a276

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
