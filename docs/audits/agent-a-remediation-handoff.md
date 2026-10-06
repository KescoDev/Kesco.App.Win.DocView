# Agent A — remediation handoff

Branch: `audit/codex-agent-a-remediation`. Assigned work:
[START HERE](../codex-prompts/agent-a/00-START-HERE.md), Steps 01–04, **no B14+**.
The user subsequently authorized publishing only this branch after completion,
then checking its remote tip every five minutes for the next assignment.
Coordinator updates of this same origin branch may be incorporated by ordinary
merge under [the published workflow](../tasks/agent-branch-workflow.md).
No other agent's work, rebase, submodule split or history rewrite is authorized.

Final regression investigation: the unrestricted run had ten SQL fixture
precondition failures and one logging timing failure. The repeat excluding exactly
those ten SQL cases ran 1744 tests: 1742 passed, two failed. Reading an active log
with File.ReadAllLines denies its writer's access under Windows; the logging test
must explicitly share read/write/delete while observing file delivery. Decoder
shutdown can release capacity while cancellation is being propagated; recheck
cancellation after admission, inside the capacity-release finally boundary.
The shutdown test must first observe an active decoder and its fake must respect
cancelled admission before counting a decoder invocation. These changes preserve
existing cancellation semantics and do not change any SQL/server-visible workflow.

## Reviewed revisions and checkpoints

- Assignment/code baseline: `697eb9adb428ae5c7181f2f6bc8232f6cc042b7f`.
- Branch start including prompt pack: `f0a80e943cff77c9149843b372ec2681784165d5`.
- Current task: `docs/codex-prompts/agent-a-remediation.md`; original assignment
  SHA `f0a80e943cff77c9149843b372ec2681784165d5`. Completion status:
  **remediation assignment complete with explicitly documented native/stand blockers**;
  whole B13 remains InProgress, not a production release.
- Coordinator policy updates fetched from this same branch:
  `52bcb42` (seven Agent B roots) and `84125749a2d08d1a2b68cadb52f35f073c1148ac`
  (publication permission/current assignment). They change no implementation.
- Reviewed implementation checkpoint: `118c5e1edc688fdccdc474fb8a01c824dda08b57`.
  The final regression/handoff commit follows this checkpoint. Its SHA must be
  read with `git rev-parse HEAD`; the document cannot contain its own commit hash.
- Legacy read-only HEAD: `cda8bc4eb27e7c72189ed40781b1d10cbebf1537`;
  DALC `e04c55a34e04b207020138eadbacd9336fee0159`, Document
  `cde65781b44a50b6abeef150baec2e23688e6cbd`.

| Local commit | Purpose |
| --- | --- |
| 5d1719e | Independent active B00–B13 server-contract source audit |
| c52a066 | Original settings view, ANSI pins, autocommit boundary and unknown outcome |
| d027481 | Original shared membership view/individual commands, retained partial effects |
| f95b08b | Original country and child-contract scalar reads |
| fb32faf | Separate historical/current dispositions and implementation/acceptance status |
| 118c5e1 | B13 lifecycle fixes, accessible captions, actual-worker/fault tests and supervised GUI |
| 6c14210 | Final Release/1744-test validation, cancellation guard, logging test correction and handoff |

Coordinator-only changes from 52bcb42 and 8412574 were incorporated by ordinary
merge of this same origin branch after that checkpoint. The sole conflict was
AGENTS.md publication wording, resolved by retaining the new seven-root ownership,
same-branch merge permission and the user's final completion/5-minute polling rule.
No implementation file changed during this merge; no other branch was imported.

## All 21 NeedsContractEvidence items

Verdicts apply to the examined current enabled path. Preserved is source evidence
of purpose/targets/wire/boundaries, **not universal production runtime parity**.
Exact callers, parameter types/order/omissions, original effects and limitations:
[individual audit](dataaccess-current-disposition.md) and
[registry](div-dataaccess-contracts.csv). Historical `Status` is retained;
`CurrentDisposition` is separate.

