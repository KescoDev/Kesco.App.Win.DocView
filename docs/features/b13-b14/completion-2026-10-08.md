# B-COMPLETE-1314: native completion work

Initial source `6760f89b72803fbe2da5af1e35f9b6ec46ba0dd2`, product `614c811`.
This is the implementation ledger, not an acceptance receipt. Per-invocation process ownership,
cache OFF and schema/column checks OFF remain mandatory.

## Final available-package disposition, 09.10.2026

This table supersedes the chronological checkpoint claims below. Implementation,
scoped stand verification and production acceptance remain different states. The
available source/UI integration and its regression package are ready for review;
B13.01/B13.02/B14.01 remain InProgress where the exact gates below apply.

| Path | Current implementation / verification | Exact remainder |
| --- | --- | --- |
| Native new document | Original SQL/master, real Temp/server file, IDs, required completion and captured follow-ups; PDF37310/421 and TIFF37309/420 Save/reopen/actual new editor/normal close PASS | Ordinary non-sysadmin Windows/SQL/ACL acceptance; production environment |
| Current editor Save | Native all/selected capture reuses original artifact provider; selected rotated TIFF37313/424 is physically one page3200×2400, original2400×3200; dirty state preserved until explicit Undo | Native page-remainder replacement is not enabled; original draft/file retained |
| New rendition / incoming | Original native new-image boundary and acquired held source; valid/invalid/mixed, NewDocument and AddToCurrent stand receipts already PASS | Printed replacement/copy/in-place mutation need the original full-revision atomic authority required by ADR0007 |
| Recovery | Original protected intent/journal, exact actor/backend/IDs and independent canonical read; Unknown never redispatches; simulator explicit missing-group continuation is verified | Native continuation port deliberately not implemented under its standalone-only assignment; no durable approved native missing-group/write-proof contract |
| Merge / image/document/eform delete | Original installed procedure/trigger/helper inventory audited; confirmation and precise capability refusal implemented | Original helper separate connections, effectful Mode0 and post-commit effects do not prove atomic full-facts/operation correlation; no invented replacement workflow |
| Archive/editor Download | Selected/multiple/related variants, name/reason, editor pages/order/crop/annotations/stamps, real Download log/physical TIFF/PDF mark, collision CopyName/Replace/Skip/Cancel, immutable finished transfer and cleanup | Fixed local NTFS publisher only; explicit UNC refusal. PDF mark prepared output≤64MiB/1024pages; bounded refusal verified, no cache/budget increase |
| Archive Email / Print | Exact final A pin merged; native producers with independent Email/Print rights and original audits/finished holds; Print catalog/preview/normal close stand PASS, no submission/audit | Actual EWS delivery and print/driver acceptance USER_DEFERRED. Current native Print producer captures full selected archive image; current-editor crop/subset Print is not claimed |
| Fax source / Mail | Actual SID folder and fax/file authority, held snapshots, original B13 Save/association and pinned recovery; native FaxFolder Mail with protected original binding and Accepted-only legacy mark | Stand has zero authorized fax folders/rows; real native fax UI, mail and server/number acceptance USER_DEFERRED; telephony job receipt/reconcile contract still gated |
| UDC Return | Durable current-user original job/target/intent binding, dispatch/Return barriers, exact v6 job+callback+held TIFF inspection, native B13 save/recover; committed result survives cleanup/navigation failure | Real UDC v6/PDF24/profile/job acceptance USER_DEFERRED; missing original job/completion evidence refuses, no reprint |
| Common diagnostics | Original ILogger/compliance/error-letter pipeline; safe phase/stack/HResult/32/33 vs5, original operation identity and retained cleanup; real file-sharing regression | SMTP/external delivery verification USER_DEFERRED; no raw message/path/document/address logging |

No new SQL/schema/options/grants, simulator fallback or common agent lock. Protected
editing-host user file and experiments remain untouched. Original lookup query text
is unchanged; Storage0 maps only to the authorized server fixture, not paper-original
authority. A's moving visual branch is not merged. The final audit reports pin
source/tree/binaries/tools and retain initial failed receipts separately.

