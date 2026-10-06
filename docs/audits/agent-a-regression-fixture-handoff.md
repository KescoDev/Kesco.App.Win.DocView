# Agent A — A-R01 SQL fixture correction handoff

Task: `docs/tasks/agent-a-regression-fixture-corrections.md`.
Assignment SHA: `f5614e1dff8af148258d330e097f87a420e931b4`.
Starting HEAD: `d1c3ef40e9af383aeede15a2677dd935cf5f600e`.
Code-validation checkpoint: `9a0d71cf2f9473e6199b6c2ddc7b9093ed3e6e93`
(fixture corrections, preservation tests and design documentation).
The final documentation commit's hash is read with git rev-parse HEAD after commit;
this file does not invent its own hash. Branch: audit/codex-agent-a-remediation.

Current status: **A-R1–A-R4 corrections implemented and verified;
1756 unfiltered cases and 23-case post-full repeat passed, native exit 0**.
Coordinator acceptance/re-review is pending, not replaced by self-report.
Do not count the previous remediation handoff as completion of this correction.
The old 1743/11 and filtered 1744/0 results remain historical, unchanged.

## Review findings and repairs

| Item | Exact original failure | Repair and evidence |
| --- | --- | --- |
| A-R1 | Six WorkBatch/WorkHistory cases fail Create's global activity COUNT=0 guard (actual 1), before per-run setup | Keep real SqlDatabaseExecutor independent transactions/commits. Test-only protection captures the current actor's activity row/range under lock and restores its exact datetime before that same transaction commits; non-read copy/move does not take this added lock. Exact six-table baseline and original tree compared after owned cleanup. |
| A-R2 | Substitution Active and Message Revoked tests reject unrelated activity in SeedMessage | Remove only activity-empty check; original grants/revocation/savepoint/authorization procedures remain. Scope rollback followed by exact baseline comparison; bounded open/begin/rollback and cleanup on partial failures. |
| A-R3 | OptionsRead returns 5000 correctly but current settings COUNT expected 0, actual 1; activity-zero assertion is also invalid for populated stand | Assert captured actual option with unchanged full payload, then transaction-local absent/default 5000 and explicit 777. Every read must preserve its before-state; disposal returns the complete original settings/activity payload. |
| A-R4 | Missing/hidden preparation checks succeed; explicit fixture INSERT collides with existing current-SID settings key | Compare exact message/recipient/queue/preferences/activity/work state before/after rejection and lookup. Prepare absent/default true and explicit false only in rollback-owned scope. No product SQL change. |

Design and limitations: [validation](../features/agent-a-regression-fixture-validation.md).
All settings fields (25 with SID), activity keys/datetime, message fields/body,
recipient keys/parent/read time, queue processing fields, work keys/audit/read fields
are included in ordered bounded in-memory snapshot digests. Payloads are not logged
or stored in Git; no generic dump/restore. Limits: 3 settings/activity rows,
2000 message/recipient/queue/work rows. Original Developer/localhost/operator SID,
marker/registration/140-document guards remain. Per-run documents/messages/folder
are removed only with their captured ID or exact GUID-marker/number/owner proof.
Observation reconciles forgotten returned IDs without repeating creation.
Preservation refers to existing row keys and values. SQL Server identity
allocations can advance during rolled-back inserts; no identity reseed/DBCC or
schema reset is used to hide those normal allocation gaps.

## Preservation and test interpretation

- Actual production-commit: WorkBatch/History use real executor-owned transactions,
  including concurrent membership commands and rereads from separate connections.
  Only unrelated activity time is restored inside the same transaction; this is
  not evidence of an externally committed activity timestamp or an ambient rollback
  substitution for the tested Work/Message commits.
- Rollback-only: Substitution and message fixtures own one connection/transaction;
  grant/revocation/mark/send procedures and triggers really execute but their data
  effects roll back. Baseline comparison occurs after disposing the connection.
- Failure/cancellation/timeout: real post-read RAISERROR, caller cancellation and
  SQL timeout leave all six payloads exactly equal to their pre-action snapshot.
