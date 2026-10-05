# B13 — explicit completion after partial standalone save

Assignment05.10.2026 before code; extends
[required groups](document-save-finalization-assignment.md). Legacy baseline cda8bc4:
AddDBDocDialog.buttonOK_Click818–852 checks actual IDs then SetDocPersons, returning
on failure; SaveToArchiveComponent.dialog_DialogEvent141–208 continues with links/
message/navigation, SaveFaxComponent.OnDocumentSaved22–28 associates fax. No durable
explicit partial-completion action exists in these sources. DIV-132 authorizes the
new client scenario, **not a native SQL retry workflow**.

## Ordered implementation

1. Neutral non-executable review: original operation/backend/context, exact content
   receipt, current full properties/image/main, required/completed masks, original
   selected persons and link identities/direction/field with refreshed full targets
   and actual direct-pair presence. No filename, lease, graph or dispatch request.
2. Optional port on standalone boundary only. Native finalizer does not implement
   it. Original native RPCs, columns and read-only recovery stay unchanged.
3. Exact journal/content first. Independently inspect canonical file and reread
   current catalog; reject changed content, revoked access, missing ownership or
   unconfirmed prior proofs. Changed link target needs explicit approval.
4. Approval binds actual whole catalog revision and fresh attempt GUID plus current
   country confirmation. Recheck every value/current directory before effects;
   persist immutable attempt capture BEFORE missing-group writes. At most256 total/
   8 per operation. Same attempt never runs again, including lost response. Only a
   new explicit review/approval may attempt still-missing groups; actual private CAS
   state is authoritative. This is not native idempotency.
5. Continue persons → parents/children → fax. Skip confirmed groups. Reuse existing
   stand implementations with neutral arguments, no reconstructed save request.
   Original person/link IDs remain fixed; explicitly reviewed refreshed link
   baselines apply to this attempt only. Exact existing links are not reinserted.
   Fax retains original registered sealed source/acquisition facts.
6. Keep separate group publications/proofs and observed prefix after faults. Never
   reset FinalizationStarted, replace files/IDs, clear history, replay optional
   follow-ups, delete source or checkpoint edits. Finite CAS cannot downgrade proof.
7. Coordinator queues explicit action in existing bounded queue; validate exact
   journal/backend/IDs/artifact before effect, then read-only recovery under an
   independent10s deadline. Only full completion releases preparation/staging.
   Recovery never invokes continuation. Safe typed logging, no review values.
8. Portable MVVM review/confirm/continue/recover owns cancellation and finite close.
   Concrete recovery layout follows in B13 visual phase; no new stage tests yet.

## Acceptance after all B13 logic/visual

Partial persons/links/fax; changed target then raced approval; confirmed groups not
repeated; same attempt refused; fresh explicit decision after partial state;
crash/cancel/lost response at each barrier/group; corrupt/missing journal/content/
source; revoked directory; concurrent CAS; bounds; late journal failure; same IDs;
no native calls or optional replay; finite GUI close. Compilation is not acceptance.
