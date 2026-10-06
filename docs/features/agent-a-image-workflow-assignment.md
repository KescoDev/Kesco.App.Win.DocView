# A-DEV-04 — connected standalone image workflow assignment

Recorded before implementation,06.10.2026. Coordinator base
`0cab81e1aa3eb1a80b70d1edc70b322a0951608a`; accepted workspace5e26265.
[Coordinator task](../tasks/agent-a-image-workflow-completion.md),
[ownership](../tasks/development-ui-ownership.md), revision4 whitelist:49views
plus frozen shared support. Work/publication only codex/agent-a-development;
poll suspended during work, ordinary push after completed report, then15min polls
per the latest user instruction.

## Verified references and existing capabilities

Legacy readonly HEAD cda8bc4eb27e7c72189ed40781b1d10cbebf1537:
DocControl.SaveNew2019–2100, AddDBDocDialog.SetAndStartPresaveTask269–310
capture all included/selected pages before save; Cancel retains the source.
DocControlImageEditor.SaveDBDocumentImage477–545 prepares PDF/TIF and invokes
DocImageDALC.DocImageInsert with actual existing document/image identity.
DocImageDALC.DocImageFileUpdateExtError462–495 and FileUpdate496–527 are reduced
calls to the existing image insert procedure, not property updates; missing master
file effects do not authorize a native replacement implementation.
DocControl.DelDocItem_DialogEvent5426–5453 confirms Yes, calls image deletion,
copies a temp backup and refreshes; AddImageToDoc returnsfalse, no working undo
or physical archive deletion is established. Original history/signature/main
guards are in [archive mutations](document-archive-mutations-assignment.md) and
[whole routes](document-save-routes-analysis.md).

Read before code: save progress/desktop/editing-preparation/catalog-owner/archive-
mutations assignments, A-DEV-01/C1 retention handoff and A-DEV-02 rendition handoff.
Current standalone runtime owns the only coordinator, journal, preparation,
remainder registry, editing registry, content renderer and deletion service.
StandDocumentSaveBoundary.ReadDocumentsAsync already bounds metadata to the strict
catalog ceiling256documents/1024images. ReadDeletionFactsAsync returns full current
origin/property/image/main facts. No source pixels need be loaded for selection.
Review/Allocate/PublishContent already implement ReplaceImage: captured source and
destination revisions, same image ID, immutable new operation content/pointer CAS,
unchanged printed/storage/main identity and preserved old operations/canonical bytes.
Native provider still unavailable. Shared draft preparation transfers an independent
queue-owned output; it is not the session's invalidatable PreparedOutput.

## Implementation order and contracts

1. Add a neutral bounded metadata target-reader port using only the existing stand
   repository; page32 documents, images only on selected document, recycled controls.
   A new standalone selector owns finite load/cancel/close. Accept only a re-read
   full matching document/image revision and same captured catalog/actor. Cancel
   leaves previous selection, save observation and drafts. Positive IDs/captions
   cannot manufacture authority. No native list or DB executor is introduced.
2. Compose selected-target editor through the existing host; changing owner requires
   its explicit leave decision. Reuse exact CaptureArchiveSave(selectedOnly:false)
   for SaveAll into a new document and for supported same-image stand replacement.
   Existing new/local/fax/rendition/printed/SavePart routes remain. The existing
   rendition ViewModel/coordinator perform one captured replacement, current review
   before/after explicit confirmation, preparation and exact recovery. No second
   engine/output/journal. Reduced replacement exposes no MakeMain/printed/storage
   choices and cannot dispatch new requisites/person/link effects.
3. Add a registry reservation only for the exact already published source DraftId,
   origin and image key during stand replacement dispatch; reject other owner,
   retiring/stamp uncertainty/preparation/mutation/shutdown before file dispatch.
   Hold through actual outcome, observe release, never wait for a hidden UI choice.
   Shared graph/history/dirty state are not reset by a simulator receipt. Immutable
   captured output survives later source edits; reopening new current content first
   requires explicit disposition of the old owner. Native registry contracts and
   existing owner-free remainder/printed/deletion reservations remain conservative.
4. Compose existing DocumentImageDeletionViewModel/service into an owned standalone
   view with source-shaped confirmation and exact current target, initial/refreshed
   main/last-content/signature guards. An occupied source requires explicit editor
   close; reservation still rechecks at actual mutation. Historical output/fax rules
   remain provider-owned. Delete only current metadata, retain physical canonical,
   operation/stage/history/recovery proof. Cancel/X/Escape is never approval/undo.
5. Extend C1's one originating unresolved hold to deletion as a distinct result,
   never convert it to save success. Capture result/request before failed view cleanup;
   no other write replaces an unresolved save/deletion/remainder handle. Deletion
   recovery reopens its exact captured request against the current runtime and reads
   only historical proof. Rejected unconfirmed submitted deletion is conservatively
   retained per the existing contract; missing record is not proof of no effects.
   Save recovery uses existing readonly checking and fresh explicit completion.
   Reopen in the same trusted scope retains handles; fresh process discovery is not
   invented. Final committed metadata is reread, not projected from a historical receipt.
   The existing verified-stage shutdown handoff additionally covers all stand
   shared-editing captures, retaining the source printed/storage expectations for
   replacement. This releases only temporary preparation output after independent
   durable proof; it does not resolve uncertainty, clean the stage or checkpoint a draft.
6. WPF composition remains in standalone DocumentSave only; new modeless selector,
   replacement review and deletion view use C# trees, virtualized metadata, short
   captions and Cancel default. No edits to49Bviews, their commands/support,
   CommandIcons or Content/MainWindow integration. No browser/B14/cache activation.

## Validation after all logic/UI

Meaningful portable/source-capture and actual-worker tests: foreign/forged selection,
stale full baseline, permissions/signatures, exact owner/dirty Cancel, repeated click,
unknown save/delete interleaving and failed cleanup, native provenance quarantine;
actual replacement current bytes versus retained prior canonical, metadata-only
deletion and exact historical recovery. No pixel-constant or Cartesian UI tests.
One connected finite GUI batch local plus marked UNC: trusted selection → edit →
captured SaveAll/stand replacement → current reopen; Cancel retains draft; refused
and permitted deletion; explicit response loss, pinned recovery/reopen and resumed
admission. Shared stand sequentially with B, unchanged independent supervisors,
actual native root/worker exit and hashes/history, private TEMP artifacts only.
One final full unfiltered SQL/save opt-in suite after this entire batch; after
narrow fixes only affected checks, no rerun for docs. Keep first failures.

Handoff docs/audits/agent-a-image-workflow-handoff.md, save progress/registry and
ready-forms describe exact implementation/tested/report SHAs, supported/unavailable
modes and release. B13 remains InProgress: native/master/SQL2008R2/hardware/fidelity,
large-save profiling and whole-stage production acceptance are not inferred.
No Persistence/DataAccess/server-visible read/write changes, schema checks/reseed,
production configuration, arbitrary roots/URLs, shared helpers or B output roots.