Final affected regression `b-completion-final-available-package.trx`:316 passed,
0 failed/skipped,8m32s; includes real standalone worker recovery with explicit
DOCVIEW_TEST_SAVE_STAND=1, not native mutation acceptance. Release WPF and actual
helpers build0warnings/errors; focused format+verify and PS syntax pass. Final
`native-editor-selected-save-final` passed on that final built source, with normal
application exit, original/source hashes unchanged and actual newly saved editor
inspection. PrivateInvocation, SharedLock=false, MutexReturned=true,
ReusableStand=true. Earlier37311 UIA transient-disabled failure remains retained;
the harness retries only a confirmed pre-invoke ElementNotEnabled refusal while
waiting for the read-only editor entry, never successful Save or another RPC.

## Observed original save chain

Read legacy `DocImageDALC.DocImageInsert`/`DocImageFileUpdate`,
`AddDBDocDialog` and the installed `dbo.sp_ИзображенияДокументов_InsUpd`.
The existing `SqlArchiveImageProcedure` preserves this exact RPC descriptor
matrix, including absent optional arguments and distinct reduced replacement.
Installed master dependencies are present; the former missing-master blanket
gate is obsolete. No install/repair/DDL/options/grants are performed by this work.

| Phase | Actor / original effects | Commit and evidence | Recovery / cleanup |
| --- | --- | --- | --- |
| Captured client source | Existing editor/preparation worker captures the exact revision/held import; converts to inspected TIF/PDF | Existing artifact descriptor, pages/length/SHA256 and reserved leases; no SQL write | Cancel/error before dispatch permits owned preparation cleanup; original remains |
| Archive Temp | Client copies one closed `~GUID.TIF/PDF` into configured archive `Temp`; SQL catalog supplies archive/root, never UI text | Existing private artifact/stage ledger seals exact bytes and root identity | Finite owned worker; partial create remains in original ledger; no foreign deletion |
| Admission | Original SP requires local archive Net matched by `master.sp_GetIP`, current SID employee and visible document/image | Fresh actor/archive and complete destination revision; client read is not server CAS | Missing local mapping/ACL refuses before dispatch; no simulator fallback |
| Metadata transaction | Original SP writes Documents/Images/copy membership, deletes rotations and may delete previous printed rendition; triggers own audit/defaults | SP's own transaction, no client transaction; actual InputOutput IDs are observations | IDs after failure do not prove valid physical content; Unknown prevents replay |
| Server file phase | Original `master.sp_CreateDocImage` invokes KescoDocs; server moves original archive Temp to ID-addressed file | Metadata COMMIT precedes file action; no atomic DB+file promise | Lost response preserves journal/stage/private evidence; no client substitute move |
| Image metadata / replication | SP assigns size/modified/saved timestamps/main image and queues original replication | Read current authorized metadata plus independent physical hash/page evidence | Cannot infer commit from an ID, size, vanished Temp or successful RPC alone |
| Persons / links / fax | Existing original `SqlDocumentSaveFinalizationStore`, separately ordered source operations | Confirm each group and retain already confirmed groups on later failure | No new enclosing transaction, automatic rollback or replay of content |
| Work / message / open / CreateEForm | Existing captured follow-up ports only after confirmed content and required completion | Native IDs and explicit choices; IE/web gate is independent | Optional failure leaves actual committed identities; notifications are not resent automatically |

The installed image-save definition contains an additional `COMMIT TRAN` in
its success tail after the earlier metadata COMMIT. This is an observed source
contract hazard, not permission to alter the procedure. A late RPC error remains
Unknown with any actual observed IDs; only explicit original-identity recovery
can inspect the resulting metadata/file. No repair is hidden in the client.

Conditional in-place replacement still needs proof against concurrent legacy
writers. Existing ADR0007 requires refusal until that capability is established;
a fresh client read alone must not enable it. Copy, merge, document/image/form
deletion and printed replacement retain separate source matrices and gates.

## Implementation / verification ledger

