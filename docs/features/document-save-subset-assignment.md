# B13 — selected pages and the separate remainder continuation

Assignment05.10.2026 before code. Read DocControl.SaveNew2019–2237,
AddDBDocDialog.SetAndStartPresaveTask262–314, SavePartDialog and
DocumentImageEditor.ImageModel.BuildUnsafeCopy482–610/InvertDeletedPages1293–1311
at legacy cda8bc4 (CP1251). Base [save assignment](document-save-assignment.md).

## Source behavior and boundaries

SavePart captures selected multiple pages or the current page. SavePartDialog
offers a one-based contiguous range or explicit multiple selection and disables
OK when all chosen pages are selected. The selected output and complementary
remainder are separate image models. SaveSelected(fragment) has no page remainder.
Only after a successful first save(OK/Yes/Retry), Source SaveChangesDialog offers
save remainder, discard only the clone, or open an independent copy. It does not
turn a failed remainder write into failure of the already saved new document.

The archive remainder path calls the **full DocImageInsert wrapper** with original
image/document IDs, TypeId0, empty name/number/description, date DateTime.Now,
protectionfalse, paper storage0, original main choice, no printed form parameter,
actual output format/page count. It is not the reduced DocImageFileUpdate path.
DocImageDALC.cs405–462 proves that zero storage/printed arguments are omitted
on the wire; date includes the captured local time, scanDate is not sent.
No SetDocPersons/links/fax/mail continuation follows this old-image RPC. Native
remainder needs a distinct proven matrix/admission/probe capability; do not send
the generic file-replacement finalizer or new metadata writes instead. Missing
master/conditional file contract remains unavailable before staging/SQL.

For local source, the callback overwrites originalFileName. A modern adapter must
have an explicit owned local-source revision/conditional replacement contract;
an arbitrary picker pathname is not sufficient authority. This capability is
unavailable until implemented. Scanner SaveAll has a separate owned acquisition
cleanup, not permission to delete a user's original file.

## Migration implementation order

1. Domain metadata split plan: captured graph/revision, selected output recipe
   and complementary included-page recipe in current graph order. Preserve
   transforms/crops/annotations for the corresponding pages and current source
   format for the remainder. No source/history mutation or borrowed lease transfer.
   Fragment is a separate route. Empty remainder has no file-replacement action.
   DIV-128 deliberately excludes previously deleted pages from the remainder:
   legacy InvertDeletedPages restores every page outside the selected copy,
   including pages already excluded before this save.
2. Source page-range/multiple-selection portable state captures stable included
   page IDs, never reinterprets later page numbers. Preserve one-based range,
   reject malformed/duplicate/out-of-range selection and all-page SavePart choice.
   Raw comma/range text preserves legacy union of duplicate page numbers, but
   DIV-129 rejects clipping/skipping invalid numbers and ambiguous multi-hyphen
   ranges. Retain raw input and report correction; bounded linear-time union.
3. Application preparation/ownership must retain a bounded independently owned
   remainder or source reservation through first-result reconciliation. Do not
   reconstruct a remainder from a later changed/closed editor. Avoid two full
   bitmap copies; page-wise worker output with finite cancellation/backpressure.
4. After exact first complete receipt, explicit save/discard/show-copy command
   owns the remainder. Different operation identity and current original-source
   review for replacement. Failure/unknown retains both original/new document
   receipts and remainder evidence; no repeated first save, cleanup or checkpoint.
   Showing a copy transfers lifetime to an independently owned editor/view, not
   a disposed borrow. Native/simulator/local capabilities never substitute IDs.
5. Whole B13 logic -> source SavePart/SaveChanges layout -> tests/finite GUI.
   Cover reordered/excluded pages, annotations, selected current/multiple/all,
   fragments, first/second fault/cancel/unknown, source change/close and ownership,
   exact full-vs-reduced RPC fields/no persons writes, and large-file memory/time.

The plan is not implemented completeness or runtime/prod parity evidence.

## Independent preparation ownership

