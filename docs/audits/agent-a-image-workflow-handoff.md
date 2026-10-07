# A-DEV-04 — connected image workflow, executor handoff

Branch `codex/agent-a-development`; coordinator base
`0cab81e1aa3eb1a80b70d1edc70b322a0951608a`.
[Task](../tasks/agent-a-image-workflow-completion.md),
[preimplementation assignment](../features/agent-a-image-workflow-assignment.md).
Initial logic/UI `19e622b`; meaningful regressions/lifetime corrections
`1591e4ed8f9ddfdf4f9721aba7c303cf53e53080`; new-window idle-close fix
`022c89d2fa509f8c9d484b9d8ccd06ebf92aa3e3`.
Final implementation/test/tool candidate and connected GUI source:
**`785f8e8ead675c4ea405fda384270decb21c50a2`**.
Report/publication SHAs are recorded separately after ordinary commits; this
document does not invent its own commit hash or coordinator acceptance.
Completed report commit: **`18379a74f7ee8d99e77c770f8e6ea58f555da8c7`**.
The following publication-metadata commit changes only this report SHA note;
remote verification is retained in the private publication receipt. No A-DEV-04
runtime source changed after the full run at785f8e8. Later coordinator View
transfer has a separate merge/build record below.

## Implemented user cycle

Standalone `--demo-save` / `--demo-save-unc` now has a trusted bounded target
selector: 32 document metadata rows per page, images only for the selected
document, recycled WPF grids, fresh full origin/property/image/main revision on
acceptance. Arbitrary positive IDs and visible captions confer no authority.
Cancel retains the previous target and joins pending reads; ignored cancellation
cannot publish a late selection. View notification failures cannot orphan reads.

The selected current target opens through the existing shared editing host and
registry. SaveAll captures every included page from that same queue-owned draft
and transfers independent prepared output to the existing save coordinator.
New-document SaveAll and ordinary full stand replacement work. Replacement
keeps the actual image ID, printed/storage/main identity and existing requisites
and persons; current content points to a new immutable operation/file. It requires
an exact published source owner and fresh captured destination, reserves the
existing registry admission marker through dispatch, and never checkpoints or
discards a draft because a simulator save completed. Explicit dirty disposition
remains separate from approving replacement. Actual committed facts are reread
for the list and fresh editor, rather than manufactured from a historical receipt.

Deletion uses the existing deletion service and captured full current facts,
explicit confirmation, current guards and registry reservation. Main/last-content,
signatures, historical restrictions, rights and stale revision remain provider
decisions. A dirty affected editor requires a separate leave decision; Cancel
prevents dispatch and retains undo. A successful delete removes only the current
catalog metadata reference. Physical canonical files and historical save/deletion
evidence remain. No deletion undo or archive-file cleanup was introduced.

The originating unresolved save, deletion or remainder blocks other writes at both
portable command and desktop execution admission. Outcomes are retained before
window cleanup; Cancel/null/cleanup failure cannot displace the exact handle.
Submitted Rejected deletion is recovery-only until exact proof: rejection or a
missing record does not prove historical absence. Completed deletion proof cannot
be demoted by a later missing/changed probe or replaced by another operation.
Same-process runtime reopen retains the original handle. Save recovery is readonly
until fresh explicit missing-group approval; deletion recovery is readonly.
Neither calls Submit/Delete again. Stand replacement's existing
PropertiesAndPersons completion group observes the retained facts; it does not
write new requisites/persons. Full stand editing captures also receive the existing
verified sealed-stage shutdown handoff, freeing only independently backed temporary
output without resolving uncertainty or checkpointing the source draft.

## Boundaries and visual evidence

Only existing standalone DocumentSave, portable save/deletion state, shared
editing reservation/preparation and stand infrastructure were extended. No second
engine/journal/provider, native DB mode, arbitrary destination, new DB field/RPC,
production composition, browser, full-page-cache enablement or B14 work.
All **49** revision4 B-reserved views, six transferred read-only support paths and
`LegacyParityVisuals.cs` retain their baseline blobs. MainWindow, Content,
Messages, Signatures, shared helpers/assets and public transferred content commands
were not changed. New forms remain A-owned candidates, not a transfer to B.

