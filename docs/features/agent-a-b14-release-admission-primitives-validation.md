# B14-IG2 — release admission validation

Date: 06.10.2026. Branch: `audit/codex-agent-a-remediation`.
Task: [coordinator assignment](../tasks/agent-a-b14-release-admission-primitives.md).
Contract: [created before code edits](agent-a-b14-release-admission-primitives-assignment.md).
Handoff: [scope, provenance and remaining gates](../audits/agent-a-b14-release-admission-primitives-handoff.md).

Assignment SHA `6a10c6e4f1283c7f882807fcdab7996b52cfbf5d`.
Starting SHA `39a7770b43dedf6590a831acd3b094f4eaa0b55b`.
Implementation/tests SHA `392d95e60847456836c2cd42aeeb7c938b46b87c`.
Accepted source evidence: [B14-IG1](agent-a-b14-release-gate-evidence-validation.md)
at completion `890fe34e2e4b423ef53bfb0cc3055a6d6c2a1db1`.

Completion evidence commit before coordinator merge:
`6b3df15e4d54396626bbd56b508c540420f67060`.
Before publication, own origin had received coordinator-only
`c1e4cb93954f9aa0bdfd2128ecf65e416e85eec2`; it reserves the independent browser
evaluation roots for B, explicitly without changing A's task. Its START-HERE/state
updates were read and obtained via ordinary own-origin merge
`a3c59fa0e9a499d97244fca1f6f5c274999838a8`. No B work was imported. No source,
tests, dependencies or stand behavior changed, so the completed build/full
regression still applies. Relative to this coordinator origin commit, executor
changes remain exactly the12-file whitelist; the broader starting-SHA range also
contains those two **inherited coordinator metadata files**, not executor edits.

## Implemented boundary

Six new production files and three new test files, in existing projects. No UI,
startup registration, output workflow, mark, source/version owner, B-shaped DTO,
item registry, retry or compensation. Application types do not depend on concrete
database/platform/output/imaging types; providers use existing DataAccess executors.
The existing Application → Imaging.Contracts reference is unchanged and is not
used by this subsystem. No package/project/config/executor/B11/B13 change.
The additional B browser evaluation roots also remain untouched.

Rights are an uncached independent mask, not a capability or substitute for later
server authorization. Reason factories establish shape, not unforgeable proof of
SQL execution; only the trusted provider/composition produces production values.
An audit receipt confirms only that audit, never marked bytes or file publication.

## Actual checks and all red runs

All commands ran from `C:\docView_migration\docView`. SQL/save opt-ins use existing
`DOCVIEW_TEST_SQL=1` and `DOCVIEW_TEST_SAVE_STAND=1`. No reset/reseed, exclusions,
existing-test edits, rights preparation, full schema check or column build hook.

| Run | Actual outcome |
| --- | --- |
| Initial production-only Release solution build | Exit0; zero warnings/errors; 23.91s |
| Release solution build after initial tests | Exit0; zero warnings/errors; 5.62s |
| Focused1, initial new tests + architecture/MVVM, SQL/save opt-ins | Exit1; 113 total, 102 PASS, 11 FAIL, 0 skipped |
| Fix and expand tests; focused format; Release solution build | Exit0; zero warnings/errors; 4.14s |
| Focused2, same filter with four added lifetime/deadline cases | Exit0; 117 PASS, 0 FAIL, 0 skipped; TRX test duration1s |
| Focused format and verify, exact nine new C# files | Exit0; no remaining changes |
| Full unfiltered1, SQL/save opt-ins | Native exit1, NormalExit; 1917 executed, 1915 PASS, 2 FAIL, 0 skipped; supervisor308.22s |
| The two existing full1 failures rerun in isolation, unchanged | Exit0; 2 PASS, 0 FAIL, 0 skipped; TRX test duration53s |
| Full unfiltered2, same SQL/save opt-ins, no code changes | Native exit0, NormalExit; 1917 executed, 1917 PASS, 0 FAIL, 0 skipped; supervisor313.73s |
| Migration plan consistency | Exit0; 21 areas, 21 detailed assignments, 42 scenarios, 80 commands, 11 contexts; 23 StandVerified, 0 ParityVerified |
| Whitelist / whitespace / own-document links | PASS; exact12 files, zero forbidden changes; 3 own docs, 11 local links; staged whitespace rechecked before commit |