Native SQL/store, physical worker staging and boundary are implemented:
`SqlNativeDocumentSaveRepository`, `NativeDocumentSaveStaging`,
`NativeDocumentSaveBoundary`. Original per-user `ProcessDocumentSaveJournal` and
`ProcessDocumentSaveArtifactStore` are reused. The worker accepts a separate native
archive mode and rejects simulator roots; it never publishes canonical files.
Only original SQL/master moves Temp. Known actual identities are confirmed by
current authorized metadata/copy membership plus worker SHA256/page evidence.
Lost/coerced outputs stay Unknown; no title/size/date matching or redispatch.

`NativeDocumentSaveDesktop` borrows `DocumentEditingRuntime`'s actual provider and
registry. `Menu.Save`, `Menu.NativeRendition`, `Editor.NativeSaveAll/Selected` and
`Menu.NativeRecovery` are connected. SaveAs captures the actual editor graph before
discovery; original dirty state remains. Recovery selects the original actor/native
journal identity and uses existing recovery UI, never discovery or content replay.
No pending journal is not proof of a save. Durable original completion requisites/
links/fax capture is still required for native explicit missing-group continuation;
that button remains disabled. Generic incoming/fax/UDC wiring depends on exact A
handoff and is not claimed connected by these ordinary local entries.

`Menu.ArchiveImageOutput` captures current selected document IDs and preview variant.
`ArchiveImageDiskOutput` / portable view / owned window use the existing provider,
fresh independent Download rights, original logSaveDisk writer, actual audit mark,
finished borrow and per-file workflow. Metadata load does not audit or acquire bytes.
User selects variants/order and TIFF/PDF. Current bounded capabilities:16 total
images,1024 rows per lookup directory, local fixed NTFS, copy-name collision policy.
Related expansion, active editor graph native output, overwrite/skip review and
UNC publication remain separate unfinished capabilities; local-folder output is
not a substitute for archive authority. Independent Email/Print remain A consumers.

### Original mutation inventory and distinct gates

Installed `master.dbo.sp_Delete_Документ` and `master.dbo.sp_Delete` exist and their
bodies were read, together with original `Deleter.wsc`, image deletion procedure,
document/image triggers and all three installed electronic-data triggers. The
old missing-master/body claim is obsolete. Merge's original RPC takes removed ID,
surviving ID and `@Выполнить` (legacy supplies DbType.Bit); cascade uses survivor−1.
Same IDs are refused and cannot be success. Printed image and `vwДокументыДанные`
are distinct deletion targets. Image deletion writes the original deleted-image
tombstone, commits, then updates document/main state; physical canonical deletion
is a different operation. Main/signatures/output history remain original guards.

**Mode0 is effectful:** merge deletes direct link-order rows and may delete electronic
data before calling Deleter, then commits. Deleter also runs `Synch`, which mutates
the original relation metadata based on `sp_fkeys`, and uses separate integrated
ADODB connections,20 connection slots and100 statement batches. Current stored
document relations count0 does not prove no transfer inventory: Synch creates it.
No diagnostic calls these mutation procedures, including Mode0.

`tДокументыДанные_InsteadofDel` first unlinks bank-client rows/deletes MTR positions,
then enforces one-form/printed/signature/basis guards; a form-only document causes
ROLLBACK→BEGIN→master document deletion. `tДокументыДанные_Del` normalizes links and
person positions and sends original UDP14. Server service identity/bypass is not
desktop operator authority. No new client column writes, outer transaction, new
helper calls, trigger repair or SQLService impersonation is introduced.

Native destructive commands remain unavailable: original procedures do not accept
captured full revision/operation correlation, and their separate helper connections
and post-commit effects do not establish the existing atomic full-facts/deletion
proof contract. This is an exact remaining implementation/authority gap, not a
missing installed runtime. Merge/document/form deletion are not implemented by
this checkpoint; image deletion's existing simulator does not prove native parity.

### Actual access evidence / bounded capability disposition

Actual Windows-auth actor is the synthetic admin employee 4, a SQL sysadmin.
The earlier denial case verified the then-current GetIP failure, zero local Net
mappings and Download mask 4. That evidence is historical, not a current blocker.

