# Current baseline after merge 2026-10-08

The historical checkpoint inventory below is preserved. Its blanket missing-master prerequisite is superseded by [the installed local server baseline](../../tasks/local-master-stand-baseline-2026-10-08.md): the supplied master procedures, WSC and x64 Kesco_XP now exist on the localhost SQL2022 stand. This does not implement or validate the native client adapter, actual metadata-dependent save/merge/delete, non-sysadmin permissions, or SQL2008R2 runtime. Those are concrete completion work, not proof that the dependencies are still missing. The desktop R2 terminal-evidence forwarding defect is fixed and reviewed. A now validates exact merged source under MERGE-VAL-04; new B13/B14 development waits for the post-validation branch assignment.

# B-B13-B14-01 — implementation map

Initial inspection at assignment `e6b7261`, after exact `e83cb9a` scoped merge
validation. This is an implementation inventory, not a new parity claim.

| Area | Reuse already present | Work in this package / remaining gate |
| --- | --- | --- |
| Save phases and recovery | DocumentSaveCoordinator, private journal/staging, stand boundary, explicit completion, unknown retention | Preserve one dispatch and exact trusted recovery; connect supported entry points without native/simulator identity mixing |
| New/printed/existing image and subset/remainder/copy | StandDocumentSaveRuntime, current save/rendition/image workflow desktops and acquisition owners | Verify connected paths; reuse rather than rebuild save engine |
| Archive merge/document/form delete | Existing merge rules/choice VM and image deletion service | Connected known-metadata/survivor review and distinct captured confirmations; unknown full inventory/master/trigger execution explicitly unavailable |
| Finished output ownership | ProcessEditingArtifactProvider.Borrow and FinishedDocumentSaveArtifactBorrow | Seam exists; implement technical B14 consumer transfer, no second store/path reopen |
| Planning/review and local disk transport | OutputSelection/Plan/Review, DiskOutputWorkflow, FinishedDiskOutputArtifact, LocalDiskOutputPublisher | Connect preparation, fresh facts and actual user-facing workflow; retain collision/partial/unknown/quarantine semantics |
| Native archive release | Original release admission/rights/five-target audit and native preparation | Fresh complete image/seal facts, one original audit, TIFF/PDF mark/read-back and finished borrow implemented; configured native composition/runtime acceptance still gated |
| Options/annotations/stamps | Existing shared editing graph and native worker | Reuse physical output, verify real bytes/reopen; settings remain a separate action |
| Email/Print/Acquisition/Fax | A owns new B15–B18 consumers/factories | Keep existing producer signatures compatible; integrate only a recorded published A SHA with handoff |
| Shared startup/menus | Program/MainWindow and save/editor composition now owned by B | Expose supported commands in real composition, with explicit unavailable capabilities |

Source references: B13/B14 migration plan, L13/L14 legacy analysis, ADR0007,
document-save-progress, B13-FBR and B14-IG1/IG2 handoffs, current output-filesystem
integration guide. Its historical "missing borrow seam" text is superseded by
the actual accepted borrow implementation. Native master/file CAS/merge/delete,
production follow-ups, trusted fresh-process recovery, SQL2008R2 runtime and
real IE resource policy are not solved by a standalone simulator.

Testing order: finish the selected logic/UI, then targeted regression and finite
native scenarios. Shared SQL/archive mutations stay serial despite Local/RDP
guard isolation. No schema changes, reseeding or automatic full-size cache.

## Local output checkpoint (current working branch)

The real main menu now opens a local image-folder output window. Portable model
captures explicit file order, selected rows, inclusive page ranges, TIFF/PDF,
colour, annotation policy, requested names and reason. The technical owner imports
private sealed snapshots, prepares with the actual existing native worker, uses
the published finished-handle bridge, freshly reviews source seals and publishes
through the existing local NTFS CopyName adapter. It does not modify originals,
grant archive or other transport rights, persist settings or fabricate audit.

Per-item receipts survive partial results; unresolved cleanup/Unknown blocks new
submissions. Explicit recovery adds separate observations without rewriting the
original receipt or replaying publication. Actual window close follows resource
drain; parent shutdown refuses to abandon a quarantined child owner.

