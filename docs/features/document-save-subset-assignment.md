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
Normal runtime shutdown refuses pending remainders before provider disposal.
No automatic second save, restart replay, dirty checkpoint or source cleanup.
Restart recovery of this private remainder and concrete save/show-copy adapters
remain separate capability work; in-memory ownership is not durable recovery proof.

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