After the user's stand configuration update, original master.dbo.sp_GetIP returns
code 0 and 127.0.0.1 for actual HOST_NAME=AIMACHINE. Archive 1 now has local Net
mappings 127.0.0 and 192.168.18. Explicit user authorization covered adding test
application roles 22/25/26 and their assignments to admin; current mask is 7.
No schema, procedure, or server-option changes were made by B.

The native-output-third actual UI case confirms native archive discovery and one
archive-selected Download: one output file and one original logSaveDisk audit row,
with original archive paths/lengths/hashes and document/image counts unchanged.
Application and owned helpers exited; Local lease returned and fresh inventory
was empty. Stand handed to A with STAND_RELEASED at 13:21 UTC. This is sysadmin
smoke, not ordinary-operator acceptance. Actual save dispatch/reopen is still pending.
See docs/audits/agent-b-b13-b14-completion-2026-10-08.md for the precise receipt.

After stand release, source-only changes add per-image base-name input captured
immutably with format/pages; empty names retain the existing automatic naming.
Invalid logical names, short reasons, duplicate/out-of-range pages and excessive
audit destination length remain editable before submission. Focused regressions
are prepared; these latest changes have not been built or run while A owns the
stand. Collision behavior remains CopyName, and UNC/current editor/related-document
capabilities remain outstanding. Wrapper cleanup now returns the mutex in finally
even if directory creation or report writing fails, disposes the handle and restores
environment in nested finally. STAND_RELEASED requires confirmed process exit.

PDF mark capability remains ≤64MiB prepared output and≤1024 pages because PDFsharp's
Modify reader eagerly materializes indirect objects. The isolated worker remains
bounded; this change does not raise memory/cache limits. `ArchivePdfMarkBudgetTests`
checks refusal for a sealed64MiB+1-byte boundary input and valid1025-page PDF before metadata
rewrite, preserving original/prepared hashes. Existing selected physical TIFF/PDF
mark tests independently read back ImageDescription/Keywords and native geometry.

Legacy `SendDocumentsFromArchiveDialog.UseParametersToSave` is explicitly false;
its guarded branches are inactive. This checkpoint does not introduce a new output
settings SQL workflow. No output-defaults placeholder is counted as missing native work.

Verification: new native worker5 initial cases, native SQL repository7 cases,
archive presentation3 cases, PDF budget2 cases and native shutdown-transfer2 cases
pass. The precise final receipt counts/hashes and preserved first failures belong
in the checkpoint handoff; no full suite or repeated validation baseline was run.

Final handoff will record exact identities, installed procedure hashes, first
failures, actual owned-process exit, original/foreign integrity and remaining
access/contracts. A merge will use its exact final published new completion SHA.

### Native save execution after authorized fixture corrections

User authorized completing the synthetic organization: person 1 now references
synthetic business project 1 and has one current legal-entity card. The original
vwЛицаХолдингаАктуальные now admits that person. No schema/procedure changes.
First native UI attempt stopped at requisite validation before dispatch; the
harness also had a missing-element visibility predicate, corrected explicitly.

The next native UI dispatch returned observed IDs 37301/37301 but SQL error 547
rolled back metadata. Original RPC defaults missing original storage to 0; the
stand has storage 1 but no storage 0. That operation was not resubmitted. A separate
explicit UI attempt with original storage 1 advanced to error 2812: the installed
image-save procedure calls sp_IsWorkingTest before COMMIT and server move, but the
object is absent in both Documents and master. master.sp_CreateDocImage exists.
This exact dependency blocks positive save/reopen. No stub/ALTER/install was made.

Original native journals retain operations 4759474e-bc73-4e0e-92dd-2eceedcac504 and
82eff945-0e8e-4570-ba96-dcc3b3a91af3 at ServerReturned with actual observed output IDs.
These IDs do not prove committed rows or a canonical file. Owned sealed Temp/private
artifacts remain for reconciliation; no automatic retry or guessed cleanup. Source
PDF stayed unchanged and both actual application trees exited. The observation
harness reports CompletedAccepted=false; Success means the observation/teardown
completed, not positive save acceptance.