An explicit RetainPageRemainder choice is valid only for an editing-page proper
subset in a new-document/new-image/printed-form save, not a fragment, picker,
copy-image or replacement route. The current shared consumer captures both recipes
and encodes them sequentially while it still borrows original sources. A dedicated
bounded owner reserves capacity before work and retains even invalid second-output
candidates before validation. The selected-save preparer's normal cleanup releases
only its own output; it cannot dispose this separate remainder.

Readiness requires exact completed journal evidence for the first operation,
selected artifact, actor, mode, required mask and native/simulator provenance.
Aborted first operations may explicitly discard the private remainder; uncertain
ones retain it. An explicit discard releases only that owned lease and no source,
canonical file, editor graph or history. A failed lease disposal keeps the slot.
Volatile-only compositions refuse pending remainders before provider disposal.
The explicit stand composition may transfer verified companions durably as described below.
No automatic second save, restart replay, dirty checkpoint or source cleanup.
In-memory ownership alone is not recovery proof. Stand restart logic is implemented
below; native/local persistence and concrete desktop save/show-copy adapters remain pending.

## Independent copy and portable continuation

The show-copy action prepares a new sealed native output from the retained
remainder, without borrowing the closed original editor or copying all rendered
pixels. The dedicated owner registers failed copy candidates before validation;
four retained failed candidates and eight open copies bound ownership. A returned
Application copy owns its new lease and lazily renders bounded pages through the
existing isolated renderer, with one active/eight waiting jobs, a two-minute page
deadline and joined cancellation on close. It is an independent preview source;
editable local-copy composition is not inferred from native archive permissions.
Copies must close before the shared provider. Failed/discarded copies never change
the first save, original document, dirty checkpoint or SQL.

Portable continuation preserves source default Save and explicit Don't save/Open
copy choices. Current native/local source replacement remains unavailable until
the full remainder authority/conditional file protocol is proven; no reduced
replacement is substituted. The model shows unavailable Save instead of claiming
that source overwrite succeeded. Concrete preview-window/local-editor handoff and
remaining source-replacement capability are still required for full GUI parity.

Close must publish command disposal ownership before cancellation or view events
can reenter it. Cancellation/view callback failures are logged by type and cannot
skip joining the running command or dispose its token source early. This is shared
MVVM lifetime coordination, with no business-rule or DataAccess change.

## Stand-only second-save composition

The existing stand conditional replacement can consume an independently owned
remainder through a distinct prepared-remainder source. This source is valid only
for SimulatorDocumentContext and ReplaceImage; native/local routes remain gated,
so it cannot select the reduced native RPC instead of the original full matrix.
An opaque artifact alone grants nothing: the remainder owner must pin a new exact
request after completed first-journal proof and fresh access to the original image.
Preparation lends that file only to this pinned second request; normal cleanup
must not dispose its borrowed remainder lease. Stand captures/readmission retain
the actual current full document/image baseline, private pointer CAS and required
readonly replacement finalization. No persons/property DML is added.

The second workflow owns review/explicit warning confirmation, owner-free original
image reservation (DIV-130), one submit and exact readonly recovery. A source image
revision change is Conflict; changed document requisites need fresh review, never
old metadata writes. Second failure/unknown preserves the first completion and
remainder. After a submit the exact second identity is pinned; no repeated first
or second dispatch. Success still does not checkpoint or mutate an old editor.
Stand normal replacement preserves its current main/printed/storage facts; it
does not claim legacy full native remainder parity. Original main capture and
native master/conditional file contract remain prerequisites of that native route.

## Durable stand remainder and readonly restart recovery

Before the first save can cross its dispatch barrier, copy the already verified
remainder into the existing private durable artifact store under a distinct
retention operation ID. Record the mapping before copying, then independently
verify the sealed file and acknowledge the mapping. The original first-save
operation keeps its own artifact/release semantics; cleanup cannot remove this
companion. Reuse the worker's root ownership, FileCreated proof, pooled copy/hash,
4GiB reserved budget and finite process deadline; no new executable or DB schema.

