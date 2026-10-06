# A-DEV-01 — selected pages, remainder and independent desktop copy

Assignment recorded before implementation, 06.10.2026. Task/source coordination
SHA `b2932ba`; branch `codex/agent-a-development`, accepted checkpoint `0e0ffd3`.
Read [task](../tasks/agent-a-main-development.md),
[subset protocol](document-save-subset-assignment.md),
[runtime](document-save-runtime-assignment.md),
[editing preparation](document-save-editing-preparation.md) and
[desktop recovery](agent-a-b13-recovery-desktop-assignment.md).

## Verified references and present gap

Legacy HEAD `cda8bc4eb27e7c72189ed40781b1d10cbebf1537`, Document gitlink
`cde65781b44a50b6abeef150baec2e23688e6cbd`, ImageEditor gitlink
`8e6c4548e66ddbacf6d53a8b7fdf020c3d6f46a2` (read-only CP1251).
`Kesco.Lib.Win.Document/Controls/DocControl.cs:2019` SaveNew captures source
identity and selection; after successful SavePart it opens SaveChangesDialog.
Its save continuation uses the full DocImageInsert wrapper for an archive source,
not reduced file update; discard disposes only the complementary clone; show-copy
opens another document window before releasing that clone. The whole-file byte
copy and unstarted Tasks/message pumping are implementation debt, not contracts.

`Dialogs/SavePartDialog.cs` has two rows: contiguous From/To and free multiple-page
input, followed by OK/Cancel. Current page or existing multiple selection defaults;
all-page OK is disabled. `Dialogs/SaveChangesDialog.cs` groups Save/Don't save,
indented Open copy, OK/Cancel and a distinct busy/failure state. Preserve this
composition using C# WPF, explicit errors and owned asynchronous commands.

Current portable page selector, remainder decision, independent Application copy,
stand conditional replacement and exact-result recovery already exist. Actual
worker tests verify their contracts. No concrete page chooser, remainder window,
copy host or archived-editor entry exists in the standalone desktop root.
Implement composition, not another preparer/save engine/store/SQL path.

## Ordered implementation and state

1. An actual complete standalone new-document receipt enables opening its archived
   image in the existing shared editor. Resolve only that receipt's exact context
   and image through existing content/access ports. An incomplete/unknown receipt
   cannot open an assumed saved source. Existing fax acquisition remains separate.
2. A source with more than one included page enables Save part. Capture immutable
   graph revision/current page/stable selected IDs into the existing page selector.
   The source-shaped chooser preserves raw invalid text; empty, all-page and invalid
   selections cannot accept. On acceptance revalidate editor publication and exact
   revision, then capture stable IDs through the existing graph policy. A changed
   editor fails instead of interpreting old numbers on its new order.
3. Open existing AddDB new-document review with EditorArchiveSaveIntent. Its
   coordinator prepares selected/remainder through the same native worker and
   independent durable companion owner. Retain the actual first result even when
   close/cancellation races it. Do not mark an Unknown/partial result complete,
   clear dirty history, delete original bytes or repeat a submitted first request.
4. One originating subset result is retained by desktop composition. On complete
   first receipt the remainder decision becomes available. Unknown first results
   use existing readonly recovery/explicit completion; only an exact complete
   observation opens the remainder. Closing a decision merely retains it and allows
   reopening; it is not discard. No generic journal enumeration or new handle store.
5. Save remainder uses existing stand replacement and its exact second identity.
   Fresh review/confirmation is separate from submit. The original shared editor
   must close through its existing dirty/Cancel/Discard review before the owner-free
   replacement reservation; Cancel retains the first result/remainder/editor.
   No hidden dirty discard or simulated native success. After Unknown second submit
   only readonly second recovery is allowed; no new second or first dispatch.
6. Don't save explicitly releases only the owned remainder. Optional Open copy
   prepares a separately owned native lease, opens and acknowledges an actual lazy
   preview window, then transfers ownership to that window before remainder discard.
   A failed/cancelled handoff closes the created window and joins its render task
   before returning ownership to the caller. Copy and original editor close
   independently. At most eight copy windows; rendering requests only the current
   page, bounded by the Application copy's one-active/eight-waiting gate.
7. Root shutdown cancels/joins active prompts and save commands, reviews shared
   drafts, closes actual copy/remainder/editor windows and only then drains runtime.
   A refused draft/lease cleanup keeps explicit retryable ownership; no orphan
   worker or silent durable evidence deletion. Runtime reopening retains the exact
   originating subset handle and restores companions through the existing catalog.

An actual Aborted first receipt exposes only explicit temporary remainder discard;
the existing journal proof is checked at execution, without claiming first success
or opening a copy. An actual pre-admission Rejected/Accepted/no-ID/no-completed-step
result permits a fresh chooser; missing journals or Unknown never grant that path.
For finite fault GUI tests, explicit standalone-only environment switches capture
`DOCVIEW_SAVE_SUBSET_SCOPE` (nonempty GUID N, not a path) and
`DOCVIEW_SAVE_SUBSET_RESPONSE_LOSS=None|First|Second`. The existing CatalogPublished
callback loses one selected subset response; the initial seed save is unaffected.
No normal/native composition receives this seam; it is injected response loss,
not an observed production outage. The scope persists unchanged on runtime reopen.

Root, VM and child interactions use the owning presentation context, finite
deadlines, existing AsyncUiCommand/OwnedWindowRequest and shared safe ILogger.
Display result/progress messages rather than paths, hashes, private leases or raw
exceptions. New UI files are outside B's reserved whitelist. No shared style change.

## Capability and fidelity boundaries

### A-DEV-01-C1 retention/admission contract (before correction)