Shared stand admission has been removed by the user's later explicit instruction
(commit e2bc823). Checks are per invocation; no waiting for another agent's release.
Focused private Guard checks: 25+19+17 pass. Affected native seams: 32 pass, 0 skipped.
Release build: 0 warnings/errors. Related selection now expands direct links only
on request and retains per-image authorized origin through final release review.
Linked choices are initially unchecked; further expansion requires another explicit
selection. Aggregate inventory is bounded; overflow refuses without partial append.
Collision review implemented and checked: CopyName default, explicit Replace, Skip,
Cancel; DIV-140. Focused regression 116 passed, none skipped. First run had 4 failures
(cancellation receipt regression and File.Replace conflict with identity pin); second
run had one assertion requiring Locked where Windows rename reports AccessDenied.
Fixed cancellation provenance, retained read-only pin with same-directory overwrite
rename; locked target accepts either typed OS denial, preserves bytes and cleans up.
Before/after commit cancellation and original source hashes are covered.
Focused format/verify passed; actual Release WPF/helpers build 0 warnings/errors.
Native UI native-output-collisions-first passed all four policies after initial
Download: five original audit rows, two final 8471-byte files, selected archive
source unchanged, no replay, own app/processes exited. Actor remains sysadmin.
Archive-root overwrite exclusion is implemented; UNC capability remains unavailable.

### Later evidence: supplied procedure and current-editor Download

The user supplied legacy_addons/master/sql/sp_IsWorkingTest.sql to resolve the exact
Save dependency. Installed its original Windows-1251 batches in local master,
including its original grant to the already-existing Domain Users principal.
SHA256 FB1EDF1D863D1127AEF253846DF90FC0E75F5BF7A04E69552358B2ACFA5ACF79.
No server options, unrelated schema or replacement procedure body were changed.
The previous missing-procedure gate is now historical.

Native Save now commits real document/image rows and the server creates the canonical
PDF. The first observation committed synthetic document 37303/image 411; its harness
timed out at the Send follow-up, not at SQL Save. A later distinct intent committed
37305; native-save-provided-procedure-fifth observed exactly one new marked document,
closed Send without sending, preserved source bytes and exited its owned process tree.
UI says document saved, additional actions incomplete (optional message cancelled).
CompletedAccepted=false in the observation harness is intentional; this is not a
claim that all follow-ups or ordinary-operator acceptance passed. First harness
failures are retained: missing follow-up handling, disabled message toggle, result
wait/requisite wait. No previous uncertain save was resubmitted.

Current-editor Download now captures the exact draft revision, selected/all included
pages, annotations/transform decisions through native preparation; immutable output
survives later graph changes without resetting dirty. Original archive lease/facts
and independent Download rights remain mandatory. New queue/ownership tests cover
stale revision, subset geometry, duplicate attempt and cancellation after preparation.
Focused affected tests: 22 passed, none skipped. Format/verify and Release build passed.
Native editor GUI reopened saved image 411, rotated a page, downloaded the selection,
retained undo/dirty, then undid and returned to preview. One original audit, source
unchanged, actual process exit. Independent PDF read-back: one selected page, swapped
visible dimensions (quarter turn), physical audit Keywords; 1 test passed, no skip.
Final A package is now published at f7dd2b059a8e73c9fddd56f1fa962d9ab41deea6;
its independent tested source is e1e2b2faa1174ce284f2f2f045b46ab362afad4b.
Exact merge and shared wiring follow this B checkpoint.
### Exact final A merge and native incoming integration

Merged final published A f7dd2b059a8e73c9fddd56f1fa962d9ab41deea6 without conflicts:
merge 089e100e7db0c10a8dded171ea04798084c3203d, tree
fcec16d9f41d81b27e05eaba0125de242fdcccd9. Focused affected merged tests:
146 passed, none skipped. Real Release WPF/helpers build passed. Independent
A source completion does not by itself accept shared native producers or devices.