New C# WPF selector, deletion and short confirmation windows use source-shaped
document/image selection and explicit Yes/No or OK/Cancel groups. Full replacement
reuses the existing requisites window with irrelevant identity-changing controls
hidden. Important IDs are `Save.Target.*`, `Save.ImageDeletion.*` and
`Save.Image.Confirmation.*`. Idle X/Cancel close now posts the final WPF Close
through Dispatcher after the model drains, avoiding recursive Close in Closing.

Executor inspected final selection/replacement/dirty-retention/current-reopen and
exact recovery PNGs. Current reopened pixels show the saved rotation, not an old
cached original; rendering checkpoints wait for visible synthetic page ink as well
as ready commands. Default fit-to-width may put the synthetic green footer below
the viewport; the check uses the visible blue header. This is source comparison
and selected runtime inspection, not matched legacy/higher-DPI or whole-UI visual
acceptance. No screenshots or private catalogs are committed.

## Validation

Release build at product fix `022c89d`: **0 warnings / 0 errors**. Later `785f8e8`
changes only the new GUI tool. Focused dotnet-format whitespace checks were applied
to changed production/test sources; existing repository-wide findings are not
claimed fixed.

New regressions total **28 runtime instances**: 15 portable workflow/selection,
4 deletion proof/reopen, 5 actual-worker/reservation, 4 full-capture shutdown proof.
They cover foreign/lazy/stale selection, ignored cancellation and reentrancy,
failed notifications/cleanup, exact unknown interleaving/reopen, monotonic proof,
live SaveAll/replacement, retained source/history, missing/changed/unsealed stage,
wrong expected image, dirty reservation, revoked rights and stale dispatch.

| Targeted run | Actual result | Native exit / elapsed |
| --- | --- | --- |
| image-final-targeted | 26/26 PASS before two additional lifetime regressions | 0 / 96.63s |
| final-selector-lifetime | 19/19 PASS, includes all 15 final workflow and four deletion tests | 0 / 19.49s |
| startup-worker-diagnostic | 1/1 actual-worker SaveAll/replacement PASS | 0 / 49.53s |
| image-and-existing-save-regressions | 83/84 initially; sole failing assertion compared ImmutableArray containers, corrected to sequence equality and covered by image-final-targeted | 1 / 266.12s |

Earlier failing test receipts are retained. They identified missing explicit
fixture confirmations, required explicit completion after lost publication,
invalid use of current probe as historical-save authority after deletion, and
the collection assertion above. No regression was hidden by retrying until PASS.

Full unfiltered SQL/save opt-in result: **2169/2169 PASS, native exit0, zero failures/skips, 748.9s**.
This is the single full run after the completed logic/UI and connected GUI batch;
docs-only updates do not cause another full run.
Actual TRX:2169 results,2143 distinct result IDs and2143 distinct definitions;
26 runtime row expansions. Enabled SQL/save discovery returned2143 lines and its
caption multiset exactly matches the definitions, with2130 distinct captions and
13 existing duplicate captions. The four new test groups reconcile to15+5+4+4=28.
Raw supervisor, TRX and discovery receipts remain private; no full rerun followed
the documentation update.

`tools/validation/image-workflow/Test-DocViewImageWorkflow.ps1` borrows unchanged
finite supervisor/window-scoped driver; fresh strict catalog per case, sequential
fixture ownership, 600s scenario deadline, 65s step deadline, private artifacts.

| Final connected GUI | Result / observed root exit | Observed persistent decoder exits | Explicit publications / historical deletions |
| --- | --- | --- | --- |
| Full, local | PASS / 0; last exit checkpoint 96.1s | 0,0,0 | 4 / 1 |
| Full, marked UNC | PASS / 0; 97.1s | 0,0,0,0 | 4 / 1 |
| LostSave, local | PASS / 0; 69.8s | 0,0 | 3 / 1 |
| LostDelete, local | PASS / 0; final close 45.9s | 0 | 2 / 1 |