| DIV | Current verdict | Finding |
| --- | --- | --- |
| 025 | Preserved | Original link/type predicates |
| 026 | Preserved | Original non-annulled group meaning |
| 027 | Preserved | Image/DSP correlation |
| 029 | Preserved | Unsupported encoding refusal; no invented native input |
| 030 | Preserved | Original document-number position |
| 035 | Violation fixed | vwНастройки, ANSI VarChar CSV, no outer transaction/write locks/retry |
| 036 | Preserved | Authorized linked groups; hidden payload not consumed |
| 039 | Preserved | Original S/C types |
| 042 | Preserved | Original title prefix |
| 044 | Preserved | Original printed-form lookup |
| 046 | Preserved | Original storage Parent route |
| 047 | Preserved | Employee parser/escaping; no new writes |
| 053 | Preserved | Sorting before bounded client paging |
| 060 | Violation fixed | Independent original work-view add/remove; partial prefix retained |
| 066 | Preserved | Explicit previously approved nested subscription rule |
| 070 | Preserved | Similar/link payload hidden client-side |
| 071 | Violation fixed | Original unordered TOP1 country scalar and no-row zero semantics |
| 079 | Violation fixed | Original GetSlaveType TOP1/Int DocID, separate URL14 read |
| 099 | Preserved | Original stamp TVF and stable display order |
| 100 | Preserved | Original optional stamp insert fields |
| 122 | Blocked | Native sent-fax/image-delete effects not fully available; simulator is separate |

## All 17 historical ConfirmedContractChange items

| DIV | Current verdict | Recheck |
| --- | --- | --- |
| 028 | Preserved | Original independent saved-query commands |
| 031 | Preserved | Tree/doc-list procedures, original VarChar path and result cap |
| 032 | Preserved | sp_DocFullPath original input/output types/sizes/nulls/settings effects |
| 033 | Preserved | Original archive-folder transfer RPC/return count |
| 034 | Violation fixed | Initial sp_Настройки retained; preference write restored to vwНастройки/autocommit |
| 057 | Preserved | Original apply-rule RPC; root optional source omitted |
| 058 | Preserved | Active Business/Documents/FolderRule thirteen-field CRUD, individual view commands |
| 059 | Preserved | Original apply-rule Int/Bit arguments and no external transaction |
| 061 | Preserved | Original independent shared-grant operations; same-value write retained |
| 063 | Blocked | Typed original copy RPC restored; implicit-open replication/native file boundary unavailable |
| 067 | Preserved | Original property/person view commands and confirmed partial groups |
| 073 | Preserved | Financial view deletion before separate ID-only signature deletion |
| 074 | Preserved | Original Similar RPC types/order/default omission and DBNull date |
| 075 | Preserved | Original check/make link RPCs and independent order-view mutations |
| 076 | Preserved | Property history reuses original provider; no invented atomicity |
| 077 | Preserved | Signature history retains optional columns/UTC/@@IDENTITY/separate financial effects |
| 078 | Preserved | Link history reuses original preflight/commands and partial-effect observation |

Overall 41 current records: **31 Preserved / 5 Violation fixed / 5 Blocked**.
Additional historical native pending items 080/121/123 remain Blocked. All 133 DIV
section fingerprints match the registry. No remaining demonstrated contract
violation was found in the examined enabled paths; unknown disabled paths do not
become approved contracts by passing simulator tests.

## Native blockers and conditions to close

| Boundary | Condition to close |
| --- | --- |
| 063, archive copy/open replication | Original discovery/implicit replication effects, real provider and guarded native file test; no guessed follow-up |
| 080/121, native file save/replace | Original master/file implementation, output IDs, replication/failure effects and conditional source/signature authority; validate lost response without resend |
| 122, native image delete/fax | Exact association/history/main/signature guards and real native effects; stand metadata receipt is insufficient |
| 123, merge/document/form delete | Obtain missing master procedure/native effects, then implement original adapter and validate; do not call missing procedures experimentally |
| 060, shared foreign membership removal | Original vwДокументыВРаботе must expose the captured owner's row; FullAccess alone cannot bypass its SID filter. Currently refused before dispatch |
| Production/SQL2008R2/external pages | Actual production-equivalent environment and legacy runtime comparison; SQL2022 or textual compat=100 is insufficient. External selector URLs were deferred by user |

## B13 supported scope and remaining integration

