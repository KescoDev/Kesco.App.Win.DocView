# Agent B — B14.01 local handoff

Prepared 2026-10-05. Assigned isolated planning slice complete; whole B14, transport
integration and production parity are **not** complete.

## Branch and commits

Workspace: `C:/docView_migration/docview_2nd_agent`.
Local branch: `audit/agent-b-b14-output`, as explicitly requested by the user.
Remote starting branch actually exists as `audit/codex-agent-b-b14-output`.
Implementation base: `697eb9adb428ae5c7181f2f6bc8232f6cc042b7f`.
Agent starting HEAD: `7917048a6790ee683b5a40c137bdea7617d303fb`.
Validated implementation HEAD: `508fdf911579e072dc48a0e774e81ebf02c32dff`.

Local implementation checkpoints:

| Commit | Result |
| --- | --- |
| `b3bd365f76acfba445f509f6dfcc274a3b7d7409` | Source analysis, pre-code contract and decision candidates. |
| `7847791f0275d123c6bb8a348a167ce138c05f7e` | Immutable Domain selection/plan, bounded pure validation, per-transport rights and source identity. |
| `508fdf911579e072dc48a0e774e81ebf02c32dff` | Minimal side-effect-free Application review and typed completed facts outcomes. |

Final documentation commit is the commit containing this handoff: resolve it with
`git log -1 --format='%H' -- docs/features/document-output-planning/handoff.md`.
Resolve current final branch HEAD using `git rev-parse HEAD`; a document cannot
embed its own containing commit hash. Final commit includes the acceptance matrix,
README, reviewed source-reference corrections and this verification report.
Commits use explicit `Codex Agent B` identity locally; no global identity was changed.
No push, merge, rebase, cherry-pick, history rewrite, submodule update or Agent A import.

## Files and public surface

| File | Responsibility / public contracts |
| --- | --- |
| `src/DocView.Domain/DocumentOutput/OutputSelection.cs` | OutputSelection/Item; discriminated archive/local OutputSource; local provenance; stable slot/version facts; separate OutputRights for Download/Email/Print; name/content/page-choice/fragment/artifact inspection metadata. |
| `src/DocView.Domain/DocumentOutput/OutputPlan.cs` | OutputPlan/Item with internal constructors; OutputPlanResult, status and safe issue codes. Immutable metadata, not a resource lease or release authorization. |
| `src/DocView.Domain/DocumentOutput/OutputPlanBuilder.cs` | Pure Build(selection,currentFacts); explicit materialization/string budgets, graph validation, source-range checks, deterministic page projection, mixed-rights review, names and current-facts checks. |
| `src/DocView.Domain/DocumentOutput/README.md` | Domain ownership, intent and gates. |
| `src/DocView.Application/DocumentOutput/OutputPlanReview.cs` | OutputFactsReadResult/Status and synchronous OutputPlanReview.Review. Cancellation before/after CPU review; unavailable/timed-out observations cannot reuse captured rights. |
| `src/DocView.Application/DocumentOutput/README.md` | Source-owner integration and lifetime requirements. |
| `docs/features/document-output-planning/legacy-analysis.md` | End-to-end source map, encoding checks, identity/order/options/rights/naming, inactive preferences and actual pre-release DB audit effects. |
| `docs/features/document-output-planning/implementation-assignment.md` | Contract written before code, then updated to exact public invariants and explicit Print gate. |
| `docs/features/document-output-planning/decision-candidates.md` | Integration questions; not accepted DIVs and not a second divergence registry. |
| `docs/features/document-output-planning/acceptance-matrix.md` | Future Domain/Application/SQL/GUI/native cases and source evidence; not a new executed test suite. |
| `docs/features/document-output-planning/README.md` | Navigation for this isolated slice. |
| `docs/features/document-output-planning/handoff.md` | This local completion and verification record. |

## Implemented semantics and evidence

Read-only legacy root is `C:/docView_migration/docView_old`, HEAD
`cda8bc4eb27e7c72189ed40781b1d10cbebf1537`. UTF-8/CP1251 were distinguished before
interpreting Cyrillic strings; resource XML was read without embedded images.