Release WPF build including real helper projects: 0 warnings/errors. Eight new
focused tests passed, including actual TIFF/PDF subset reopen, collision/source
hash preservation, native cleanup fault/recovery, forged archive/source-version
refusal and portable review/no-replay/invalid-page/close retry. First test failure
was a fixture glob `.tif` instead of planner's `.Tiff`; corrected collision setup
now explicitly verifies `_copy_` output. Evidence: private TEMP
`docview-b-b13-b14-tests/local-output.trx` and `cleanup-first-failure.trx`.

Real main-menu GUI passed under Local stand lease and independent retained-job
supervisor: reason refusal, one collision copy, original/foreign target unchanged,
actual child close, native main exit 0, whole owned tree absent and stand reusable.
Evidence: private TEMP `docview-b-local-output-bb99c4bf640d43e888a6e29a8e402e86`.
Earlier harness failures retained: WPF exposes the same menu peer by two tree
routes (identical RuntimeId), then filename combo/edit share ID1148. Harness now
deduplicates only identical menu RuntimeIds and uses the exact Edit/Button type.
No application selector/guard or success threshold was relaxed. Receipt captions
and enum choices subsequently localized; integration GUI will cover final build.

At that checkpoint, remaining work was native archive fresh full facts plus real audit/mark, source-backed
settings activation (legacy UseParametersToSave=false), full merge/delete master
contract, A consumer wiring, broader B13 scoped proof and final integration report.
This checkpoint does not close B13.01/B13.02/B14.01 or assert production parity.

## Finished transport bridge and connected shell checkpoint

`FinishedLocalMailPreparation` and `FinishedLocalPrintPreparation` now bind an
exact immutable local request to existing finished provider artifacts. Independent
fresh Email/Print observations are required; Download is never substituted. The
borrow transfers the existing open stream and release callback, including partial
preparation failures, to the delivery coordinator. No source path is reopened and
no new artifact store, native transport or archive audit is introduced.

Five bridge regressions verify actual native TIFF bytes, bounded native print
preview, independent rights and revocation after borrow, mismatched page-plan
refusal, partial acquisition cleanup and Unknown reconciliation without repeat.
Together with the nine local-output/VM cases: **14 PASS, 0 FAIL, 0 SKIP** in
`%TEMP%/docview-b-b13-b14-tests/delivery-local-final.trx`. The representative
large input is four uncompressed 2048x2048 RGB TIFF pages (about 48 MiB); the
two-page published subset is independently reopened with LibTiff, retains the
original hash and returns the publisher staging reservation to zero. This is
bounded representative coverage, not a general performance acceptance.

Shared main-window composition owns up to five optional feature windows and
awaits actual `Closed` before disposing dependencies. Demo composition connects
A's mail, print, correspondence and fax factories through real main-menu entries;
titles explicitly identify the test mode. These use private synthetic transport
contexts, never native archive IDs. Missing native dependencies remain disabled.
The later incoming-file checkpoint below adds actual B13 save composition in the
private simulator archive; native acquisition/fax save acceptance remains separate.

Current Release WPF/helper build: zero warnings/errors. Focused formatting and
verification passed for changed Infrastructure/WPF/test C# files. A separate
**188 PASS, 0 FAIL, 0 SKIP** safety/native run covers output plans/workflows/local
publisher, B13 ownership/dispatch/subset/deletion and actual authored annotation,
embedded-image burn and internal-mark bytes. Evidence:
`%TEMP%/docview-b-b13-b14-tests/b13-b14-safety-native.trx`.

GUI evidence under unchanged Local session lease and retained-job supervision:

* `docview-b-save-scoped-9b686440940e40c09dc46bf48b5e4884`: UnknownFirst subset
  reopens the private runtime and reconciles the original save without resubmit;
  LostDelete confirms captured non-main image deletion, preserves canonical files
  and reconciles lost response. Both actual native root exits are zero, source
  hashes unchanged, owned workers absent and lease release successful.
* `docview-b-parent-drain-b0ac493ae2584630912523c74f447e53`: main-menu local output
  refuses empty reason, publishes one collision copy, preserves originals, closes
  four feature windows and drains a remaining mail child through parent shutdown.
  Actual exit zero, no forced cleanup, lease returned. No SQL or actual transport
  operations. Earlier connected-menu pass remains separately retained.

