# B13 — replacement of existing printed-form renditions

Assignment05.10.2026 before code. Follow [save](document-save-assignment.md),
[catalog owner](document-save-catalog-owner-assignment.md) and
[archive mutations](document-archive-mutations-assignment.md). Native file capability
remains gated; do not introduce a client DELETE or new SQL workflow.

## Verified source

Legacy baseline cda8bc4, DocImageDALC.DocImageInsert405–454: existing full insert RPC
passes the original optional printed-form Int parameter. In the exported
`01-Документы.schema.sql`, sp_ИзображенияДокументов_InsUpd12100–12156 verifies form/type,
rejects any signature on an existing matching rendition, then iterates **all**
images with that document/form inside the new-image transaction. It calls the
original sp_Delete_ИзображениеДокумента before creating the new image. Metadata COMMIT
precedes the master file phase; native file errors may therefore leave partial effects.

sp_Delete_ИзображениеДокумента8339–8401 checks visible image, ordinary-main restriction,
all image signatures and email/fax/save-disk/print history. It archives/deletes metadata,
then updates main/audit. Printed-main fallback is earliest SavedAt. There is no
physical file delete in this body. No invented SQL columns/audit assignments.
AddDBDocDialog.SaveAfterAdd1077–1117 is a **different** reduced file-update plus
source-delete continuation; do not reuse it as the printed-form insert contract.

## Ordered implementation

1. Pure review captures full target properties, ordered current images/main and
   every image of this form. Deny any signature on a removed image. A replacement
   maintains content even when it replaces the sole printed image; do not apply
   an ordinary last-content delete guard to its intermediate state.
2. Stand admission requires configured form/type/actor/current target and existing
   completed content ownership of every removed image, with no fax history or
   pending target operation. Known stand output histories are not fabricated.
3. DIV-131 requires explicit closing of affected editors. Add one all-or-nothing
   bounded owner-free group reservation through the existing shared registry gate.
   Busy preserves input/source and does not discard edits. At most8 affected images;
   no waiting for hidden user decisions. Stand root registers its actual registry
   once; without it, replacement stays unavailable. Native SQL is unchanged.
4. Before file publication, reserve actual new image/operation identity and immutable
   full replacement capture. First-form inserts retain their normal route. Reread
   exact full target/image/main facts after file publication. Capture mismatch
   refuses pointer/deletion publication and leaves exact pending evidence.
5. The stand publishes new canonical image plus removal of all old matching images,
   main/audit and a **separate replacement history** in one existing catalog CAS.
   This is not an ordinary single-delete receipt: After legitimately includes a new
   image. Preserve every original content operation/canonical file and all prior
   proofs; never reuse IDs or remove file content. New main follows MakeMain; if
   the removed main is not explicitly replaced as main, choose earliest remaining
   SavedAt (new image if no other content). Use no native metadata writes here.
6. Repository checks exact before/after whole revisions, immutable captured old
   owners, matching form IDs, new operation/image/stage, signature/main/audit rules,
   no resurrection and monotonic replacement history. A disappearing image must
   have exactly one new ordinary-deletion or printed-replacement proof. At most256
   replacements and existing2MiB payload ceiling; validate prospective publication
   capacity before file dispatch. Keep recovery read-only and exact-operation based.
7. Release the editor reservation only after the actual dispatch outcome is observed,
   including error/lost response. Required persons/links/fax retain existing order.
   Failed/unknown write never invokes a second file save or deletion.

## Validation after all B13 logic and visual

First versus repeated form, sole/secondary/main/multiple old renditions, both MakeMain
choices, signed/DSP/history/rights rejection, active/opening/retiring editors, racing
acquire/stamp/save, target change before and after file phase, capacity/cancel/CAS,
crash before reservation/after file/after pointer/history and exact restart recovery.
Verify retained old canonical files, no history loss/resurrection, no native calls,
correct full required mask and finite GUI close/recovery. No new stage tests yet.

## Capability boundaries

Simulator atomic metadata publication is intentionally separate from native SQL
transactions/file behavior. It does not establish production parity. Original master
file implementation is unavailable; no trial EXEC/DDL, substitute native procedure,
new column writes or client transaction. External output adapters must provide their
real history before sharing this mutation capability.