| Route | Current implementation/validation | Remaining |
| --- | --- | --- |
| New local document | Stand Application/runtime + actual-worker save, supervised narrow→expanded review/picker/warnings, actual exit PASS | Native master/file adapter; whole production parity |
| New UNC document | Same GUI using actual localhost SMB share PASS; original PDF unchanged | Production share/security/large-save profiling |
| Acquired fax SaveAll | Shared actual acquisition owner; actual-worker edited save associates exact original fax; dirty shutdown requires explicit decision | Full save-fax desktop acceptance and native acquisition/file integration |
| Acquisition close | Supervised dirty root Cancel retains usable editor; explicit Discard closes child/root PASS | Production external acquisition |
| Existing/printed replacement | Actual-worker printed insert/replacement across all matching images and restart observation PASS | Complete desktop route/GUI; native master file contract |
| SavePart/remainder/copy | Actual-worker archived draft subset, independent remainder/copy, explicit discard PASS | Concrete decision/copy windows and second-save desktop route; native/local conditional replacement |
| Recovery/explicit completion | Lost published response, restart read-only recovery, new reviewed missing-group completion and duplicate attempt PASS; one file publication | Concrete recovery/continuation desktop windows; native completion remains read-only/gated |
| Image delete | Actual-worker metadata delete + historical receipt recovery; source content remains independent | Concrete deletion GUI and native history/file effects |
| CopyImage/merge/document/form delete | Pure review/admission/typed boundaries present; unavailable native execution disabled | Source-proven master adapters and desktop acceptance |
| Work/message/link/navigation/forms | Existing B04/B06/B11 use cases remain separate; stand root refuses unavailable native follow-ups | Native root composition with real receipts/IDs. Late failure must not resend saved content |

B13.01/B13.02 remain **InProgress**: stable supported slice is not whole B13 completion.
Stand-specific faults are optional on StandDocumentSaveRuntimeOptions only; native
composition never consumes that configuration. Full-page cache remains off.

## Executed validation and known failures

All commands run in `C:\docView_migration\docView`. TRX/screenshots/logs are in
TEMP, excluded from Git. Neither full schema/column verification nor baseline
regeneration/DDL was run. SchemaGuard unit tests in the suite operate only on
in-memory synthetic strings; they do not connect to the database.

| Command/selection | Actual result |
| --- | --- |
| Focused dotnet format + verify, all changed C# paths | PASS; no Agent B roots included |
| `dotnet build 'Архив документов.sln' -c Release --no-restore -v:q` | PASS, 0 warnings/errors, final build 11.47s |
| Architecture/MVVM/plan initial focused selection | 21 PASS, 0 SKIP/FAIL |
| CatalogSettingsBoundary + Catalog SQL/read/resolve, DOCVIEW_TEST_SQL=1 | 34 PASS, 0 SKIP/FAIL, 30s |
| SharedFolder/SharedGrant/property pattern/scalar/membership, DOCVIEW_TEST_SQL=1 | 41 PASS, 0 SKIP/FAIL, 5s |
| Existing Application/EForm/shared selection | 50 PASS, 0 SKIP/FAIL, 4s |
| New B13 three test classes, DOCVIEW_TEST_SAVE_STAND=1 | 10 PASS, 0 SKIP/FAIL, 55s |
| `tools/Test-DocViewSave.ps1`, then `-Unc`, then `-Fax` | All three PASS; actual process exit required; screenshots inspected |
| Full DocView.Tests, DOCVIEW_TEST_SQL=1 and DOCVIEW_TEST_SAVE_STAND=1 | **1743 PASS / 11 FAIL / 0 SKIP**, 1754 total, 4m8s |
| BlockedConsoleDoesNotDelayFileOrProducerAndDrainHasDeadline isolated rerun | 1 PASS / 0 SKIP/FAIL, 1s |
| Available full regression, first repeat excluding exactly ten SQL precondition failures | 1742 PASS / 2 FAIL / 0 SKIP, 1744 total; active-file sharing and decoder shutdown investigated |
| StartupLoggingTests + DocumentSessionBudgetTests after corrections | 22 PASS / 0 SKIP/FAIL, 1s |
| Available full regression after corrections, same exact ten exclusions | **1744 PASS / 0 FAIL / 0 SKIP**, 3m42s; actual SQL and B13 stand enabled |
| `tools/Test-DocViewMigrationPlan.ps1` | PASS: 21 areas, 42 scenarios, 80 commands, 11 contexts, 23 StandVerified, 0 ParityVerified |
| DIV fingerprint verification | 133 match |