### Gates at the earlier local-output checkpoint (superseded below)

* Native archive release then required fresh complete source facts and physical
  metadata mark composition after the original audit. The mark contract itself
  **is found**, not an unknown external contract: legacy
  `ImageToSendLogParameters.BuildMark` uses `00714D50-<log:X4>#D-<image:X4>-<employee:X4>`
  for disk (`#E` for email); `ReadWriteDrawExtensions` writes TIFF ImageDescription
  or appends PDF Keywords. The later physical-release checkpoint implements the
  writer and bridge; native activation remains gated. Local output has no archive audit/mark.
* The held incoming-file stream -> existing B13 registered-source preparation,
  actual capture/requisites review and correlated recovery consumer are implemented
  and verified below. Main incoming app-restart selection is implemented in the
  later ordered-batch checkpoint. Native restart authority remains gated. Private fax composition is verified
  below. Native fax authority and print Return still need their actual configured
  source/callback contract as described in A's integration request.
* Full merge inventory/execution and native document/form delete remain gated by
  original master/server effects; no guessed procedure or extra read/write
  workflow has been added. Existing stand image delete evidence does not cover
  these operations.
* Output preference persistence remains disabled as in legacy's inactive
  `UseParametersToSave`; no dormant SQL settings workflow was revived.
* Coordinator accepted A correction `2c02b540d599e7bebb695ae05d3bc891da826570`.
  Exact accepted commit was merged as `f77fcacf36f566853af4008391eb2218b2a67ced`;
  earlier history is retained. This acceptance does not open native transport gates.

Registry rows retain InProgress for native acceptance. This earlier verified implementation checkpoint
not completion of B13/B14 or the final combined integration.

### Held-file acquisition and cleanup checkpoint — 2026-10-08

Incoming-file composition borrows the original held FileStream into the existing
bounded preparation worker. The worker duplicates the exact object handle; async
handles use ReOpenFile on that held object, never a pathname. Five native TIFF/PDF
regressions passed, including renamed/replaced paths, sync/async handles, malformed
bytes, one-shot registration and caller ownership (`held-import-final.trx`).

SingleFileAcquisitionSaveConsumer uses the existing requisites view in capture-only
mode, then submits once through B13. Its immutable acquisition fingerprint binds
actor, backend, intent and ordered source/target capture in the original journal.
Reconciliation after owner/runtime restart uses that journal and original probe,
without reopening source names or creating a second save store. The later ordered
batch checkpoint below replaces the former single-file-only refusal. A completed save with retained cleanup reports delivery
Unknown/CleanupFailed until original cleanup succeeds; business commit is preserved.
Ordinary B13 save/completion views also retain reconciliation while cleanup remains.

`b13-cleanup-owner-final.trx`: **39 PASS**, covering save ownership, dispatch,
desktop recovery and acquisition. Acquisition includes actual capture-only review,
lost reply, rejected actor/version/backend and a locked staging file released after
runtime restart; exactly one publication and unchanged source hashes. Earlier
`accepted-a-b13-bridge.trx`: **151 PASS** for accepted A regressions, delivery bridge,
held native imports and B13 ownership/recovery; these runs overlap and are not summed.

Main-menu GUI proof `docview-b-incoming-connected-24be7087aa8b412786c1e31aa77f5ac9`
opens a folder, selects one file, reviews requisites and actually saves through B13.
Repeat import is disabled after success; original hash is unchanged. Local output
reason/collision checks and feature-window/parent drain also pass, actual exit zero.
The demo incoming window owns a private per-window runtime and in-memory delivery
journal: this GUI proof does **not** establish app-restart recovery selection or
native archive/device acceptance. Evidence stays under TEMP, outside Git.

### Connected private fax save — 2026-10-08