Focused1 failures all came from the **new test helper**, which passed a null Dapper
binding identity into `IDynamicParameters.AddParameters`. The resulting
NullReferenceException affected 8 mask-parameter cases and 3 reason/audit parameter
cases. No production path failed. The helper now constructs Dapper's internal
identity in isolation using reflection, then verifies actual native SqlParameter
binding (types/sizes/values) without connection open. It does not reflect or alter
production state. Single-null-row cases were also made explicit, and four tests
were added for joining delayed cleanup and preserving effect certainty/identity
when the owner's deadline expires. The 11 red results remain recorded; they are
not hidden by filtering final full regression.

Full1's two failures were unchanged `DocumentSaveStandRuntimeTests` methods:
`ActualWorkerNewPrintedReplacementAndRestartRecoveryPreserveSourceAndProvenance`
and `DesktopPartialPersonsPrefixSurvivesRestartCancelStaleAndRevokedCompletion`.
Both failed while opening their private save runtime, at
`StandSaveCatalogRepository.ReadAsync:66`, which maps **TimeoutException** to
`DocumentSaveIssue.TimedOut`. Their durations were32.89s and10.02s; all96 new
release cases passed. Both existing methods then passed in isolation (53s total)
without edits. Transient worker contention is a possible explanation, not a
proven cause or an implemented fix. Their timeouts/fixtures/source remain unchanged.
Full2 repeats the entire unfiltered suite, not a replacement by those two methods.
Full2 completed without any further code/test changes: all1917 cases passed with
native exit0 and zero skipped. This verifies this slice's final regression, but
does not establish a fix or root cause for the two existing full1 timeouts.

Actual focused command:

```powershell
dotnet test tests/DocView.Tests/DocView.Tests.csproj -c Release --no-build -v:q `
  --filter 'FullyQualifiedName~DocumentRelease|FullyQualifiedName~ArchitectureTests|FullyQualifiedName~MvvmTests' `
  --blame-hang-timeout 120s --blame-hang-dump-type mini `
  --logger 'trx;LogFileName=focused-2.trx' --results-directory $releaseResults
```

Format/verify used `dotnet format 'Архив документов.sln' --no-restore --include`
with the exact six production and three test paths; verification added
`--verify-no-changes`. Release command:
`dotnet build 'Архив документов.sln' -c Release --no-restore -v:q`.
Plan check: `& tools/Test-DocViewMigrationPlan.ps1`; it is read-only documentation
consistency, not database schema verification or parity evidence.

Full supervisor command (each run uses its own `N` artifact suffix):

```powershell
dotnet test tests/DocView.Tests/DocView.Tests.csproj -c Release --no-build -v:q `
  --blame-hang-timeout 120s --blame-hang-dump-type mini `
  --logger 'trx;LogFileName=release-unfiltered-N.trx' --results-directory $releaseResults
