# Archive replacement47 — source decision, agent A, 12.10.2026

Status: **ADR decision required for all three native replacements**. New document,
new rendition/copy and durable retained remainder are separate supported paths.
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
set and publication. Current CheckAsync therefore refuses matching existing forms.

## Retained page remainder

DocControl.SaveNew uses the full Insert matrix with positive old document/image
input-output IDs: archive/basename, type0, empty name/number/description, **local**
date, protected0, Main, format/pages; storage/printed-form fields omitted.
Current BuildRemainder already preserves it. Reduced DocImageFileUpdate is not a
substitute. First SavePart success and retained remainder have independent durable
journal/artifact ownership. Second save requires its own explicit review/identity.
It has the same uncovered concurrent-writer/file-commit window. Native replacement
remains refused; the UI now says the first save succeeded and archived source was
not replaced. Copy/discard is not claimed as replacement.

## Recommended decision and exact next edits

Recommend **explicit legacy-compatible replacement**, after coordinator amendment
of ADR0007 to accept the actual original concurrency/partial-effect limitations.
Retain exact wire matrices, immutable capture, fresh rights/signatures/revision,
one dispatch, durable journal, metadata **and actual file/pages** reconciliation,
no retry on unknown, no schema or pseudo-CAS/session lock. Do not claim atomicity.

Then narrowly implement SqlNativeDocumentSaveRepository ReplaceImage and existing
PrintedForm branches; compose native second remainder through BuildRemainder;
review exact old IDs/form/pages; retain first success if second fails; reconcile
unknown results before a distinct user-requested attempt. B's imaging integrity
evidence remains independent; A does not merge its branch.

Until the ADR decision, these three refusals are **not task completion**. A
disposable authorized native-write fixture and actual reopen are additional gates;
user documents119/37315 were not changed. master.sp_CopyDocImage replication is
neither conditional replacement nor a substitute for the new-rendition command.