B now routes exclusive native-print-worker and native-incoming-worker protocols
before normal application/logging/SQL startup. NativeIncomingDesktop binds an
explicit DOCVIEW_INCOMING_ROOT to local/isolated UNC source, the existing artifact
provider, original B13 coordinator and stable native actor recovery authority.
New-document requisites capture does not dispatch; SingleFileAcquisitionSaveConsumer
retains ordered original holds, prepares all files, then dispatches exactly once.
Native AddToCurrent is connected through the separate captured-target review. Preview reads the same held file through the bounded worker and
retains failed cleanup until explicit close. No simulator fallback or source deletion.

native-incoming-second: actual UI incoming selection/preview -> native requisites ->
SQL Save completed, one marked document, canonical PDF hash equals source. Optional
Send follow-up closed without sending; source unchanged and owned processes exited.
First harness run failed because keyboard Home did not select an asynchronously
loaded grid row; fixed by waiting for fixture inventory and selecting its UIA row.
native-incoming-invalid-first: valid PDF plus corrupted TIFF refused before metadata
creation (zero own marked documents); both original files unchanged, app exited.

Native editor second GUI reopened document 37305/image 413 from the new successful
Save, rotated and exported its selected page. Independent PDF read-back again passed:
one page, correct rotated visible geometry and physical audit Keywords. This supplies
actual native PDF save -> reopen -> edited output evidence, not just DTO agreement.
native-scanner-first passed actual main-menu chooser and isolated WIA discovery:
zero devices, capture disabled, no selection/capture, no SQL output audit, own worker
and application exited. This verifies native startup/menu/adapter lifetime only;
hardware acceptance remains false. DIV-141 records the replacement before activation.
Focused format/verify and actual Release build passed for these shared bindings.
### Native zero-storage TIFF and captured AddToCurrent

The user authorized synthetic storage code 0 on the dedicated SQL stand. The row
was created through the existing storage trigger; identity state was restored.
The original lookup SQL remains unchanged. Null original-storage intent continues
to use the original procedure default 0. No client/schema/procedure repair.

Native AddToCurrent captures the real read context, complete property/image facts,
main image and signatures before opening the incoming window. A window-owned nonce
binds this capture; it is not a database/editor identity. Actor and unchanged facts
are checked before and after review. A signed target is refused. The new capture-only
rendition review confirms choices without preparing, dispatching, owning the borrowed
registration or claiming save completion. The original acquisition consumer then
prepares all held sources and submits one original B13 intent/journal operation.

Native GUI native-incoming-add-first: one new TIFF image in document 37306, canonical
bytes equal the held input, original retained, actual app/worker drain. Native TIFF
417 was reopened and rotated in native-tiff-editor-download-first: one finished TIFF,
one original Download audit, dirty/Undo preserved, original bytes unchanged. Independent
TIFF decoding confirms one page, swapped dimensions and source-image-correlated #D
ImageDescription. Focused final tests:27 passed, none skipped/failed.

Native rendition first dispatched before the zero row existed and failed SQL547;
original operation 4c1077ae-2b53-4291-88cf-0fd4d9345a48 remains in its journal without
redispatch. After zero insertion, native-rendition-zero-storage-second confirms
business save, but its original overall cleanup receipt failed. The observed remaining
PID was the launcher's pre-existing conhost; it exits with the launcher. Guard now
allows only that exact preflight host identity, not changed/reused identities or its
children. 21 guard checks passed. Later AddToCurrent/editor runs passed full release.

### Native selected-image Print and common diagnostics

The main Send/Print command now captures the selected native archive image and
opens A's real Print window through an awaited owned construction. Separate Print
rights and original single-image LogPrint are required; Download authorization or
LogSaveDisk cannot substitute. Preview is audit-free, uses the same native rendering
and printer surface, and never submits. Submission requires explicit printer config
and DOCVIEW_NATIVE_PRINT_ENABLED=1. Unknown submission/audit is not replayed
(DIV-142). Current producer supports the selected image's full captured page order;
EForm/template rendering and driver raster beyond the worker budget remain explicit
capabilities to finish/test, not silently reduced output.