The full-suite result is not reported as PASS. Ten failures hit existing fixture
preconditions: one existing activity row rather than an empty activity table, or
an already existing current-SID settings row instead of exclusive insert. Affected
cases: three WorkHistorySqlStandTests, three WorkBatchSqlStandTests,
SubstitutionSqlStandTests.ActiveSubstitutionReadsAndWritesCapturedEmployeeButNeverAdministersTheirFolders,
MessageSqlStandTests.RevokedSubstitutionCannotReadCapturedDocumentMessages,
MessageReadSqlStandTests.OptionsReadUsesLegacyDefaultAndDoesNotCreateSettingsOrActivity,
MessageSendSqlStandTests.AnyMissingRecipientRejectsWholeMessageBeforeInsertAndHiddenDocumentCannotSend.
No settings/activity rows were erased to force these tests green. Condition to
close: a separately guarded, baseline-preserving test fixture for a populated
stand, or the explicitly expected clean stand state. Do not weaken production guards.

The eleventh failure was an empty observed file collection immediately after a
one-second logging shutdown deadline under full-suite load; isolated rerun passed.
The test now observes the independent file with a finite deadline while console
output is still blocked, then checks bounded shutdown. Cleanup covers early failures
as well; no production logger policy was changed. The subsequent active-file
sharing failure is resolved with an explicitly shared test reader. Decoder
shutdown rechecks cancellation after taking capacity; its test first observes
the active decoder, and the fake counts actual uncancelled decoding work.

Final executions: focused format/verify for DocumentSessionRegistry.cs,
DocumentSessionBudgetTests.cs and StartupLoggingTests.cs passed, followed by
the final Release build, 22 focused tests and the available full-suite PASS above.
The exact ten exclusions come from the original `agent-a-full.trx` failures,
excluding only non-StartupLoggingTests cases, via AND-joined
`FullyQualifiedName!=<original failed test name>` filters. The final command was:

```powershell
$env:DOCVIEW_TEST_SQL='1'
$env:DOCVIEW_TEST_SAVE_STAND='1'
dotnet test tests/DocView.Tests/DocView.Tests.csproj -c Release --no-build `
  --filter $filter -v:q --blame-hang-timeout 120s --blame-hang-dump-type mini `
  --logger 'trx;LogFileName=agent-a-available-confirmed.trx' `
  --results-directory (Join-Path $env:TEMP 'docview-agent-a-full-regression')
