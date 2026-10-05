# Contract before implementation — B14.01

Status: independent metadata planning slice; not B14 completion or production parity.
Evidence: [legacy analysis](legacy-analysis.md). Allowed roots are Domain/Application
DocumentOutput and this directory only. No changes to projects, tests, DIV or B13.

## Contract

* `OutputSource` discriminates positive archive DocID/ImageID from local registered
  source GUID/provenance. It contains no paths. `OutputItemFacts` pairs stable item ID
  and exact source with client ContentVersion, editing revision, availability,
  independent Download/Email/Print rights and supported transport facts.
  ContentVersion is assigned/invalidation-managed by the future source owner;
  it is not an archive DB revision and does not itself prove authorization.
* `OutputSelection` is an immutable draft snapshot, with transport/raw reason and
  ordered items; unchecked items can remain. `OutputSelectionItem` captures facts,
  name choices, local OriginalFile or paged content, existing DocumentEditingSnapshot,
  artifact page-count inspection and page-choice IDs. No second image/codec graph.
* `OutputPlanBuilder.Build(selection,currentFacts)` returns exactly one typed
  success/refusal: InvalidSelection, ReviewRequired, RightsDenied,
  UnsupportedCapability. Refusal carries a safe code and optional item ID, never
  raw names/paths/content or exception messages. OutputPlan constructors are internal;
  clients cannot directly forge a validated plan. All arrays/maps retained are immutable.
* Item order is the captured attachment/control order; builder never culture-sorts.
  All pages: included rows in captured editing order. Selected pages: IDs form a
  set over that same order, including changes/movement already made by the editor.
  Duplicate/default/unknown/excluded page IDs are invalid. Repeated source/image
  identity or item ID is invalid. Artifact inspection bounds SourcePageIndex.
* Reuse page geometry/color/annotation/stamp contracts. Fragment captures one
  selected page + valid native rectangle contained in its existing crop. Direct
  fragment is supported for Print review only; Disk/Email direct fragment is gated
  pending decision. Already cropped editing graph is preserved for any transport.
* OutputFormat is the captured graph's PDF/TIFF choice; OriginalFile captures exact
  original extension and has no fake pages/options. OriginalFile is local only.
  Its full print filter, fit/copies/printer semantics are not recreated here:
  Print rights are evaluated but successful Print plans are gated with
  PrintContractRequired even when a caller claims support. Fragment shape is
  represented and validated for future B16 integration, without enabling print.
* Raw display/requested names and source extension are retained verbatim. A supplied
  automatic basename has already passed the future platform naming projection;
  builder appends nonmain `_index`, uses custom exactly when nonempty and not auto,
  and appends `.Pdf`/`.Tiff` or exact OriginalExtension without removing earlier dots.
  Unsafe logical name requires review; OS checks/collisions deferred. No duplicate
  filename rejection or invented `_copy` suffix without real target facts.
* Download raw reason needs Trim().Length >= 2; retained raw string is unchanged.
  No default reason is synthesized for other transports.
* Exact current facts set must match selected item IDs/source/content-version/revision.
  Absent/read-failed facts or stale/unavailable source requires review. Revoked chosen
  right is RightsDenied; a mixed chosen-right request requires explicit subset review.
  Draft rights cannot overrule current facts. Supported capability is separate from
  rights. Plan records observed facts and is not a release authorization receipt.

## Bounds and validation order

Technical bounds are not legacy business limits: 10,000 draft image slots / distinct
documents (matching existing workspace 10,000-object reservation), 100,000 total
graph pages/artifact declarations/selected IDs (DocumentEditingState.MaximumPages),
100,000 total marks, 8 Mi characters of strings/annotation metadata, 64 Ki characters
per name/reason (existing annotation text reservation). These reject excess;
they never truncate raw names, silently drop pages or claim a legacy filename maximum.
Per-page annotations reuse MaximumAnnotationsPerPage and the existing label/text rules.

Derived basename/extension characters also count against the budget. Duplicate
archive ImageId or local RegistrationId is refused even if a caller changes the
parent DocId/provenance on a second slot. Plan items retain artifact page-count
inspection facts as well as selected page/annotation metadata. Success is restricted
to Download/Email at this checkpoint; Print's full neutral request is an integration gate.

Perform shape/budget/enum/source/graph validation before rights outcome; then current
facts identity/freshness, chosen transport capability and rights; only then publish
the immutable plan. Empty included request or paged request with no eligible pages
is invalid. OriginalFile counts as a file, not a page-empty encoded request.
Use dictionary/set indexes: O(items + graph pages + selected IDs + annotations + text)
time and bounded metadata memory; no pixels or file buffering.

## Application decision

Fresh reads are necessary for release but the source/provider contract is not part
of this slice. Avoid inventing an async reader. Add a small synchronous
`OutputPlanReview` entry taking already completed typed `OutputFactsReadResult`:
Completed + immutable current rows, Unavailable or TimedOut. Cancellation propagates
as OperationCanceledException before/after pure bounded review. No Task.Run,
timer, retry, queue, ILogger or SQL dependency is warranted for this pure entry.
Integrator owns finite deadlines/cancellation/concurrency of genuine facts I/O,
including error classification; provider must not return fake successful empty facts.

## Sequence and checkpoints

1. Commit analysis/contract/decision candidates before creating production code.
2. Implement Domain model and validation; build existing dependency graph; focused
   format/verify only new files; checkpoint commit.
3. Implement minimal Application review, format/build/checkpoint.
4. Acceptance matrix, existing Release/architecture/MVVM/editing regressions,
   handoff and final local commit. No new tests/tools/GUI in this assigned slice.