- Refusal: fault injection deletes the locked owned activity row within the real
  transaction; protection refuses a missing row and executor rollback preserves
  activity, work and messages. This simulates ownership loss, not an external
  concurrent client. The row/range lock prevents external replacement during the
  restoration window; unrelated changes are never overwritten from an old global
  snapshot. A baseline mismatch fails instead of restoring foreign data.
- Partial setup: error and cancellation after the first document creation restore
  exact baseline/tree. Forgetting returned IDs tests observation-only cleanup;
  it does not claim an actual dropped fixture-creation network response.
- Pure: SHA256 comparison only; no new pure substitute is used to claim SQL cases
  passed. All ten formerly excluded cases execute on the populated guarded stand.

## Traceability of all ten original cases

Full names below are under `DocView.Tests.`. Each is PASS in focused selection,
final unfiltered TRX and the post-full affected repeat; final full trace check
finds all ten names present and all ten passed, not excluded.

| Class | Case |
| --- | --- |
| WorkBatchSqlStandTests | MixedCopyMoveDuplicateConcurrencyAndForeignBatchAreAtomic |
| WorkBatchSqlStandTests | FailureCancellationAndTimeoutAfterWriteRollbackWholeBatch |
| WorkBatchSqlStandTests | EndWorkKeepThenReadUsesExistingProceduresAndPreservesUnrelatedRecipients |
| WorkHistorySqlStandTests | EndWorkUndoAllPlacementsRedoWholeActionPreservesMessageRead |
| WorkHistorySqlStandTests | MixedReplayAndPostWriteFailurePreserveExistingMembershipAndStack |
| WorkHistorySqlStandTests | WholeRemovalRestoresAllDocumentsAndPostWriteFailureRollsBackEveryPair |
| SubstitutionSqlStandTests | ActiveSubstitutionReadsAndWritesCapturedEmployeeButNeverAdministersTheirFolders |
| MessageSqlStandTests | RevokedSubstitutionCannotReadCapturedDocumentMessages |
| MessageReadSqlStandTests | OptionsReadUsesLegacyDefaultAndDoesNotCreateSettingsOrActivity |
| MessageSendSqlStandTests | AnyMissingRecipientRejectsWholeMessageBeforeInsertAndHiddenDocumentCannotSend |

Two additional WorkBatch cases prove partial-setup/forgotten-ID cleanup and
post-read failure/cancellation/timeout/ownership refusal. Actual discovered and
executed suite count grew from 1754 to **1756**; no cases were removed or skipped.

## Commands and actual results

Working directory: C:\docView_migration\docView. TRX and supervisor stdout/stderr
remain in TEMP/docview-agent-a-fixture-regression, outside Git.

| Execution | Actual result |
| --- | --- |
| Focused dotnet format, then verify for seven changed C# files | PASS |
| Release solution build --no-restore | PASS, 0 warnings/errors, 4.54s |
| Six affected classes, DOCVIEW_TEST_SQL=1 | 23 PASS / 0 FAIL / 0 SKIP, 5s |
| First unfiltered full suite with both stand opt-ins | 1756 PASS / 0 FAIL / 0 SKIP, 3m58s; wrapper shell exit 0, child ExitCode property was not retained |
| Same affected selection after full run, without stand reset | 23 PASS / 0 FAIL / 0 SKIP, 6s; command exit 0 |
| Final unfiltered repeat with explicit native process-handle ownership | **1756 discovered/executed/PASS / 0 FAIL / 0 SKIP**, 3m33s; captured native runner exit **0** |
| Affected repeat after final confirmed full, same stand/no reset | **23 PASS / 0 FAIL / 0 SKIP**, 6s; command exit **0** |
| Migration-plan and ownership checks | PASS: 21 areas/42 scenarios/80 commands/11 contexts; 23 StandVerified/0 ParityVerified; zero production/coordinator/Agent B changes |

Focused filter is the OR of all six full class names (WorkBatchSqlStandTests,
WorkHistorySqlStandTests, SubstitutionSqlStandTests, MessageSqlStandTests,
MessageReadSqlStandTests, MessageSendSqlStandTests), never exclusions of failed cases.
It uses --blame-hang-timeout 90s, --blame-hang-dump-type mini and
agent-a-fixtures-focused-final.trx.

The required full command, with **no --filter**, is:

