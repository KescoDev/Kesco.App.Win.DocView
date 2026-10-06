# Agent A — B13-RD recovery desktop handoff

06.10.2026. Branch `audit/codex-agent-a-remediation` only.
Task: [agent-a-b13-recovery-desktop](../tasks/agent-a-b13-recovery-desktop.md).
Assignment SHA `6bd61c7de48f06d979e1e4272bb09ae33aa9fc4d`;
starting SHA `4b34531ad0cca91f56ffaa775cf8d12316d984c6`;
final code/validation SHA `c7e02aa49e796991f52f70043aeda004d243460a`.
The final documentation/push SHA is reported after Git creates it, not guessed
inside this self-referential report. Coordinator acceptance is separate.

## Delivered route and boundaries

The existing stand root retains the actual last save result, including Unknown
and partial observations. Cancelled windows do not erase that handle. Recovery
opens only for its exact OperationId/backend/known IDs/required groups. New
observed IDs cannot retarget; confirmed groups cannot regress. Mode and current
warnings come from an actual validated fresh provider review, not an ID count.
HasCurrentResult separates a matching current observation from retained history.
Failed/cancelled checking returns no new result; the root retains its handle with
a historical-attempt caption. An old complete receipt is not re-reported as a
successful current check. NotStarted/Rejected do not claim partial effects.

“Проверить сохранение…” opens `DocumentSaveRecoveryWindow`. “Проверить” calls the
original coordinator's RecoverAsync (probe + journal observation only), then the
existing readonly completion review where capability/confirmed content permit.
It never calls SaveLocal, Submit, file preparation/dispatch, optional follow-ups
or group completion. Missing journal/content, cancellation or foreign observations
clear review and retain trusted facts without claiming the operation never saved.

“Завершить оставшиеся…” obtains a new current review and opens owned modeless
`DocumentSaveCompletionConfirmationWindow`: missing groups, actual IDs/mode,
scalar type/person/link-target/direction/field/fax identities and current country
warnings. Private requisites, paths, revisions, stage tokens and exception values
are not dumped. Cancel is default; Cancel/Escape/title-close/caller cancellation
never approve. Explicit approval creates a fresh AttemptId and uses existing
ContinueCompletionAsync/CAS. Only missing groups are applied, preserving content
and original identities. Native continuation stays unavailable.

`--demo-save-recovery` uses the existing CatalogPublished fault once in an explicit
private stand scope; optional `--demo-save-unc` selects the already marked real UNC
archive. No native SQL services are constructed. Runtime reopen resolves drafts,
drains views/services and opens identical captured options/catalog/journal/artifacts.
It retains the original in-memory trusted handle; no clean/reset/source selection,
generic directory scan, second journal/retry engine or new durable handle store.
Fresh-process recovery without an originating trusted handle remains unavailable;
the executed restart is a same-process runtime restart, explicitly labelled so.

Root commands serialize and own finite 15-minute interactions; completion commands
own five-minute deadlines and the prompt has two minutes. Close cancels/joins
commands and actual prompt/recovery Closed before disposing their borrowed runtime.
One root handle, one active recovery/prompt and existing bounded save/editor lists
bound admission/history. View callbacks cannot orphan drain/admission. Refused
draft shutdown preserves owners; disposal errors permit explicit close retry.
Runtime/private evidence is retained. There is no native source checkpoint,
cleanup, Work/message/link/form/navigation replay or B14 filesystem integration.

## Source and decisions

Legacy read-only HEAD `cda8bc4eb27e7c72189ed40781b1d10cbebf1537`;
Data gitlink `e04c55a34e04b207020138eadbacd9336fee0159`;
Document gitlink `cde65781b44a50b6abeef150baec2e23688e6cbd`.
Inspected CP1251 sources:

- `Kesco.Lib.Win.Document/Dialogs/AddDBDocDialog.cs:818–852`: insertion response,
  actual IDs and subsequent person writes/failure path.
- `Kesco.Lib.Win.Document/Components/SaveToArchiveComponent.cs:141–208`: native
  success callback/optional Work/link/send/navigation sequence.
- `Kesco.Lib.Win.Document/Components/SaveFaxComponent.cs:22–28`: fax association
  and base success callback.

Modern contracts remain [ADR 0007](../adr/0007-document-save-protocol.md),
[completion assignment](../features/document-save-completion-continuation-assignment.md),
[runtime assignment](../features/document-save-runtime-assignment.md), and
[finalization assignment](../features/document-save-finalization-assignment.md).
This concrete client UX implements existing [DIV-132](../legacy-divergences.md).
No new business DIV, server-visible DB pattern, field write or native capability.

## Validation and evidence

[Detailed case matrix / commands / limitations](../features/agent-a-b13-recovery-desktop-validation.md)
contains named portable and actual-worker assertions and semantic GUI steps.
All runtime results are independently executed on this VM by Agent A; no external
server/hardware behavior is inferred from them.

- Focused format and verify: PASS; Release 0 warnings/errors, 7.89s.
- Save/recovery/ownership/dispatch/architecture/MVVM profile: **59 PASS, 0 FAIL,
  0 SKIP**, 2m05s, exit 0. New portable cases: 27; actual-worker cases: 6,
  including 3 new completion VM/restart/prefix cases.