```

Full-suite PASS is **not** claimed: the ten excluded SQL cases retain their
explicit blocking conditions. No test runner concurrency setting was changed.

Resolved earlier remediation failures: erroneous SID predicate on vwНастройки;
obsolete shared-removal/atomic rollback expectations; B13 namespace lifecycle
guards; owned-window nesting/picker phase/accessibility selectors; receipt array
reference comparison in a test. They were corrected and their focused sets repeated.

Acceptance downgrades were propagated rather than hiding stale evidence:
B02.02, B05.03, B05.04, B09.01, B11.01, B12.01, B12.02 are Implemented with current
acceptance pending. Old Evidence is historical; no ParityEvidence was invented.

## Integration boundary and next action

Diff in all seven reserved Agent B roots is **0 files**:
`src/DocView.Domain/DocumentOutput/`, `src/DocView.Application/DocumentOutput/`,
`src/DocView.Infrastructure/DocumentOutput/`, `tests/DocView.Tests/DocumentOutput/`,
`docs/features/document-output-planning/`, `docs/features/document-output-disk/`,
`docs/features/document-output-filesystem/`. Agent B work was not
merged, formatted or otherwise modified. No push occurred during implementation;
the user's final publication permission applies only after completing this handoff.

Main integrator should review the five source-backed restorations and their current
unavailable capabilities, then resolve the explicit SQL fixture preconditions and
compose remaining B13 desktop routes before raising acceptance. Integrate Agent B
only after independent review; this assignment does not implement B14. Unknown
native contracts stay disabled. No automatic schema check or cache re-enable.

## Publication and next-assignment monitoring

The latest user instruction supersedes the original local-only publication rule:
after this assignment is complete, push only `audit/codex-agent-a-remediation`,
without force or other refs. Confirm its GitHub tip matches local HEAD. Then poll
`refs/heads/audit/codex-agent-a-remediation` every five minutes with `git ls-remote`.
No B14/B15 work starts merely because the current assignment ended.

When the remote tip changes, fetch only this branch, inspect its new commit and
assignment, reread AGENTS.md, and update the same clean local branch by
fast-forward or ordinary merge of its own origin branch, retaining both histories.
A dirty worktree must first be preserved; never reset, rebase, overwrite edits
or switch branches to obtain an assignment.
Network failures are not new commits; report and retry the next poll. Do not push
unfinished subsequent assignments or touch another agent's reserved roots.

## Changed files

The following list is relative to branch start f0a80e9; it includes the final
regression/documentation files. Transient GUI/TRX artifacts are absent. The two
coordinator commits separately update AGENTS.md, the remediation prompt and
START-HERE, and add docs/tasks/agent-branch-workflow.md and
docs/tasks/coordination-state.json; the latter is coordinator-owned and is not
edited by Agent A.

- `AGENTS.md`
- `docs/audits/agent-a-remediation-handoff.md`
- `docs/audits/dataaccess-current-disposition.md`
- `docs/audits/div-dataaccess-contracts.csv`
- `docs/audits/div-dataaccess-contracts.md`
- `docs/features/agent-a-b13-validation.md`
- `docs/features/agent-a-contract-restoration.md`
- `docs/features/document-properties-assignment.md`
- `docs/features/document-save-progress.md`
- `docs/features/shared-folders.md`
- `docs/legacy-divergences.md`
- `docs/migration-plan.md`
- `docs/migration-progress.csv`
- `docs/README.md`
- `README.md`
- `src/DocView.Application/DocumentSave/DocumentSaveRemainders.cs`
- `src/DocView.Application/Content/DocumentSessionRegistry.cs`
- `src/DocView.Application/DocumentSave/DocumentSaveRemainders.Persistence.cs`
- `src/DocView.Application/Folders/SharedFolderService.cs`
- `src/DocView.Domain/Work/WorkBatch.cs`
- `src/DocView.Infrastructure/DocumentSave/StandDocumentSaveRuntime.cs`
- `src/DocView.Infrastructure/DocumentSave/StandDocumentSaveRuntimeOptions.cs`
- `src/DocView.Persistence.SqlServer/DocumentProperties/DocumentPropertySql.cs`
- `src/DocView.Persistence.SqlServer/ElectronicForms/SqlElectronicFormCreationReader.cs`
- `src/DocView.Persistence.SqlServer/Folders/SharedFolderSql.cs`
- `src/DocView.Persistence.SqlServer/SqlCatalogStore/SqlCatalogStore.Pins.cs`
- `src/DocView.Persistence.SqlServer/SqlCatalogStore/SqlCatalogStore.Writes.cs`
- `src/DocView.Persistence.SqlServer/SqlSharedFolderStore/SqlSharedFolderStore.cs`
- `src/DocView.Persistence.SqlServer/SqlSharedFolderStore/SqlSharedFolderStore.Memberships.cs`
- `src/DocView.Presentation.Wpf/DocumentSave/DocumentSaveWindow.cs`
- `tests/DocView.Tests/CatalogSettingsBoundaryTests.cs`
- `tests/DocView.Tests/DocumentSaveDispatchBoundaryTests.cs`
- `tests/DocView.Tests/DocumentSessionBudgetTests.cs`
- `tests/DocView.Tests/DocumentSaveOwnershipTests.cs`
- `tests/DocView.Tests/DocumentSaveStandRuntimeTests.cs`
- `tests/DocView.Tests/OriginalScalarReadBoundaryTests.cs`
- `tests/DocView.Tests/SharedFolderSqlStandTests.cs`
- `tests/DocView.Tests/SharedMembershipBoundaryTests.cs`
- `tests/DocView.Tests/StartupLoggingTests.cs`
- `tools/Test-DocViewMigrationPlan.ps1`
- `tools/Test-DocViewSave.ps1`
