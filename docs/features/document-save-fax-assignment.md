# B13 — fax acquisition capture and original save association

[Trusted fixture/runtime composition](document-save-fax-fixtures-assignment.md)
is the mandatory detailed assignment for synthetic source provisioning.

[Edited acquisition owner](document-save-acquisition-editing-assignment.md)
defines shared editing/output ownership before enabling modified fax save (DIV-133).

Assignment05.10.2026 before implementation. Legacy baseline cda8bc4; sources read
as CP1251. This supplements [save assignment](document-save-assignment.md),
[route analysis](document-save-routes-analysis.md) and the
[private catalog owner](document-save-catalog-owner-assignment.md). B13 remains
logic InProgress; do not add the new test corpus before all supported logic/visual.

## Source-proven call paths

| Source | Inputs, behavior and effects |
| --- | --- |
| `SaveFaxInComponent.Save`65–88 / `SaveFaxOutComponent.Save`69–90 | Read exact fax row; absent row or non-null joined image stops the save. Sender defaults come from sender-address contact lookup; recipient from fax folder. Missing defaults become ID0/empty name. Then call base archive save. |
| `FaxInDALC.GetFaxIn`17–47 / `FaxOutDALC.GetFaxOut`18–47 | Existing `vwФаксы` projection, LEFT JOIN `Факсы_ИзображенияДокументов`, `WHERE vwФаксы.КодФакса=@ID`, Int input. Transfer-end time aliases `Дата`. These methods do not themselves add an incoming/outgoing WHERE predicate; do not claim they do. |
| `FaxDALC.GetSenderPersonInfo`233–249 | A nonempty address whose trimmed plus-stripped length is at least7 enables the original TOP1 contact/person/type join. Category3 and the reversed last7 suffix match; no ORDER BY. Null is a valid unknown-sender outcome. Do not silently replace with a new deterministic or normalized SQL matching rule. |
| `FaxDALC.GetRecipPersonInfo`252–262 | Existing fax-folder/person view join, exact folder Int parameter. This default is folder organization, not a guessed recipient from the displayed phone label. |
| `SaveFaxIn/OutComponent.RetrieveScanDate`90–98 /94–102 | Re-read row and require actual DateTime; no fallback to current date. The in caption converts to local time; outgoing caption uses its existing formatter. Scan/transfer display time is distinct from editable document date and native scanDate omission. |
| `SaveToArchiveComponent.Save`65–116 / `CallAbbDBDocDialog`34–63 | Require displayed image/control/server. Keep one dialog per source and activate an existing one. Unmodified source uses its current/temporary guarded file. The modified-fax branch77–81 creates a temporary name then returns without saving; do not copy that leak or claim edited acquisition already works. |
| `AddDBDocDialog`94–110,122–223 | Capture fax/scan flags, actual source model and page count; add nonzero sender/recipient defaults to editable persons. Transfer time appears in scan label using local time. The full save still uses user document date/type/name/number/person choices, not just fax defaults. |
| `PersonBlock.AddPerson`284–324 | Same person ID is reused rather than appended twice; source sender then recipient defaults therefore deduplicate against prior template persons. Date validity is a separate person-view decision, not permission granted by defaults. Direct AddPerson does not call the UsedPersons write path. |
| `AddDBDocDialog`779–788 | Immediately before image save, call `FaxHasDocImage` again; an already-associated fax skips the file/image save branch. A fax identity alone never permits another new image. |
| `FaxDALC.FaxHasDocImage`265–275 | Original TOP1 image-ID read with NOLOCK from association table, Int fax ID. This is not an atomic claim of an acquisition/file workflow. |
| `SaveFaxComponent.OnDocumentSaved`22–28 / `FaxDALC.CheckFax`388–402 | After actual positive saved image/fax IDs, issue separate original INSERT with only `КодФакса,КодИзображенияДокумента`, both Int. No Direction/Status/Read/audit writes. Set event IsFax then call base continuation. Legacy ignores CheckFax's bool; DALC.Exec535–569 can return default false when command execution fails. Modern required-group outcome must use the established save protocol, without substituting new server operations. |
| `SaveFaxInComponent.OnDocumentSaved`99–103 / contact methods106–153 | After base save continuation, unknown sender opens external ContactDialog. It uses category3/type30/source address and actual document persons excluding recipient; only a confirmed positive contact plus re-read fax folder emits refresh. Production ContactDialog URL/callback is not proven and remains gated/deferred. No fake contact-success event. |

## Contracts to implement

1. A neutral acquisition facts capture contains explicit origin/actor/fax identity,
   current association observation, actual transfer date and sender/recipient
   defaults. Addresses/names remain private view/draft values and never enter logs
   or the generic coordinator journal. Reading facts grants no file access,
   native image identity, cleanup or checkpoint authority.
