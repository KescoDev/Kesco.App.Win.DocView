# B13.02 — merge/delete source contract and portable review

Assignment05.10.2026 before code. Read complete MergeDocsDialog, relevant whole
SimilarDocsDialog.buttonMerge_Click/callback and PropertiesDBDocDialog.SaveDoc,
DocumentDALC.DeleteDoc, DocSignatureDALC.IsDocSigned, DocImageDALC.Delete,
DocControl image-deletion/copy/undo callbacks and complete exported
sp_Delete_ИзображениеДокумента. The dependent triggers and missing master contract
are recorded in [source analysis](document-save-routes-analysis.md).

## Preserve source choice/review behavior

Capture two distinct authorized same-actor document property/image snapshots.
Signature meaning for Similar merge is type<>101, including DSP100; both signed
blocks merge. Exactly one signed document survives. Otherwise exactly one EForm
document survives. Otherwise show the original **document to remove** choice,
first selected by default. Captions are private UI content, never identities/logs.
Both nonempty descriptions require an explicit description choice, even if equal;
one nonempty description becomes the initial choice, both empty stay empty.
No implicit concatenation/truncation. Capture a chosen description at most500chars.
Similar's first description is the property editor's pending DescrStr, while the
second is read from the persisted selected document. Capture the first optional
raw input separately from its full persisted baseline; do not overwrite that
baseline or mistake pending text for server evidence. Conflict types/signatures
still come from actual persisted facts. Original SaveDoc writes properties/persons
only when the surviving document is the current editor's document; a selected
description does not authorize an additional property write to the other survivor.

For the manual choice, warnings match MergeDocsDialog: only when the removed
document has EForm, warn about two EForms and/or different types. Approval is only
explicit Yes; Cancel/No/window close retain input and stop(DIV-126).
Portable Domain rules and MVVM produce a **choice intent**, not a transfer inventory,
permission, server command or successful merge. Actual execution must freshly
recheck both full baselines and complete inventory of links/images/forms/memberships/
messages/signatures/financial data under a proven original master contract.

## Preserve deletion boundaries

Image deletion is one original unqualified sp_Delete_ИзображениеДокумента,
one Int input @КодИзображенияДокумента, no client outer transaction/retry.
The procedure archives metadata then deletes it in its transaction, afterwards
updates main/audit itself and returns1. Client never writes those archive/audit
fields. It forbids main nonprinted, any image signature(including101), and
email/fax/save-disk/print history; original fax join defect is not silently fixed.
Portable immediate image guards cover main nonprinted, exact image signatures and
last content(DIV-013/014); history/current rights remain provider/server-owned.

The inspected client callback does **not** delete physical archive files. It calls
the procedure and then copies a TIFF-named file to a temp backup. Original undo
AddImageToDoc returnsfalse; this is not a proven working restore protocol. Modern
code must not promise undo or physical cleanup from that callback. Durable deletion
intent/independent deleted-row/current-document proof and cleanup ownership remain
assigned execution work before enabling this action; no live delete is added by
the initial pure review slice.

Document merge/delete uses master.dbo.sp_Delete_Документ with original Int deleted,
Int replacement(-1 for standalone delete), Bit execute flag. Master body/transfer/
transaction contract is absent. Do not probe it, emulate it with new column writes,
or save changed properties before an unavailable merge. Form deletion's original
trigger can roll back/start a transaction and invoke master; it remains gated too.
An explicitly unavailable capability is an error state, never successful simulation.

## Acceptance after all B13 logic/visual

### Image-deletion execution slice, before implementation05.10.2026

Use a distinct image-deletion request/result/receipt, never a file-save mode or
fake save checkpoint. Capture OperationId, exact origin/actor, complete property,
image-list and main-pointer baseline. Confirmation belongs to portable view state;
the boundary rechecks again at the mutation. One bounded finite caller-owned
workflow, no automatic retry. A lost response/cancellation requires exact-ID
read-only recovery; missing evidence is unknown, not proof of no effects.

For the standalone catalog, atomically publish removal from the current Images
array plus an immutable private deleted-image proof in the same existing whole-
record CAS. Preserve the original canonical-file operation/stage and every prior
save/finalization receipt. Deleted IDs cannot be reused/reinserted. Proof binds
the before full facts/current content owner, after historical document facts,
remaining images/main pointer and private audit time. Later changes do not erase
it. The file remains intact; there is no TIFF backup, physical deletion or undo
promise. Recovery returns a historical deletion receipt, not current UI authority.
An unsupported old master merge/delete/form is still unavailable before writes.

Preserve original image guards, including exact-image signature101, root rights,
last-content DIV-013/014 and fax history. This catalog only contains explicitly
owned standalone files; native email/save-disk/print history is never inferred.
Future simulated output adapters must record their delivery history before this
capability is shared with them. Native deletion remains unavailable until its
original RPC, independent deleted-row/current-document proof and private intent
are composed; no trial procedure call or new SQL fields are introduced here.
Printed-main deletion selects the remaining earliest SavedAt, as source ORDER BY
Сохранено (ascending); stand timestamps are strictly monotonic. Document audit and
main updates belong to the standalone provider, never Domain/Presentation.

Catalog validation additionally preserves all historical deletion captures and
requires proof for every disappearing current image. Bounded256 deletion records,
existing2MiB catalog ceiling; reaching capacity is explicit Busy, never eviction
of recovery evidence. Fault hooks before/after publication are reserved for the
whole B13 crash/cancel/CAS/UNC test phase. Read paths naturally exclude deleted
Images; opening/replacing a deleted image is denied without touching its file.

Shared editing coordinator reservation(DIV-127): root composition supplies its
actual registry to the deletion service. An existing/opening/retiring owner,
stamp uncertainty/write or save preparation returns Busy before mutation. With
no owner, reserve the exact image until the awaited boundary task finishes;
block new editor/stamp/preparation admission and join release during registry
shutdown. No implicit discard or hidden waiting for UI decisions. A headless
provider without editing composition has no shared registry; it cannot stand in
for the root's active editing lifetime. Recovery is read-only and needs no write
reservation. Test this concurrency after all B13 logic/visual.

Source choice/signature101/100/both-form/type/description cases, exact captures,
Cancel/No/close/deadline with retained input, changed facts after confirmation and
unavailable master before writes. Then exact original image-delete descriptors/
server effects/recovery and history guards with rollback-only synthetic fixtures;
stand mutation ownership/history and finite source-shaped GUI. No new stage tests
are written during this initial logic slice; existing regressions/builds allowed.