50 focused Printing tests passed initially. Native-print-preview-third and
native-print-logging-fourth passed real SQL selection of document37306/image417,
TIFF raster preview, actual isolated printer catalog, disabled-send refusal,
close/reopen and parent-close/child drain. Source unchanged, Print/Download audit
deltas0, queue unchanged, own processes exited and private mutex returned.
First harness failures (localized refusal text/menu readiness) are retained.
No actual job/physical print accepted. The user deferred real EWS/mail/device/driver
acceptance to the working test domain; implementation and available stand checks
continue independently rather than inventing endpoint/hardware evidence.

Common ILogger correlation now spans B13 queued Save/Recover/ContinueCompletion,
confirmed receipts/native Temp stages, B14 capture/audit/marked bytes/publication,
per-item skipped outcomes and retained cleanup/recovery. Unexpected errors supply
safe exception stacks to the existing project-wide provider/mail collector.
Production error HTML uses byte-identical legacy Kesco.Lib.Win.Log Letter.xslt;
the SMTP pipeline/rate limits/default disabled stand configuration are unchanged.
The final affected diagnostics/privacy/lifetime suite passed130, failed0/skipped0;
focused format/verify and Release WPF/helpers build passed with0warnings/errors.
Actual native preview JSONL contains the original operation IDs and closed stages.
See docs/logging.md for event ranges and how to collect complete safe diagnostic
chains. Logs are not server idempotency or proof of delivery/commit; journal and
read-only reconciliation remain authoritative after lost responses.

### Native Email producer and EWS composition

Native main-menu Email and Mails now capture the actual image/context/actor and
use A's exact accepted EWS transport with Windows auth and explicit scope.
ArchiveMailPreparation supports a bounded multiple-image capture with selection
of original attachments, separate CanEmail, fresh metadata/property/seal checks,
the original LogEmail image×recipient matrix and #E native output through the
existing provider. Main-window invocation captures actual selected document IDs
and a selected variant for a single document; multiple documents supply their real
native image inventories with explicit capacity refusal. Editor selection expansion
still remains separate from this archive Email capture.
All attachment handles stay read-only until awaited delivery/cleanup. Failed
partial preparation remains owned; final close drains the original source owner.
Original audit rows and accepted UID correlation survive restart in DPAPI-protected
private metadata; pending/lost audit never permits another INSERT or send.
Reply/Forward are explicit opt-in under DIV-144 and fresh original SQL membership.
No unconfigured network/default sender/folder or simulator fallback.

59 affected Mail/finished-delivery tests passed after producer fixes; the later
expanded native mail+error-email+compliance suite passed86, zero failed/skipped.
New actual-DPAPI tests cover independent rights, revoked/changed facts, original
four-row audit/last-recipient marks, selection/substitution, partial failure,
restart/partial correlation, lost audit without replay, retained cleanup retry.
Common real JSONL sink tests distinguish401/known SOAP denial/unknown provider code/
lost send and prove OperationId/RequestId correlation without private content.
First failing test receipts are retained (fixture IDs/masks and ImmutableArray
assertion overload corrected, no product authority checks weakened).
Real EWS/mail/device/driver acceptance remains user-deferred to working test domain.
Overall B package remains IN_PROGRESS pending native branches/integration below.