2. File preparation must use a separately owned source. For the stand, bind an
   explicitly registered fixture to the actual simulator namespace/actor and
   exact file-selection/content proof. A bare positive fax ID or configured
   sender ID is insufficient. Native path resolution/file ownership stays behind
   its adapter, with the same full-save capability gates as other native inputs.
   For an unmodified stand fax, trusted composition registers an actual sealed
   TIFF/PDF artifact from the runtime's provider. Store its distinct retention ID
   and exact descriptor as Intent **before** copying; independently verify before
   Sealed. Repeat registration observes/verifies only, never recopying uncertain
   content. One immutable source per registered fax, at most128, within the existing
   whole-catalog and durable-file budgets. These are persistent fixture sources,
   retained through save completion/runtime shutdown; no original-file deletion.
   A new `AcquiredFaxDocumentSaveSource` binds that source ID/descriptor to the
   exact facts capture. Its source reader validates the catalog and unassociated
   row, then opens a new verified working lease. Preparation owns that lease
   before validating/hash-checking it and uses the existing selected-page/output
   pipeline. No arbitrary picker token, fake archive baseline or editing dirty
   checkpoint. Stand admission rechecks the binding before both allocation and
   publication; private operations preserve the actual source ID. Pending earlier
   fax operations fence new dispatch; completed historical operations do not
   fabricate a current association after an authorized image deletion.
3. Capture known unmodified source defaults for the common new-document review;
   preserve editable values when defaults are unknown. Display actual transfer
   time separately. Capture selected page/output plan before async work starts.
   No inferred original file deletion or source dirty checkpoint on simulator save.
   A pure `DocumentFaxSaveDefaults.Apply` helper adds nonzero sender then recipient
   IDs to the preloaded template/user draft, preserving first-occurrence order.
   Validate bounded distinct existing IDs; do not replace the user's date, number,
   name, type, description or protection. Unknown defaults add nothing. This
   helper grants no rights or person-date validity and performs no UsedPersons DML.
   Call it once during acquisition review initialization after template loading;
   never reapply during later user edits or type/requisites refresh.
   Supply an optional exact acquisition source through common dialog composition.
   Reject mixed editing/picker/acquisition origins before IO; acquisition review
   cannot substitute a picked file. Expose transfer time as separate presentation
   state, apply defaults after the template once, and attach the captured fax and
   encoded-source binding to the immutable coordinator request. A submitted source
   is consumed by that view even after an uncertain response; only exact recovery
   is available, no second reconstructed request. MessageRequired remains true
   for fax routes as the legacy constructor's IsFax argument requires.
4. Recheck actual fax/source association before dispatch and again before the
   required association step. Native SQL keeps its original separate INSERT,
   original two column writes and parameter types; never add claim/status/audit
   columns, serializable transaction, native procedure or registration schema.
   Supplemental readonly guards/probes must be distinguished from writes.
5. A standalone acquired-fax registry is actual private fixture authority, separate
   from completed fax/image associations. It is bounded, namespace/actor-bound
   and rechecked through the whole-catalog CAS. A saved private operation retains
   exact captured acquisition evidence; replay/duplicate association cannot create
   another source save. Extend version1 collections optionally, preserving history.
   Implement its read-only facts slice first: trusted stand composition explicitly
   registers namespace-bound fax defaults/date; the same-ID second registration
   must match every field. Keep at most128 records and preserve all records on CAS.
   Directory actor/default-person checks apply on registration; reading requires
   the current actor and returns the actual association from the same snapshot.
   Expose no registration action to regular Presentation. This facts-only registry
   is **not** source/file permission: admission/finalization remain gated until
   exact selected-file/content ownership is connected. It adds no SQL/table data.
6. Required groups retain the existing persons → links → fax order and exact
   operation/image proof. Association failure keeps already saved content visible
   as partial, with no repeated file dispatch or automatic continuation. Use the
   existing native finalization store rather than introducing alternative DML.
   For the private stand, only a currently verified registered-source operation
   may publish an association. Recheck full current content and actual source
   binding, publish the exact fax/image row plus required-group proof under its
   existing catalog CAS, then mark finalization. This simulates the separate
   required step; it is not evidence of native SQL atomicity. Fault injection after
   association publication must preserve that observed group in the partial result.
7. Optional unknown-sender contact creation uses its own proven adapter and actual
   completion event; until production URL/protocol is available, show capability
   unavailable after preserved first completion. Do not reuse Person selection
   callback as if a person ID were a created contact ID.
8. Modified/local acquisition requires an independently owned editable draft and
   immutable graph/output authority. The archive editing baseline cannot be forged
   with artificial document/image IDs for an unarchived fax. Until that owner is
   implemented, expose unavailable explicitly. Record a DIV before replacing the
   source-proven modified-fax no-op with working same-contract save behavior.

## Legacy visual and acceptance after supported logic