- Final portable/ownership/dispatch/architecture/MVVM after caption correction: **55 PASS / 0 FAIL / 0 SKIP**, 973ms, exit 0. Runtime cases were unchanged by that caption correction.
- Final unfiltered regression: **1786 executed / 1786 PASS / 0 FAIL / 0 SKIP**, native exit **0**, supervisor **NormalExit**, **292.20s**. Same frozen code, no filters/exclusions/reset. SQL/save stand opt-ins both enabled.
- Final supervised local completion, UNC completion, recovery-close-during-prompt, root-close-during-prompt: **4 PASS**, each Success=true, native exit 0, actual root/decoder exit, no forced cleanup.
- Plan validator: 21 areas/assignments, 42 scenarios, 80 commands, 11 contexts;
  23 StandVerified and 0 ParityVerified, consistency PASS. B13 rows remain InProgress.
- `git diff --check`: PASS. Seven Agent B roots and coordinator-owned files: 0.
  Application/Domain save, Infrastructure/DocumentSave, persistence/DataAccess,
  native composition, schema/seed, packages/projects, legacy/submodules: unchanged.

Actual-worker assertions: unchanged source SHA256, exact original operation/doc/
image IDs, one original canonical publication, persons once, fax once; when links
are required, links once and confirmed prefix survives restart/cancel/stale review/
revoked facts. The links case creates a separate authorized fixture target before
the original save; that separate publication is not a recovery dispatch. No second
content Save is issued during recovery/completion. Injected failures are simulated,
not a real outage. Portable tests simulate cancellation/late response; GUI ownership
cancellation is verified during a real prompt, not a slowed real-provider read.

TEMP-only evidence root: `C:/Users/Nick/AppData/Local/Temp/docview-b13-rd/`.
TRX: `desktop-profile-current-proof.trx`, `desktop-portable-proof-final.trx`, `desktop-unfiltered-confirmed-current-proof.trx`; supervisor receipt/stdout/stderr beside the final TRX. GUI directories: `gui-local-current-proof`, `gui-unc-current-proof`,
`gui-recovery-close-current-proof`, `gui-root-close-current-proof`. Each stores
state/version, PID/start ticks, semantic screenshots and result.json. Screenshots
were inspected; no artifacts/raw logs/fixtures are committed. Forced kill cannot
be reported as clean shutdown/PASS.

The first full run on this final code had 1785 PASS / 1 FAIL / 0 SKIP, exit 1, 338.64s. Untouched out-of-scope `SourceLookupLifetimeTests.SupersedingEmployeeInputCannotApplyAnEarlierEnterEvenWhenProviderIgnoresCancellation` timed out at line 102 (three-second completion wait). Its full class passed isolated, 5/5, 118ms; then the identical-code full run without concurrent GUI passed all 1786. Scheduling/load sensitivity is inferred, not a proven cause or fixed defect. Thresholds and cases were unchanged; the initial failed TRX remains in TEMP. No failure was excluded or relabelled.

## Exact changed files and commits

Within `src/DocView.Presentation.Core/DocumentSave/`:
`DocumentSaveCompletionViewModel.cs`, `DocumentSaveStandViewModel.cs`.

Within `src/DocView.Presentation.Wpf/DocumentSave/`:
`DocumentSaveCompletionConfirmationWindow.cs`, `DocumentSaveCompletionInteraction.cs`,
`DocumentSaveRecoveryWindow.cs`, `DocumentSaveStandDesktop.cs`,
`DocumentSaveStandDesktop.Recovery.cs`, `DocumentSaveStandWindow.cs`.
Also `src/DocView.Presentation.Wpf/Program.cs` (explicit demo entry only).

Tests/tools: `tests/DocView.Tests/DocumentSaveRecoveryDesktopTests.cs`,
`tests/DocView.Tests/DocumentSaveStandRuntimeTests.cs`,
`tools/Test-DocViewSaveRecovery.ps1`.
Docs: new assignment/validation under `docs/features/agent-a-b13-recovery-desktop-*`,
this handoff, `document-save-progress.md`, `document-save-desktop-assignment.md`,
only B13.01/B13.02 evidence/remaining in `docs/migration-progress.csv`.

Local intermediate commits:

- `533e741`: exact-result state/stand composition and assignment before code.
- `df8f379`: actual owned WPF recovery/confirmation windows and root buttons.
- `89b6781`: provenance/lifetime/cancellation tests and finite GUI; intermediate
  unfiltered **1780 PASS / 0 FAIL / 0 SKIP**, exit 0, 289.86s.
- `cd89665`: actual scalar targets in approval, confirmed-links prefix coverage,
  focused format/build/profile; intermediate unfiltered 1782 PASS / 0 FAIL / 0 SKIP, exit 0, 321.91s.
- `c7e02aa`: current observation vs retained complete history, truthful no-effects captions, regression coverage and final format/build. Final code frozen; docs-only handoff follows.

## Remaining gates and publication

B13 remains InProgress: existing-rendition/subset/remainder/copy/printed/deletion
desktop composition, native master/file CAS/replacement/merge/deletion contracts,
native optional follow-ups, large-save profiling, SQL Server 2008 R2 runtime and
production parity. Fresh-process exact trusted handle transfer is not introduced.
No B14 development/import or broader migration work is started by this handoff.

After all results and scope checks complete, ordinary push only this audit branch,
verify remote SHA, then poll that same origin branch every five minutes and read
the next coordinator assignment. No force/rebase/main/tag/submodule publication.