* MainFormDialog.GetCurrentDocumentCollection/SendDocumentsOut; SubFormDialog.
  SendDocumentOut; DocControl.SendByEmail/SaveToFile; WorkFolderNode.SendDocumentsOut
  establish archive, local/unsaved and folder entry routes. DocumentsCollection /
  DocumentModelToSend / ItemToSend establish real IDs, readable ValidImages and
  independent HaveToSend. The plan keeps the supplied post-admission attachment order.
* AttachmentsCollectionControl.GetSortedImagesToSend/InsertLabel/MoveLabel demonstrate
  culture-sensitive UI autosort and later explicit drag order. Domain does no UI sort.
  ImageModel.GetSortedPages demonstrates page-current ordering; selected ID sets
  project in existing graph order, preserving original source indices.
* Existing EditingPage/DocumentEditingSnapshot/annotation/geometry contracts are
  referenced unchanged. Native coordinate crop/transform, format and per-page
  colour/annotation/stamp choices are retained. Artifact inspection bounds source
  indices. Duplicate/default/unknown/excluded selections and corrupt metadata refuse.
* Original registered local files are represented without an invented page graph,
  native handle, path, archive ID or rendering model. Source-owner facts/leases remain
  external prerequisites. OriginalFile success is distinct from a page-empty encoding.
* SendRightsHolder and DocumentDALC provide distinct Email/Download/Print rights,
  union/intersection and source-specific unsaved facts. Current chosen-transport
  rights are evaluated per selected item. Whole denial = RightsDenied; mixed denial
  = ReviewRequired, no silent partial plan. Explicitly reviewed subset is a new capture.
* Raw names/reason are unchanged. Automatic basename is a future platform projection;
  source-proven nonmain `_index` and extension concatenation are preserved. Logical
  path components require review; OS device names/trailing dots/collisions are deferred.
  Two different sources may retain the same logical filename, matching different
  Disk `_copy_N` versus Email attachment rules without pretending to know a destination.
* Source/version/revision/availability/current composition mismatch requires review.
  ContentVersion is a client-owned invalidation GUID, not a fabricated archive
  concurrency token. Plan contains exact reviewed facts but **never authorizes release**.
* Print rights and fragment shape exist independently. Full Print plan is gated
  (PrintContractRequired even if supplied support is true) because current filter /
  copies / layout / printer intent is absent. Direct Disk/Email fragment commands
  are separately gated pending source-backed integration decision; existing editor
  crop is retained. No generic PDF/TIFF graph pretends to implement all Print semantics.

## Existing verification

All commands ran in this checkout. No schema/column guard was invoked, no test/tool
source was changed, and no GUI, SQL stand, production mail/print or profiling worker
scenario was started. Temporary SDK output remains ignored by Git.

| Check | Actual result |
| --- | --- |
| Focused `dotnet format src/DocView.Domain/DocView.Domain.csproj --no-restore --include` the three new Domain `.cs`, then the same with `--verify-no-changes` | Both exit 0; no unrelated source formatting. Separate command duration was not captured. |
| Domain Release build `--no-restore` after focused format | Exit 0; 0 warnings/errors; CLI elapsed 1.80 s. |
| Focused Application format/verify, include only OutputPlanReview.cs | Both exit 0; no unrelated source formatting. Separate command duration was not captured. |
| Application Release build `--no-restore` after format/verify | Exit 0; 0 warnings/errors; CLI elapsed 1.00 s. |
| `dotnet build 'Архив документов.sln' -c Release -m:1 -v:q` (ordinary restore where needed) | Exit 0; **0 warnings, 0 errors**; CLI elapsed **53.18 s**. No project/dependency changes. |
| Existing filtered DocView.Tests Release `--no-build --no-restore` | Exit 0; **63 passed, 0 failed, 0 skipped**; reported test duration **2 s**. Filter listed below. |
| `git diff --check` | No whitespace errors. |

Exact existing regression filter:

```powershell
dotnet test tests/DocView.Tests/DocView.Tests.csproj -c Release --no-build --no-restore --filter 'FullyQualifiedName~ArchitectureTests|FullyQualifiedName~MvvmTests|FullyQualifiedName~DocumentEditingStateTests|FullyQualifiedName~DocumentEditingSessionTests|FullyQualifiedName~EditorDisplayGeometryTests' -v:q
```