```powershell
$env:DOCVIEW_TEST_SQL='1'
$env:DOCVIEW_TEST_SAVE_STAND='1'
dotnet test tests/DocView.Tests/DocView.Tests.csproj -c Release --no-build -v:q `
  --blame-hang-timeout 120s --blame-hang-dump-type mini `
  --logger 'trx;LogFileName=agent-a-unfiltered-final.trx' `
  --results-directory (Join-Path $env:TEMP 'docview-agent-a-fixture-regression')
```

An independent hidden process supervisor owns that dotnet PID/start time,
checks completion every second and limits the run to 15 minutes. On deadline it
kills only the verified owned process tree. The initial Start-Process wrapper did
not retain its child ExitCode property; its TRX completed successfully and its
outer shell exited 0, but native exit is not inferred from that. The final repeat
uses System.Diagnostics.Process with cached Handle, asynchronous stdout/stderr
draining and explicit ExitCode capture. No production/test code changed for this
supervisor correction. The final command changes only the TRX filename to
agent-a-unfiltered-confirmed.trx; still no filter. Native ExitCode was captured as
**0**, the supervisor finished normally, and no process-tree termination was needed.
The final affected-repeat TRX is agent-a-fixtures-after-confirmed-full.trx.

The post-full affected command (exit 0) was:

```powershell
$env:DOCVIEW_TEST_SQL='1'
dotnet test tests/DocView.Tests/DocView.Tests.csproj -c Release --no-build `
  --filter 'FullyQualifiedName~WorkBatchSqlStandTests|FullyQualifiedName~WorkHistorySqlStandTests|FullyQualifiedName~SubstitutionSqlStandTests|FullyQualifiedName~MessageSqlStandTests|FullyQualifiedName~MessageReadSqlStandTests|FullyQualifiedName~MessageSendSqlStandTests' `
  -v:q --blame-hang-timeout 90s --blame-hang-dump-type mini `
  --logger 'trx;LogFileName=agent-a-fixtures-after-confirmed-full.trx' `
  --results-directory (Join-Path $env:TEMP 'docview-agent-a-fixture-regression')
```

No A-R1–A-R4 fixture failure remains in these executions. Exact before/after
payload comparisons and cleanup assertions passed across all six affected classes
and each new injected failure/cancellation/timeout/ownership-loss case. Existing
settings/activity rows remain; no global table cleanup or baseline reinitialization
was necessary. Every source-level business assertion was retained, with formerly
empty-table assertions replaced by stronger exact before/after equality.

Initial helper debugging failures are retained in TEMP: empty typed XML needed
zero-row cardinality handling; RowCount alias required identifier quoting. Both
failed before fixture mutation and were corrected; 22 then 23 focused cases passed.

## Changed files and retained gates

- tests/DocView.Tests/WorkBatchSqlStandTests.cs
- tests/DocView.Tests/WorkHistorySqlStandTests.cs
- tests/DocView.Tests/SubstitutionSqlStandTests.cs
- tests/DocView.Tests/MessageReadSqlStandTests.cs
- tests/DocView.Tests/MessageSendSqlStandTests.cs
- tests/DocView.Tests/SqlStand/SqlFixtureSnapshot.cs
- tests/DocView.Tests/SqlStand/ActivityPreservingExecutor.cs
- docs/features/agent-a-regression-fixture-validation.md
- docs/test-stand-data.md
- docs/audits/agent-a-regression-fixture-handoff.md

MessageSqlStandTests consumes the repaired shared fixture; its source did not
need mutation. No production src, project/solution/runner/build configuration,
seed, schemas, AGENTS, task files or coordinator state changes. No schema/column
verification, DDL, grants, stand reset or permanent preference/activity deletion.
No new opt-out, exclusion filter, skip or expected failure.

Seven Agent B roots retain **0 changes**, confirmed by exact diff against starting HEAD.
No GUI expansion/rerun is required for these test-only changes. Native
DIV-063/080/121/122/123, production SQL2008R2, external selectors, uncomposed B13
desktop routes and full native save parity retain their existing gates. Migration
statuses are not promoted by suite counts. After final publication the coordinator
must review this new handoff before assigning further functional work.