```

The TEMP PowerShell supervisor owns the actual dotnet process handle/PID/UTC start
ticks, drains stdout/stderr asynchronously, reports heartbeat30s, waits for native
exit, and records TRX counters plus **actual NativeExitCode** and elapsed wall time
in `release-unfiltered-N-supervisor.json`. Overall deadline900s; only its verified
PID/tree may be terminated, and forced cleanup is never PASS. Existing120s vstest
hang guard is additional. No filter/exclusion/reset/reseed in either full command.
Transient evidence: `%TEMP%\docview-b14-ig2\focused-1.trx`, `focused-2.trx`,
`existing-failures-isolated.trx`, `release-unfiltered-N.trx`, stdout/stderr and
supervisor JSON/scripts. None is committed.

Actual final supervisor identity: PID13844, UTC start ticks639268690704139658,
NormalExit, NativeExitCode0, Total/Executed/Passed1917, Failed/NotExecuted0,
elapsed313.73s. No forced termination in either full run. Artifact SHA256 values:

| Local transient artifact | SHA256 |
| --- | --- |
| release-unfiltered-1-supervisor.json | BC9B9F668C15D1252AEBAE74276A6250BAACF9F95F1DA27386624F9E494A931B |
| release-unfiltered-2-supervisor.json | 4F05F0634FB716F00BC40442D3667C9040B0328D6E170AA57483F36F5719DBE5 |
| release-unfiltered-2.trx | B6DC3ADB1990393E24C56CFACC96FDFA76388F073177F579BE0C431E938709F3 |

## Coverage that actually executed

Focused2 comprises 96 new cases plus 21 existing architecture/MVVM cases:

| Test class | Cases | Protected behavior |
| --- | --- | --- |
| DocumentReleaseContractsTests | 37 | Masks0..7 independent bits; factory states/bounds; separate raw/projection; reason-before-audit; invalid/broken/retargeted ports; fresh reads; caller cancellation; joined native work/cleanup; owner deadlines; post-entry Unknown/no replay; late acknowledged identity; safe structured logs and logger failure isolation; platform/output-neutral public surface |
| DocumentReleasePersistenceTests | 57 | Exact nullable rights SQL/parameter; strict scalar types/cardinality; exact ordered SQL reason functions, trimmed Unicode parameter and separate raw capture; no raw fallback/truncation; exact five write targets and native parameter bounds; actual integral positive identity; malformed/missing/duplicate receipt Unknown; pre-cancel/ambient rejection; sanitized DB categories/CommitOutcomeUnknown; started-write OCE; no automatic repeat/readback/transaction; late write acknowledgement versus invalidated read |
| DocumentReleaseSqlStandTests | 2 | Actual guarded SQL2022 rights function and reason-function mapping, read-only |
| ArchitectureTests | 4 | Existing dependency direction and neutral-layer framework guards, unchanged |
| MvvmTests | 17 | Existing portable commands/state/cancellation contracts, unchanged |

All fixtures in new unit tests are private synthetic strings/IDs, not real source
facts, production stand preparation or a substitute output registry. Timing tests
wait on propagated cancellation; the cleanup test uses an explicit completion
gate to prove the owner does not abandon a started dependency task.

## Executed SQL stand evidence

Both new SQL tests use the unchanged `FolderCreateSqlStandTests.Guard`: synthetic
current SID/Login/note, Developer edition, no mailing registration, exactly140
synthetic documents and no non-synthetic description. Guard is repeated after
each probe. Archive fixture ID remains local and is not printed or logged.

Fresh explicit unsaved NULL and two archive observations returned actual mask4:
Email false, Download false, Print true. The provider retains Int32 shape and
does not infer Download from Print. An innocuous synthetic Unicode reason ran
actual replace-then-split functions through the provider/finite owner; raw capture
was preserved separately, projection was nonblank and within300 UTF16 units and
equal to the independently executed exact function expression. Boolean assertions
do not print reason contents. No rights were granted, no `logSaveDisk` INSERT was
attempted and no trigger/default/schema/fixture was changed by these new probes.

## Server-visible before/after mapping

| Original pattern | New production primitive | Client write targets | Change / validation |
| --- | --- | --- | --- |
| One scalar `dbo.fn_ПраваНаОтправкуДокументаИзАрхива` with nullable document | Same function and one Int32/DBNull parameter; mapping alias only | None | Zero new server objects/columns/patterns; native guarded read PASS |
| Separate `Инвентаризация.dbo.fn_ReplaceKeySymbols` then `fn_SplitWords` read | Same nested expression, one trimmed Unicode parameter | None | Zero new server objects/columns/patterns; native guarded read PASS |
| Single autocommit INSERT `logSaveDisk`; actual SCOPE_IDENTITY | Same single INSERT and identity query via existing non-atomic executor | Exactly КодДокумента, КодИзображенияДокумента, СетевоеИмяКомпьютера, Путь, ПричинаСохранения | Static legacy mapping and captured-command tests PASS; positive native write BLOCKED |

Directory, machine and already projected reason are captured verbatim within
existing50/500/300 bounds. Employee/time remain server-owned: absent from SQL,
parameters and readback. No rights SELECT inside writer, join/batch/upsert/new
procedure, outer transaction, replay, audit readback or UPDATE/DELETE compensation.
Test-only synthetic guard/reference queries are not new production access patterns.

## Evidence categories and remaining gates

- **Verified:** build/format; new contract/provider/owner tests; unchanged architecture
  and MVVM guards; guarded native read mapping; exact captured SQL/parameters;
  final full unfiltered1917-case regression, SQL/save opt-ins, actual native exit0.
- **Inferred from pinned source/offline snapshot:** existing server defaults/trigger,
  field bounds and SQL2008R2-compatible syntax. Syntax is not driver/runtime parity.
- **Simulated:** positive audit, DB faults/dispatch stage, anomalous rows, logger
  failure and cancellation/deadline cleanup using private fakes. No simulated
  positive receipt is presented as a native server audit or production output.
- **Blocked/unexecuted:** positive native archive audit/current-employee/time/trigger
  validation (stand mask4 denies Download); SQL2008R2 driver/server execution;
  source/version identity owners; native mark/fidelity; B adapter/activation;
  destination publication; UI/startup/GUI and production integrations.

No GUI is added or required by this provider-only assignment. GUI status is N/A,
not a PASS. Full B14/production parity is not claimed. DIV/progress/plan remain
unchanged; this implementation follows already accepted DIV-134–136.