Local/UNC Full connect selection → live SaveAll → same-image replacement → actual
current reopen → main refusal → ordinary rendition → dirty Cancel → explicit
allowed metadata deletion. LostSave injects response loss after publication,
blocks delete, reopens runtime, reads the exact save and explicitly completes
missing groups without another file dispatch. LostDelete injects loss after
metadata publication, blocks save, reopens the exact deletion and reads its proof.
Every case asserts original source and all retained canonical hashes, exact
publication/deletion counts and actual normal exits. Native handles were retained
for observed persistent decoder children; short-lived completed jobs that exited
before handle acquisition are not claimed as observed process-exit evidence.
Private postrun manifests additionally retain current file/catalog hashes and
counts; they are postrun evidence, not invented before/after history snapshots.
Actual-worker tests independently compare serialized original save journal before
and after replacement/deletion and assert unchanged persons/requisites/history.

The first failed GUI attempts remain private: duplicate screenshot names; child
enumeration/exit race; actual idle-close WPF reentrancy fixed at022c89d; one cold
stand catalog worker startup timeout (10024ms); a false requirement for an
offscreen green footer; and the test's nonexistent ImageDeletions field.
The last assertion now checks the real DeletedImages contract and fails on an
absent contract rather than counting PowerShell @($null) as one deletion.
Each failure was examined before changing/repeating its affected scenario.
The cold-start timeout cause remains unproven; later actual-worker diagnostic and
four GUI starts passed, but this does not establish a cold-start fix.

Raw evidence: private TEMP `docview-image-workflow-50918998d80345a689f4249e35a78155`
(local pointer `%TEMP%/docview-image-workflow-evidence-path.txt`). TRX, first failures,
PNG checkpoints, own-process receipts, private catalog/history and hash manifests
are excluded from Git. Existing synthetic stand only; no schema/import/reseed or
production document writes.

## Remaining capability gates and publication

B13 remains **InProgress**. Native full-original/master/file CAS/RPC, native
document/form deletion or merge, native follow-ups, fresh-process generic recovery
without a trusted originating handle, SQL Server2008R2 runtime, production hardware,
fidelity/large-save profiling and whole-stage acceptance remain unavailable/open.
S04/F06/cold read and BUI-M01 remain open; no shell/metadata workaround was added.
An old save journal remains historical evidence when its image is superseded or
deleted; it is not current content authority merely because it once completed.
No production parity or coordinator acceptance is inferred from stand PASS.

Final release/frozen-file check: **2026-10-06T21:36:06Z: zero relevant application/worker/testhost processes; all56 frozen blobs unchanged; zero forbidden DB/output/coordinator path changes**.
Unrelated preexisting untracked root DocumentEditingHostService.cs is untouched
and excluded. Ordinary publication only to own branch after final checks/report;
verify remote HEAD. Latest user instruction: poll that branch every **15 minutes**
only after publishing the completed report, never during active assignment work.

Publication encountered an advanced coordinator branch, so ordinary merge
**`790ca27d4ba12f299a3966773d6339506160c556`** incorporates coordinator
`7457bf3` and its A-DEV-05 assignment. The13 reviewed View blobs from the exact
night transfer manifest match; nine differed from the earlier A baseline.
Merged WPF build passed with0warnings/errors in25.20s. This later source is not
misrepresented as the full-tested785f8e8: A-DEV-04 code/stand tests are unchanged,
and future workspace-composition changes receive their own focused validation.
New task ownership revision5 supersedes the earlier49-view reserve after this
handoff candidate. The old frozen check above describes785f8e8 before coordinator
transfer; coordinator-provided changes are not agent edits to that old reserve.
A-DEV-05 is already assigned, so work continues immediately after publication,
with no idle polling during active work. The15min interval applies once the
completed assigned package is published and waiting for another assignment.