Use the common AddDB source-shaped two-column requisites/persons versus description/
archive/links composition, transfer-date label and source page count. Keep explicit
busy/error states and one owned dialog per source; no timer/DoEvents/global dictionary.
Then add finite supervised scenarios for incoming/outgoing unassociated save,
unknown defaults, duplicate save, association appearing during preparation,
missing/changed date/source, wrong namespace/direction/actor, contact unavailable,
cancel before/after each barrier, partial required group and restart with exact
private evidence. Screenshots stay outside Git. SQL checks compare the original
two-column INSERT and read/procedure matrix; they do not change schema or enable
schema/column build hooks. Heavy-file acceptance measures bounded copies, elapsed
time and responsiveness; a source row's ItemsRecv/ItemsSent is not assumed to be
an independently verified image page count.

## Implemented read-only slice (05.10.2026)

`DocumentFaxSaveCaptureService` captures exact origin/actor/fax facts with an owned
two-minute deadline, cancellation and safe timing/outcome logging. It rejects an
associated fax and missing transfer time before any preparation; it grants no file
lease or archive permission. `FaxAcquisitionContext` separates native acquisition
identity from archived Work/catalog membership. Simulator facts require an
actual private catalog binding and explicit trusted fixture registration.

`SqlDocumentFaxSaveFactsReader` retains the original view/association LEFT JOIN,
conditional raw sender-address suffix query and separate folder/person default.
Integer IDs remain Int and the address remains NVarChar through Dapper. It adds
read-only current-employee/direction guards and bounded duplicate-row detection;
these are not legacy writes, atomic claims or production acceptance. No path,
transport byte/page counts, status or read flags are used as save authority. The
adapter is not yet composed into a native full-file save route.

Further source trace confirms AddDB94–110 adds fax persons **after** the inner
constructor's optional template persons/date initialization174–191. Transfer time
only drives the separate label222–223; it must not replace template/user document
date. SaveToArchive141–224 removes the dialog registration on completion; positive
doc/image IDs allow its continuation, the owned temporary window closes only on
Yes/Retry/OK, and temporary LinkCnt is released for all dialog results. Modern
ownership must retain unknown/partial save evidence rather than copy that global
temporary mechanism. Source cleanup/one-dialog ownership and fax file authority
are still outstanding, not enabled by this reader.

The stand boundary now registers at most128 immutable fax-default records in its
private version1 catalog, under actual catalog/actor/directory checks. Identical
same-ID registration observes the existing row; conflicting values are refused.
Repository CAS preserves all prior rows. Its facts reader observes direction and
current association from one catalog revision; the runtime exposes the common
capture service. Older version1 catalogs default the optional collection to empty.
Those records alone grant no save permission; the separate source binding below
is required. No arbitrary selection token, current date or saved identity is fabricated.

## Registered unmodified source and common review slice

`AcquiredFaxDocumentSaveSource` binds the capture to an exact source ID/descriptor.
Stand source registration stores intent before one copy through the existing
provider/store, verifies independently, then acknowledges the seal. Repeated
registration verifies only; unresolved missing/partial content stays unavailable
and is not recopied. Sources remain persistent private fixtures within128-record,
whole-catalog and existing worker-file budgets. Repository preservation checks
all source bindings, seals and disjoint operation/remainder/deletion identities.

The source reader opens a fresh verified working lease. Preparation retains it
before checking exact pages/format/bytes/hash and uses the existing page/output
pipeline. Admission rechecks actual facts/source/association and pending other
fax operations. Each private save operation captures its source ID. Required
completion follows persons, links, then fax; the stand independently verifies the
source and current saved content before publishing the exact association and group
proof. A post-association fault checkpoint preserves observed completion. Native
SQL finalization remains the existing separate two-column INSERT; no SQL was
added by this private source workflow.

Portable common review accepts an optional exact acquisition source, rejects
mixed editing/acquisition composition and disables picker substitution. It applies
known sender then recipient once after template initialization, deduplicates IDs,
preserves all other requisites and exposes transfer time separately. Submission
captures both fax and source; the view consumes its source on submission, leaving
exact recovery for unknown results. MessageRequired remains explicit. WPF windows,
trusted fixture-registration composition and new whole-stage acceptance are pending.

## Remaining source/capability checks

- Trace exact AddDB fax defaults versus later date/type/name transitions before
  connecting them to a UI review; scan-label time is not automatically document date.
- Trace SaveToArchive dialog completion and source temporary ownership; do not
  release an acquisition file merely because DocImageInsert returned positive IDs.
- Owned local editable acquisition and production contact protocol are separate
  missing capabilities. Native full file dispatch/CAS remains unavailable where
  its original production contract has not been established; never trial EXEC it.
- Tests above are planned, not executed; this assignment is source analysis and
  implementation order, not stand or production parity evidence.