Main-menu fax composition now uses A's view/model with B's lifecycle owner for
the original B13 runtime. Explicit fixture selection registers an actual native
TIFF/PDF source; the existing requisites view captures its fax defaults without
dispatch. FaxSaveWorkflow then rechecks current row rights/association and calls
the original coordinator. The operation is retained before the awaited submission;
an uncertain result opens the existing exact-operation recovery/completion view
on the next action. No second submission/store or source deletion is introduced.
The demo list changes to saved only after B13 confirms FaxAssociation; native
fax IDs/SQL authority are never inferred from fixture integers.

`fax-incoming-composition-final.trx`: **10 PASS, 0 FAIL, 0 SKIP**, including actual
capture → native preparation → private archive → original association → recovery,
duplicate/previously saved refusal, source hash, and incoming cleanup regressions.
Main-menu GUI `docview-b-fax-connected-877cd42ce835438c808726b78403364d` passes both
incoming and fax save, confirms removal from unsaved fax list, preserves originals,
and drains child runtimes before actual main exit 0. SqlWrites=0. Release build and
focused formatting pass. The first compile errors were adapter type/constructor
assumptions; corrected before the successful tests. Native fax server/device and
native fax app-restart recovery selection remain separate gates.

### Ordered batch and incoming app restart — 2026-10-08

The original provider now admits one ordered capture of up to sixteen distinct
held read-only files, inspects all inputs, and prepares their included pages in
one bounded native operation before one B13 submission. No input pathname is
reopened. A malformed second file produces a proven NotStarted result and zero
publications; success preserves file/page order and all original hashes.

New B13 entries retain bounded current-user DPAPI-protected acquisition metadata
and immutable capture correlation in the original journal. CleanupPending makes
completed/aborted operations with retained resources discoverable on restart.
Only successful original cleanup clears the flag; old journal records remain
compatible. This adds no second save store or inferred filename identity.

The main incoming window now uses a stable private actor/session scope and the
existing durable delivery journal. Before listing new input it finds and verifies
original pending B13 captures, probes their original authority, and opens the
existing recovery/completion view for unresolved work. A lost reply is never
replayed as a new import. Unresolved business/resource state still blocks input.

`acquisition-durable-cleanup-final.trx`: **39 PASS, 0 FAIL, 0 SKIP**; six native
acquisition cases include ordered two-file save/lost reply, malformed second
source and retained cleanup discovery. Scoped Release build and format/verify
pass. Actual main-menu GUI `docview-b-incoming-restart-871469255d564262942263e94355fbf0`
passes across two real processes with the original input name unavailable: the
original operation is discovered, remaining actions require explicit approval,
one canonical image exists, originals remain unchanged, both normal exit codes
are zero, SqlWrites=0 and StandReleaseSuccess=true. The demo backend is a private
simulator archive; native master/device authority remains an external gate.

### Physical archive release and inspected UDC producer — final scope

`ArchiveDiskReleaseFacts` independently rereads complete current image metadata,
source seals and Download/Email/Print rights. For the immutable archive binding,
EditingRevision must be zero; a live edited graph needs its own current-editor
revision adapter. The disk source binds one exact plan, runs the original
five-target Download admission once before preparation, retains admitted/unknown
audit observations, rechecks after audit, and transfers the actual marked native
artifact through the existing finished open-stream/hold seam. The disk workflow
performs another final fresh release review immediately before publication.
Unknown audit never invents a log ID or retries. No new SQL or employee/time
column write was introduced. Native activation requires configured original
origin/rights/audit adapters, authenticated employee and trusted destination.

The source-backed physical value is `00714D50-<log:X4>#D-<image:X4>-<employee:X4>`
(E for email). TIFF appends a replacement classic IFD chain and ImageDescription
for every page, preserving raw strip/tile/annotation offsets. PDF appends Keywords
while preserving existing Unicode Keywords, page boxes/rotation and annotations.
Both are independently reopened before Ready; only private prepared output is
changed and its final byte count/hash are recomputed. Actual rendered TIFF/PDF
pixels, authored notes, page order/crop/rotation and original hashes are verified.

