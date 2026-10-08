# B-COMPLETE-1314: native completion work

Initial source `6760f89b72803fbe2da5af1e35f9b6ec46ba0dd2`, product `614c811`.
This is the implementation ledger, not an acceptance receipt. Guard438ee53,
cache OFF and schema/column checks OFF remain mandatory.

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

Native SQL/store, worker staging, boundary, actual desktop wiring, mutations,
archive output and final A integration are in progress. The ordinary non-sysadmin
operator must be verified separately from the existing sysadmin stand accounts.
No Native/Stand/Production acceptance is claimed by this initial ledger.

Final handoff will record exact identities, installed procedure hashes, first
failures, actual owned-process exit, original/foreign integrity and remaining
access/contracts. A merge will use its exact final published new completion SHA.
