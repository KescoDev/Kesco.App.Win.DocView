# Archive replacement47 — source decision, agent A, 12.10.2026

Status, 25.10.2026: **user approved option B, explicit legacy-compatible non-atomic
replacement for all three branches**, coordinator assignment `89c1e430`.
[ADR0007](../../adr/0007-document-save-protocol.md) records the updated decision.
Native `LegacyNonAtomicReplacementAvailable` is distinct from atomic capability;
`AtomicReplacementAvailable=false`. Source implementation and targeted unit/worker
checks do not establish actual native save acceptance: three-branch SQL/master/COM/file/reopen
acceptance is recorded per branch in the [A65 runtime progress](../../audits/agent-a-document-save-65-2026-10-25/r65-native-completion-progress.md): actual ordinary replacement and fresh reopen; existing printed replacement followed by reconciliation/original finalization without image replay and fresh reopen; exact existing-first remainder continuation with one second RPC and separate fresh readonly verification. Product pin `52e74f99`. Live-original-owner remainder UI acceptance, original user PDF incident and corpus boundary acceptance remain separate gates. This is scoped evidence, not full A65 acceptance. New document, new rendition/copy and durable retained
remainder remain separate operations.

Historical source review, 12.10.2026:
Baseline d39c8cd35c4390089772b71376e85e2453d15c8a; coordinator assignment601acad2.
Source inventory under docs/audits/agent-b-native-contracts-fax-2026-10-10/source
was read, not installed or invoked. No DDL/options/permission changes or user writes.

## Existing edited image

Legacy AddDBDocDialog.SaveAfterAdd stages a private GUID basename, validates pages,
then DocImageDALC.DocImageFileUpdate sends archive, basename, format/pages, positive
document/selected image input-output IDs and Main=0. Source SQL validates access,
archive/network locality, signatures, format and modification time relative to
signatures. It commits image/document/archive metadata and deletes virtual rotations
**before** master.sp_CreateDocImage. File COM work, size/date, replication and
notification follow. Legacy deletes its previous image only after update success;
that later effect cannot undo a successfully changed file.

There is no expected-revision argument covering the fresh read, metadata commit and
native file replacement. Another legacy writer can mutate that image in the gap.
RPC identity alone does not prove bytes/final metadata. A lost reply or COM destroy
failure may follow effects. An outer transaction does not make files atomic and
changes the permitted DB pattern. Unknown dispatch must not be blindly repeated.

## Existing printed form

The full insertion matrix includes positive document ID and matching printed-form
type. SQL checks document/type/signatures and removes prior matching images inside
its metadata transaction **before** replacement file publication. COMMIT precedes
the external file helper here too. A later file error/unknown outcome can leave a
partially changed form set. There is no original version token spanning the old
set and publication. Before the 25.10 decision, CheckAsync refused matching existing
forms. It now requires explicit typed full-set replacement inventory and validates
every prior matching image revision, signatures and original main pointer with fresh
bracketed reads. After RPC, prior IDs must be absent and exactly the new matching
form image must be present; physical bytes remain independently verified.

## Retained page remainder

DocControl.SaveNew uses the full Insert matrix with positive old document/image
input-output IDs: archive/basename, type0, empty name/number/description, **local**
date, protected0, Main, format/pages; storage/printed-form fields omitted.
Current BuildRemainder already preserves it. Reduced DocImageFileUpdate is not a
substitute. First SavePart success and retained remainder have independent durable
journal/artifact ownership. Second save requires its own explicit review/identity.
It has the same uncovered concurrent-writer/file-commit window. The approved native
second operation now uses this full matrix, with captured original Main/local date,
its own durable second fence and exact independent recovery. Unknown second results
retain companion ownership; native persistence independently refuses release before
both first and second terminal evidence. Genuine observed pre-admission rejection
uses a conditional private no-dispatch allocation fence, not a missing-journal guess.
First success remains separate; copy/discard is not claimed as replacement.

## Approved decision and implementation boundary

The user approved **explicit legacy-compatible replacement** on 25.10.2026;
ADR0007 accepts the actual original concurrency/partial-effect limitations.
Retain exact wire matrices, immutable capture, fresh rights/signatures/revision,
one dispatch, durable journal, metadata **and actual file/pages** reconciliation,
no retry on unknown, no schema or pseudo-CAS/session lock. Do not claim atomicity.

`SqlNativeDocumentSaveRepository` implements ReplaceImage and existing PrintedForm
branches; native second remainder selects `BuildRemainder`, never reduced FileUpdate.
Fresh image/property rights/signatures include internal-use kind101 and later
document signatures (`SignedAt > image.ModifiedAt`) for every physically affected
image. Existing signatures of unrelated images do not grant an invented whole-document
physical-write prohibition. Main observations are carried in the durable intent and
compared again in the repository's final pre-RPC check and exact content receipt.

Required acceptance still must
review exact old IDs/form/pages; retain first success if second fails; reconcile
unknown results before a distinct user-requested attempt. B's imaging integrity
evidence remains independent; A does not merge its branch.

The former ADR-decision gate is resolved. Disposable authorized native-write fixtures
and actual reopen remain runtime evidence requirements, not refusal of the approved
work; see current [A65 assignment](../../tasks/agent-a-document-save-65-2026-10-25.md).
No actual native PASS is asserted by this decision. Historical review did not change
user documents119/37315. master.sp_CopyDocImage replication is
neither conditional replacement nor a substitute for the new-rendition command.