PDF metadata uses **PDFsharp Core 6.2.4 (MIT)**, isolated in Imaging, without
System.Drawing/WPF/GDI. Its reader eagerly loads indirect objects before return,
allowing save to the same exclusive owned stream without a second store/file.
Decision evidence: official tagged [reader source](https://github.com/empira/PDFsharp/blob/v6.2.4/src/foundation/src/PDFsharp/src/PdfSharp/Pdf.IO/PdfReader.cs),
[package](https://www.nuget.org/packages/PDFsharp/6.2.4), and retained
[license](../../../licenses/PDFsharp-6.2.4-MIT.txt). PDFium independently checks
encryption/signatures/interactive forms and refuses them before modification.
This metadata adapter admits at most 64 MiB and 1024 PDF pages under the existing
512 MiB/five-minute worker budget; expansion or geometry mismatch refuses release.
It is bounded parsing, not a streaming claim for arbitrary PDFs. The representative
two-page 2048×2048 RGB case produces about 24 MiB and preserves readable images.
Actual retained worker counters are included in the final TRX, rather than inferred
from process names; this one measurement is not general performance acceptance.

The lock regression exposed cached failed cleanup tasks. ArtifactLease and provider
close now allow an explicit retry only after the prior task has finished unsuccessfully;
concurrent releases still share one task. Failure preserves the original resource
owner and lifetime. Retry after removing the lock deletes only its private prepared
file, with one audit and publication, no save replay or original/published-file delete.

`HeldUdcSaveRequestFactory` inspects actual held TIFF bytes/page count, borrows the
sealed snapshot and registers that stream for the original A Return owner/B13 save.
It never reopens the original name. Legacy MainFormDialog and DocImageDALC establish
that the optional second filename number is **printed-form ID**, not document type.
Type zero creates NewImage; positive type captures that exact PrintedForm while
preserving existing document type. Actor/operation/target/backend/pages/options
are bound before submission. Duplicate callback shares the original task; changed
callback conflicts, and current document/property warnings still require review.
The real printer profile/job/inspected-callback correlation and native restart
authority remain unavailable; no simulated print activates Native Return.

### Connected merge/document/electronic-data review — final scope

The stand commands now open the existing portable merge choice with a separate
second catalog chooser. The first selected target stays unchanged. Known images,
persons and signatures, source survivor preference and explicit description choice
are shown. Links/memberships/messages/financial/form transfer inventory is labeled
unknown, never an empty or fabricated preview. Both complete targets are reread
before and after explicit confirmation. Document and electronic-data deletion use
distinct captured prompts; absent electronic data cannot become printed-image
deletion. No/close/cancellation creates no accepted mutation. With valid captures,
master capability remains an error, not a simulated successful merge or deletion.
The missing master body and electronic-data trigger's rollback/begin effects are
exact server gates. The previously verified actual stand image deletion is reused.

`archive-udc-review-final.trx`: **64 PASS, 0 FAIL, 0 SKIP** against the final changed
code: native mark/read-back, fresh/revoked rights, stale facts, Unknown audit,
locked cleanup/retry, existing finished borrows, UDC target/form/path/duplicate
correlation and review cancel/conflict/close. Initial UDC fixtures omitted creation
normalization/property warning acceptance; they now perform the existing source
review, without weakening production admission. Initial mark comparison asserted
ImmutableArray identity; corrected assertions compare actual geometry values.
The first retained-file cleanup failure is preserved in TEMP alongside its passing
regression. All receipts stay outside Git; overlapping checkpoint counts are not summed.

Final display-caption/choice verification: `archive-review-final.trx`, **11 PASS,
0 FAIL,0 SKIP**, adds merge-warning No and explicit two-description selection
with unchanged source descriptions. No broader native rerun was needed for these
additional tests/captions. Final connected GUI
`docview-b-archive-review-070e609ff30d494caa1f7ea8baa88858` passes under the unchanged
Local lease and retained-job supervisor: known inventory/survivor, document No/Yes,
absent electronic-data refusal, catalog/source unchanged, main/native exit0,
whole tree proved, no forced cleanup and StandReleaseSuccess=true. Initial GUI
failures were harness handle/admission timing and a missing explicit Success field
in its result format, all retained in TEMP; no product/guard threshold changed.
Available B-owned assignment scope is ready for coordinator review. Native gates,
unsupported capabilities and A-owned reconciliation follow-up remain qualified in
the final handoff; registry rows retain InProgress for native acceptance.