These are existing architecture/MVVM/metadata/editor regressions. They do **not**
execute the new OutputPlanBuilder/Review acceptance matrix, establish SQL2008R2
compatibility, prove native output fidelity, or establish production parity.
New tests/GUI are intentionally deferred by this task until the rest of B14 logic /
visual is complete. No claimed output-test coverage is manufactured from a build.

## Algorithm, bounds and ownership

O(I + P + A + M + C) work: I draft items, P graph pages/selected IDs, A artifact
declarations, M marks, C strings. Hash indexes replace repeated whole-graph/source
searches; selected pages are projected in one graph pass. Allocation is bounded
metadata only; no pixels, document-byte buffers, native handles, files or tasks.

Technical reservations: 10,000 slots (and consequently at most that many documents),
100,000 aggregate graph pages/artifacts/selected IDs each, 100,000 marks,
64 Ki characters per naming/reason field, 8 Mi aggregate characters including marks
and derived names. Existing per-page annotation maxima also apply. These are
client memory guards, not legacy business/filename limits; excess refuses instead
of truncating. Metadata throughput/peak allocation has not been benchmarked.

Plan and selection retain immutable arrays/maps/records. Application's eventual
source owner retains and disposes actual artifact leases. No lease is consumed or
released here. Review is synchronous, reentrant and has no retries/queues/timers or
logger; genuine async facts reads need finite deadlines and owned concurrency in
the future integrator, not fake Task.Run in this slice.

## Integration and blockers

No build/dependency/scope blocker remains for this assigned slice. Required future
integration gates are explicit:

1. Capture the actual UI attachment order and included editor pages at one revision;
   pass a detached selection rather than recapturing after confirmation. Use the
   existing bounded B12/B13 imaging/artifact ownership pipeline; do not call private
   B13 coordinators from Domain or add another image graph/codec/cache.
2. Obtain current archive visibility/rights/source observations using existing
   server-visible read patterns. Keep local provenance/registration/immutable leases
   and content invalidation truthful. No new DB workflow/CAS token/column writes.
   Supply completed exact facts; failed read is typed failure, never empty success.
3. Recheck source and rights immediately before external release, independently of
   having a Valid plan. Native preparation must confirm options/fidelity explicitly.
4. Supply platform automatic-name projection and final Windows name/path validation.
   Destination owner handles overwrite/skip/cancel and actual `_copy_N` collisions;
   Domain does not guess filesystem/case rules or drop same-name attachments.
5. Preserve source audit gates: Disk LogDownload before archive output, Email logs
   per archive-image/recipient before attachment/send and sets EWS IDs later, Print
   logs before printing. Distinguish completion receipts without moving required
   server effects or adding columns. No settings/audit/receipt exists in this slice.
6. Integrator records accepted decision candidates in the **one shared DIV registry**
   before any changed behavior, particularly direct fragment UI, print filtering,
   unsafe custom-name UX, audit timing and disabled preference persistence. No shared
   DIV was edited here and no new transport behavior is enabled by these candidates.
7. Execute the acceptance matrix in the prescribed whole-B14 test/GUI phase, including
   revoke/failure/cancel, mixed rights, exact snapshots, native fidelity and collisions.
   WPF/imaging/transport wiring, B15 Email and B16 Print remain their assigned stages.

## Scope proof

Agent-authored paths relative to starting HEAD `7917048a6790ee683b5a40c137bdea7617d303fb`
are exactly the twelve files listed above, inside:

* `src/DocView.Domain/DocumentOutput/`
* `src/DocView.Application/DocumentOutput/`
* `docs/features/document-output-planning/`

**Diff outside these three roots = 0.** Relative to implementation base `697eb9a`,
the only additional paths are the six pre-existing `docs/codex-prompts/agent-b*`
prompt files (including the directory's five steps), already present before Agent B
started. No AGENTS/README outside the groups, shared DIV, migration register,
solution/project/props/targets, tests/tools, B13 or Agent A files were changed.

Reproduce after the final local commit:

```powershell
git status --short --branch
git diff --name-only 7917048a6790ee683b5a40c137bdea7617d303fb...HEAD
git diff --name-only 697eb9adb428ae5c7181f2f6bc8232f6cc042b7f...HEAD
```

Stop after this handoff. No transport/B15/B16 implementation or remote publication
is part of this task.