Review ADEV-R1 found that a later local/fax save could displace the sole root
recovery handle. The pre-fix regression at `165d80b` uses real distinct P/Q fake
results and reproduces all four Unknown/partial × local/fax paths (4 failures).
Correction [task](../tasks/agent-a-subset-recovery-retention-corrections.md) has
priority over the next migration stage. Apply [DIV-137](../legacy-divergences.md#div-137--последовательное-сохранение-с-доступным-восстановлением).

The standalone root admits one originating save at a time. New local, fax and
subset writes are refused **inside portable execution**, with a concise status,
while its actual result is Unknown/partial/nonterminal or the subset companion
has not been explicitly resolved. Buttons may remain invocable to explain the
refusal; disabling a WPF button alone is not enforcement. Platform interactions
also check the same hold before creating a new save window. Recovery, reopen,
draft review and close remain available through their existing owners.

The hold releases on an exact complete or Aborted result (or actual no-effect
pre-admission NotStarted/Rejected receipt with Accepted phase, no identities or
completed steps), **and**, for a subset, only after its explicit remainder
disposition has resolved. A completed first receipt alone does not release the
companion hold. Closing/cancelling a window, null recovery, missing proof, cleanup
failure and runtime reopen do not resolve it. An unknown second stays pinned in
the independently accessible remainder continuation until verified completion.
No generic recovery store, guessed identity, content replay or server change.

Every save/recovery observation is captured before HWND/model cleanup, including
ordinary/fax late results. Failed cleanup cannot strand the handle. Cancellation
without a new result retains the last observation; recovery must match its exact
operation/backend/requirements/identities and monotonic completed steps. A new
Q can start only after P and its companion are resolved; actual Cancel/null Q
then leaves the previous completed observation accessible.

Add P→Q regression local/UNC with First response-loss, refused Q before and after
reopen/partial recovery and first completion, cancelled remainder, exact explicit
completion/disposition, then actual successful Q and cancelled next review. Check
canonical identities and publication count (seed + P + Q = 3), source hash and
actual root/worker exit. Repeat the unchanged 14 cases alongside the new cases;
one full unfiltered opt-in suite and discovery reconciliation follow.

Unknown-first GUI exposed retained preparation blocking stand shutdown transfer:
the selected working output stays owned until completion, even though stand
staging already owns an independent durable copy. Add a **stand-only** shutdown
handoff in the existing preparer/runtime: after encoding has actually completed,
read/validate the exact existing journal and independently verify its sealed stage
via the read-only IDocumentSaveStageVerifier port before releasing only temporary
preparation leases.
The separate durable remainder is then verified/transferred by the existing owner.
Missing/mismatched/unsealed evidence, native context and active encoding refuse
handoff; no dispatch, finalization, journal change or stage/canonical deletion.
Failed handoff keeps recovery usable and supports explicit close retry. Add
real-worker unknown-first restart and negative portable ownership tests. This
changes only volatile stand ownership, not server access or business results.

Actual-worker fault validation found that second readonly recovery can retain a
confirmed image with incomplete PropertiesAndPersons. Extend the new remainder
view with a separate explicit completion action using the **existing**
DocumentSaveCompletionViewModel/review/approval engine (DIV-132), never another
second Submit. The platform presents exact pinned second recovery and a fresh
approval; after it closes the remainder VM independently calls the existing
replacement readonly recovery to verify canonical completion before cleanup.
Cancellation/partial recovery keeps the same owner; first result remains unchanged.
This is desktop wiring of the already implemented stand continuation, with no new
native/server access pattern or automatic approval. Test the actual partial second,
cancelled approval, runtime reopen and confirmed missing-group completion with
publication count unchanged.

This implements the **standalone simulator archive** local/marked UNC slice only.
Native Save-to-original, arbitrary local file overwrite, native SQL remainder RPC,
master merge/delete, production B14/browser/mail/print remain unavailable. Positive
IDs never activate them. Copied sealed content permits an independent readonly
preview, not an invented editable local-source or archive permission contract.
Existing DIV-128/129/130 and DIV-132 apply unchanged. No new business divergence
is intended; any discovered one must be recorded before changing behavior.

Both outputs follow captured included-page order, transforms/crops and annotations;
previously excluded pages remain excluded. No full-file RAM copy/full-page cache.
Source fixtures and first saved document remain intact after remainder errors.

## Validation after logic and UI

Focused portable tests in DocumentSaveSubsetDesktopTests: invalid/range/stable-order
capture, double-submit, cancellation and retained originating receipt, late first
result, readonly reopen, unknown second pin, explicit discard, transfer acknowledgment,
independent copy close, failed disposal/retry and root-close observation. Reuse
existing actual-worker save/ownership tests; add real-worker cases where desktop
composition introduces an uncovered boundary. Do not substitute fake success for
the integration path.

Finite supervised GUI under tools/validation/subset-desktop: local and existing
UNC, actual source PDF/TIFF worker, invalid/all-page chooser, first save, cancel
remainder, save/discard/copy, copy usable after original editor closes, explicit
second confirmation/recovery, root close during prompts/encode/save and normal
owned app/worker exit. Capture checkpoints and source/fixture preservation receipts
in private TEMP. Coordinate stand use by published handoff; no foreign input or
process termination. Then one full unfiltered suite with SQL/save opt-ins, zero
failures/skips and reconciled discovery. Format/verify/build before acceptance.

Publish scoped validation and agent-a-main-development-handoff plus candidate
ready-forms inventory with exact tested SHA. Keep B13 rows InProgress: this slice
does not close existing rendition/deletion/native/external/whole-stage gates.