Final expanded Mail/finished-artifact/Print/error-email/compliance run passed105,
failed0/skipped0. The additional16-image×100-recipient case persists/reconciles all
1600 original audit IDs. Bounded compression before the existing128-KiB DPAPI
transform supports that declared matrix; decoded metadata is capped512KiB, no
document/attachment/body/address data. The first maximum-matrix failure receipt
is preserved; no SQL replay was introduced. Native worker PDF mark verification
passed2 cases (#D/#E, existing Keywords and original preserved). Latest affected
Release WPF/helpers build and focused format/verify passed, no warnings/errors.
## Native fax composition checkpoint, 08.10.2026

Actual incoming/outgoing folder menu factories now resolve SID-visible SQL folder
paths and actual rows, open held local/UNC files, and use common B13 capture-only
review/Save/FaxAssociation. No telephony, fabricated ID, source deletion or simulator
fallback. SourceFileName and association are freshly compared before dispatch;
separate reads do not grant server CAS. Repeated uncertain saves recover the pinned
operation; root shutdown releases snapshots after save-queue/durable handoff.
29 focused cases passed0fail0skip (native-fax-second.trx), including actual TIFF/PDF
held capture/repeated source preparation, substituted authority/association/name,
partial cleanup, original SQL admission and legacy SID-view access envelope.
First21-case receipt is retained:17pass4fail, two self-reader deadlocks corrected by
checking the continuously held finished handle; two test assertions corrected for
an uncreated workspace after early denial. No guards or SQL patterns weakened.
WPF/helpers Release build and focused format/verify passed, no warnings/errors.
Current native SQL stand has no fax folders/rows, so no native fax UI/save receipt
is claimed. Actual EWS/telephony/device acceptance remains USER_DEFERRED. Package
stays IN_PROGRESS for the other native branches and specific remaining contracts.

Post-commit/device diagnostics checkpoint: native-device-postcommit-final.trx
passed67/failed0/skipped0. It includes lost-response/recovery, safe full cause
stacks/privacy, actual missing-worker launch and confirmed-person prefix followed
by failed fax association; expected denial does not generate Error/support mail.
NativePrintProcess transport/cleanup causes no longer disappear in closed-result
translation. Native selected Print preview rerun native-print-logging-fifth PASS:
actual catalog/raster/reopen and parent close, audit deltas0, originals unchanged,
actual owned exit and reusable private mutex release. Physical submit disabled.
Source for this receipt is the working tree under2e5837b with the exact built
logging changes, not an assertion of testing a later committed SHA. Release/helper
build, focused format/verify passed. Native continuation assignment currently
authorizes the optional port on standalone only; native restart remains read-only
without original protected requisites and independently proven group authority.
No new native retry workflow was introduced to hide this remaining contract gate.

### Durable UDC native dispatch/callback/Return connection

The actual submitted Print intent now creates the original target capture through
DurableUdcPrintAdapter, preserving A's unchanged consumer and original native Print
rights/audit/isolated driver. FileUdcJobStore protects bounded private metadata with
current-user DPAPI, records dispatch before driver entry and binds only a real
observed job. Repeat/lost-response reconciliation queries that original job only.
Nonce filename must round-trip exactly to the stored actor/doc/image/form intent.

DOCVIEW_NATIVE_UDC_ENABLED=1 explicitly configures the B wrapper in Program, in
addition to the existing allowed printer and independent submission flag. The
existing Return callback and original single OutFile startup argument now reach
NativeDocumentSaveDesktop after authentication. It retains the per-intent lease,
inspected original TIFF, sealed existing artifact and capture-only native review.
After review, ReturnStarted is durable before existing UdcReturnWorkflow/B13 Save.
Restart/duplicate after that barrier only reads exact original B13 journal and
recovers; a missing journal remains unresolved. No print/save/audit replay,
printer/profile modification, filename-only authority or original deletion.
DIV-146 and contracts-handoff document first-form/printed-replacement and missing
completed-job evidence gates. Real UDC driver/profile/callback acceptance remains
USER_DEFERRED; source wiring is not a driver acceptance claim.

udc-durable-first.trx19pass; second69pass; final129pass; later focused callback-phase
run19pass (overlapping counts), all0failed/skipped. Actual Windows DPAPI/per-intent
sharing, irreversible barriers, exact nonce, original actor/target/job substitution,
lost response→read-only restart, held TIFF→existing simulator B13 and original
retention are covered. Added profile-phase diagnostic test records missing worker
before source open/Save. Numeric sharing32 and actual OperationId reach the common
safe logger without callback path/queue text. Initial build missing Domain using
was corrected; no assertion weakening. Release/helpers and format/verify passed.
Native-print-udc-durability GUI PASS: actual SQL image417 TIFF preview/reopen,
disabled submit, audit deltas0, source unchanged, parent/child/helper drain and
private guard release. Real UDC submit is not claimed. Evidence source is working
tree under5759aab with these changes. Other native branches continue independently.