The private stand catalog gains a bounded optional remainder collection, preserving
version1 backward compatibility. Flatten the simulator context/source metadata
instead of serializing abstract DocumentReadContext. Capture first operation actor,
archive/mode/target/required mask/expected image and selected artifact, the original
draft/revision/full image/document baseline, companion ID and immutable remainder
format/pages/bytes/hash. Private baseline data is not a runtime log or generic
non-PII coordinator journal. Existing catalog ACL/marker/namespace/actor/CAS/2MiB
rules apply; sixteen active companions, no eviction or automatic replay.

Second-save identity/target/source capture must be durably pinned before submit.
After restart, expose retained first/second observations and only readonly exact
recovery. A missing second journal does not authorize another submit. A recovered
working copy gets a new temporary token; content proof uses the immutable durable
descriptor and the separately pinned second artifact token. No forged first request
or source draft is reconstructed for execution. An operator may reopen an owned
remainder only through a verified bounded copy from the exact companion file.

Cleanup records explicit disposition before deleting the companion file. Worker
FileCreated proof permits removing its partial owned copy; missing creation proof
refuses an existing file. Interrupted cleanup resumes only exact owned deletion,
never a new save or source/canonical cleanup. Keep historical mapping/disposition
proof in the bounded catalog. A malformed/foreign/incomplete file/mapping stays
visible as reconciliation required; never replace it with an empty recovered slot.
Normal provider shutdown is allowed only after retained in-memory ownership has
transferred durably or explicit discard; open copied windows still close first.

Native/local remainder restart support remains unavailable. Whole-stage tests after
logic/visual cover process death before/after companion intent/create/seal, lost
acknowledgment, first completion/abort, second pin/submit/response, changed roots,
wrong namespace/actor, deletion interruption, token renewal and exact recovery.
Durability against process death does not establish storage/power-loss guarantees.

Implementation05.10.2026: the optional Application persistence port is implemented
by StandDocumentSaveBoundary/StandSaveCatalogRepository remainder partials. Version1
catalogs without Remainders load with an empty collection; immutable captures,
one-way states, exact operation/source cross-references and historical second pins
are enforced on every whole-catalog write. Recovery imports metadata only, with no
forged first request or initial file open. Copy/replacement lazily prepares a new
lease through the existing worker and rechecks content proof while retaining the
candidate before validation/cancellation. ReadConfirmed remains metadata-only.

Preparation waits for companion retention before acknowledging the selected output
to the first coordinator. Second pin is acknowledged before its single submit;
lost pin/submit responses remain uncertain and cannot create another second write.
Readonly second recovery compares the originally pinned artifact token, not the
token of a renewed working copy. Completed/aborted first and exact second disposition
remain prerequisites of explicit discard. Cleanup-state companions cannot reopen.
If mapping creation failed before its ordered copy authority, an exact absent
mapping permits releasing only temporary ownership and never a guessed durable file.

Stand close transfers only independently verified sealed companions and joins
temporary lease disposal. It refuses open copied windows, failed candidates,
active preparation and unproven transfer; dormant metadata remains in the private
catalog after service shutdown. Runtime restores records before exposing services.
This is logic/compilation, not crash/UNC/GUI acceptance; whole-stage tests follow
remaining supported logic and legacy desktop composition. No new SQL/procedure,
column write, native overwrite or image fidelity claim is introduced.

## Durable second pre-admission rejection observation

Follow-up assignment before code05.10.2026: an actual coordinator second response
Rejected/Accepted/no identities/no completed steps proves pre-admission rejection
in the current process, but previously only its pin survived restart. A missing
journal alone remains unknown; never manufacture a rejection or another submit.
Persist the exact observed response as one-way optional second evidence in the
private catalog, after checking absence of that second catalog operation. Preserve
the pin and fence any future operation allocation under a confirmed rejected ID.
Restart may show that actual response and permit explicit discard/open-copy, while
the source-save action remains unable to create a new second operation.

If observation publication fails, retain the actual response in memory but do not
claim durable no-effects permission. Explicit readonly recovery/close may retry
only observation storage; no source/file dispatch is retried. Compare captures
independently of immutable-array reference equality and never clear a previous
rejection observation. Whole-stage tests after visual include rejection followed
by close/restart, lost observation response, competing/foreign operation presence,
forged result shape, missing journal without response and attempted replay of the
fenced ID. No native SQL contract, column write or first-save result is changed.
