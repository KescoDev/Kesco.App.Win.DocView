# B13 — save-dialog MVVM and desktop composition

Assignment05.10.2026 before presentation logic. Follow [save workflow](document-save-assignment.md),
[routes](document-save-routes-analysis.md), [catalog owner](document-save-catalog-owner-assignment.md),
[viewer](document-save-viewer-assignment.md), creation review/type/default/Similar
and required/optional completion assignments. Do not treat temporary preparation
or an output ID as successful save. Native master/CAS remains capability-gated.

Source references: Kesco.Lib.Win.Document/Dialogs/AddDBDocDialog.cs,
AddDBDocDialog.Designer.cs, AddDBDocDialog.resx and localized ru.resx;
SavePartDialog/SimilarDocsDialog; DocControl.SaveNew and save component callbacks.
Whole source business routes are recorded in the linked analysis, not guessed here.
The neutral creation dialog starts with new-document/local-file flow. Existing,
printed, replace, subset and recovery routes reuse immutable request captures and
their current full-baseline admission; they must not silently become new-document
save. Separate acquisition/merge/deletion contracts remain assigned capability gates.

## Presentation logic before visual

Portable MVVM owns type/name/number/date/protection/description/person choices,
output format and an opaque local import registration. Picker and explicit warning
confirmation are UI ports with caller cancellation and finite deadlines, not file
processing in WPF handlers. Capture the draft once, run current creation review,
show blocking issues and confirm exactly its warning list. MissingNumber requires
a renewed explicit NoNumber draft. Input cannot change during review/dispatch;
normalization produces a separate accepted candidate and preserves user input.
Each accepted action has one fresh OperationId; repeated input joins its command.

The registration remains alive until preparation consumes it or the actual action
finishes. Dispose unused/consumed registrations after that, never before dispatch
admission. Cancel/error preserves the user's original file. After any submitted
operation require another explicit source selection; after an unknown result block
new dispatch from this form and offer exact-ID recovery only, without rebuilding
the request. Success requires actual complete content/required mask and expected
backend. Simulator completion must never clear native dirty state or call native
Work/mail/form ports. Owner close cancels/joins picker, prompts and save command;
unresolved durable evidence survives composition shutdown.

Native and explicit stand composition remain separate. Stand directory captions,
persons/types/defaults and optional navigation are explicit fixtures; no native
facts or IDs are projected into the stand. Existing source/template settings and
Similar routes follow their assigned contracts and remain visible pending work
until concretely wired. No fabricated successful fallback for missing integrations.

### Two-step requisites and defaults integration

Source AddDBDocDialog.buttonOK_Click(baseEdit) applies current type defaults at
the explicit requisites transition; protection remains editable afterwards.
Portable state exposes initialization, current-type refresh, requisites review,
back-to-requisites and save as separate owned commands. Initialization captures
the native session template once and loads original preferences once per dialog;
failed/missing preferences never invent production defaults. Explicit stand choices
are separate fixtures and cannot call native settings/template/Similar adapters.
Stand type fixtures gain nullable DefaultProtection and a read-only type port;
OffersElectronicForm stays false while the stand form capability is unavailable.

Requisites review applies defaults to a detached draft, confirms the exact current
warnings and then exposes archive options. Raw strings stay unchanged. Later
protection/optional choices do not reapply type defaults; ordinary requisites
changes invalidate the transition and any Similar list. Before dispatch re-read
the same type options, review the current draft, compare the exact accepted warning
list and recheck current facts. Changed facts/defaults return to requisites instead
of dispatch. Original Similar service is an optional native-only read command,
using a structurally valid reviewed candidate; its results are private metadata,
not permission or a chosen existing target. No stand matching rule is fabricated.

### Existing renditions and editing-source capture

DocControl.SaveNew captures selected/all pages or one native-coordinate fragment;
AddDBDocDialog existing/printed routes retain the existing document and property
baseline, while reduced file-update replaces exactly the source image. Add portable
EditorArchiveSaveIntent from the displayed shared graph: DraftId, revision, full
fresh editing baseline and stable included page IDs in graph order. Validate the
detached recipe through DocumentSaveGraphPolicy before opening the save dialog.
No new graph/output/history/dirty checkpoint is produced by this capture.

Creation state can borrow that exact editing capture instead of a local picker;
the registry reserves the source during preparation. A closed/changed owner fails
instead of being reopened or substituted. After one submitted action this form
requires a fresh source capture, even for a known pre-dispatch failure.

Separate DocumentRenditionSaveViewModel takes one immutable existing-target request
for NewImage/PrintedForm/ReplaceImage/CopyImage. Composition owns any local source
registration until the action finishes. Validate origins before IO; current
admission supplies the exact warnings/capabilities and is rechecked after explicit
confirmation. Submit once with the captured OperationId, never convert a mode to
NewDocument. Lost/partial response exposes exact-ID recovery only; missing journal
does not prove no effects. Required completion and backend, not a positive ID or
prepared file, determine success. The model never checkpoints/discards a B12 draft,
deletes acquisition files, replaces a remainder or calls native optional ports
itself. Those separate capability/continuation owners remain explicit pending work.

Creation also captures an optional paper-original storage identity and complete
ordered base/result link targets, with full same-origin/actor property baselines.
These choices do not resolve archive paths or write metadata; admission and ordered
required finalization retain their existing authority. Capture the entire required
mask before dispatch, including links, so an unexpected task failure cannot
fabricate a Properties-only recovery result. Optional ReturnToSource cannot carry
desktop links. No fax acquisition is inferred from a numeric ID without its assigned
owner. Public success must match the submitted operation identity and required mask.

## Legacy visual after assigned logic

Source resource layout is710×459 logical units: requisites upper left(326×197),
persons below left(326×132); description upper right(365×83), archive/original
below it(365×120), links below right(365×128). Lower left: main/add-to-work/goto/
protection; lower right: send/template/new-window; OK/Cancel at bottom right.
Preserve this grouping and flow in a responsive two-column programmatic WPF Grid,
with concise labels and standard PNG command images. No legacy resource deserialization,
absolute pixel cloning, enormous explanatory tooltips or implementation text in UI.
Required warning/recovery dialogs have distinct finite owned states; unexpected
menus/native validation dialogs must be handled by the external GUI supervisor.
List/thumbnail visuals stay virtualized/lazy. Read-only stand capabilities are
explained once at entry; unavailable optional integrations cannot accept stand IDs.

## Acceptance after full logic and visual

Then new B13 automated tests, original provider descriptors/receipt/failure tests,
stand durable save/reopen/fault/restart/UNC/provenance tests and finite GUI including
warnings/cancel/close/unknown recovery and edit/save. Measure compressed100MiB save
and visible-page latency/memory. Existing regressions/builds/format are allowed
during logic. Source resource analysis is not a runtime baseline screenshot or
production parity; unresolved native contracts remain explicit in the ledger.
