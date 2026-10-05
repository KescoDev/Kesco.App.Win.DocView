# Agent B — B14.03-C1 correction completion

06.10.2026. **COMPLETE corrections; awaiting coordinator repeat review.**
B-R1/B-R2 repaired with executed regressions. Это не принятие полного B14.03
координатором, не новый функциональный этап и не production parity.
Original `handoff.md` сохранён как история completion95464ff, не подменён этим отчётом.

Task: [`docs/tasks/agent-b-b14-03-lifetime-timeout-corrections.md`](../../tasks/agent-b-b14-03-lifetime-timeout-corrections.md).
Assignment SHA: `6959801e1741afd998ae7d5ef98c1eaa3c6b547c`.
Actual starting HEAD: `8df57bbebd7dcbc64e0f3409b7a03975e9daea13`.
Checked source completion: `95464ffb300c64f56ecb0b114344b0977d48da1c`.
Local branch `audit/agent-b-b14-output`; only remote target
`audit/codex-agent-b-b14-output`. State/START-HERE/task/review файлы coordinator-owned,
не менялись. Полученные updates собственной ветки fast-forward, чужой код не импортирован.

## Commit / validation / completion identities

| SHA | Что проверено и передано |
| --- | --- |
| `e819d769ce56feecde190ca5e66d15dae2fef434` | Source fixes B-R1/B-R2, narrow observer/deadline seams, pre-code construction/provenance contract |
| `9b82d2ac81cd6066b6d9abc57e16059c8813d126` | Code-validation state: new regressions, actual results, integration notes |
| Commit adding correction-handoff.md | Final completion/handoff; source тот же, только этот новый документ |

Exact final completion SHA — hash commit, добавившего этот файл. Self-containing
literal hash не выдуман; получить и проверить опубликованный remote можно так:

```powershell
git log -1 --format='%H' -- docs/features/document-output-filesystem/correction-handoff.md
git rev-parse HEAD
git ls-remote --heads origin refs/heads/audit/codex-agent-b-b14-output
```

Exact published SHA сопровождает сообщение об окончании. Push ordinary только
HEAD в свою ветку после completion, no force/tags/чужая ветка/main/history rewrite.

## B-R1 — validation before workers: repaired

Source cause95464ff: `executor = new()` field initializer запускал два pumps до
limits.Validate; constructor exception лишал caller возможности Dispose/channel close.
Now executor field без initializer; все limits и opt-in test option validation
проходят до последнего constructor statement `executor = new(testOptions)`.
Нет finalizer/GC cleanup/fire-and-forget disposal. Observer exceptions изолированы,
не превращают constructor/pump в дополнительный fault.

Direct proof: `RepeatedRejectedConstructionCreatesNoOwnedPumpsAndValidDisposeDrainsBoth`
исполняет 5 cases ×16 invalid constructions (80 отказов); invalid budgets/zero/
negative/infinite/>2min deadline дают **0 events и 0 созданных pump tasks**.
Created callback наблюдает actual Task.Run return синхронно, не расписание GC или
ThreadPool heuristics. Затем valid instance показывает Created/Started ровно
worker0/1; awaited Dispose наблюдает оба Drained, повторный Dispose ничего не добавляет.
`ThrowingTechnicalObserverCannotRefuseConstructionOrOrphanAPump` также PASS:
callbacks бросают после записи каждого event, all6 events и успешный disposal сохранены.

Technical seam: `LocalDiskOutputTestOptions(JobTimeout?, WorkerObserver?)`,
LocalDiskOutputWorkerObservation/State. Instance-scoped, без public mutable global
counters/reflection/paths/content. Observer nonblocking/no I/O; callbacks Created/Started
могут interleave, chronological ordering не контракт. Dispose await actual pumps.

## B-R2 — internal deadline provenance: repaired

Source cause95464ff: PublishCore ловил linked-job OCE и возвращал Cancelled даже
при live outer token. Executor видел successful result; existing workflow превращал
ложный Cancelled в ProtocolViolation и запрещал второй item.
Now outer token явно передаётся в PublishCore отдельно от linked job token.
До confirmed commit job cancelled + outer live → Failed/TimedOut. Unhandled OCE
до core/gate по-прежнему классифицируется executor. Protocol validation, outcome
factories и Domain/Application поведение не менялись.

| Actual origin | Result / evidence |
| --- | --- |
| Default executor2min, workflow5min, caller live | Real first CopyChunk ждёт свой job token; elapsed **120,011.126ms**, first Failed/TimedOut, no first final/source unchanged, cleanupReleased; second item **реально Published**, reopened full SHA256 correct; WorkflowIssueNone, ownerReady, holdsReleased2, transient counters0 |
| Explicit short seam1s, тот же CTS/mapping path | **1,019.009ms**, те же first/second effects; not fake timeout |
| Caller cancel before commit | Cancelled/Cancelled, no final, cleanupReleased, ownerReady |
| Owner Close during copy | Cancelled/Cancelled, Close drains actual batch, ownerClosed, counters clean |
| Job deadline expires after confirmed rename | Published survives; reopened bytes/hash correct, caller live, cleanupReleased |
| Neither token cancelled, hook emits unrelated OCE | Existing workflow still Failed/ProtocolViolation; next NotAttempted, source release/no output |
| Genuine Unknown commit | Existing move/no-move reconciliation tests PASS; quarantine/identity evidence/no replay сохранены |
| Workflow deadline150ms | Existing `CopyAndCommitCancellationHaveKnownEffectsAndIndependentCleanup` timeout case сохранён и PASS; он не заменяет default internal deadline test |

Production default remains2min, pumps2/admission8 и budgets неизменны.
Short deadline only explicit testOptions 1ms..2min, validated before pumps,
same production executor/cancellation path. Source-compatible existing constructor
calls; optional test argument добавлен только в Infrastructure. Copy loop/buffers
и native commit/identity reconciliation не изменялись.

## Reproduction и executed checks

Source reproduction reviewed faults до repair документирован в assignment/review.
Для runtime red evidence после реализации tests **временно** reintroduced оба
control-flow defects в своих source files, сохранив new observer seam. Targeted
5 invalid-construction rows + short timeout test → **6 executed, 6 expected FAIL,
0 PASS/SKIP, native exit1**. Это controlled mutation, не утверждение исполнения
неизменённого historical binary95464ff. Constructor mutant intentionally had
unowned suspended pumps до завершения отдельного testhost, не OS threads/native
writes. Short timeout mutant вернул false protocol fault. Process завершился;
source restored in finally; mutants не committились.

После восстановления исправлений:

```powershell
dotnet build src/DocView.Domain/DocView.Domain.csproj -c Release --no-restore -v:q
dotnet build src/DocView.Application/DocView.Application.csproj -c Release --no-restore -v:q
dotnet build src/DocView.Infrastructure/DocView.Infrastructure.csproj -c Release --no-restore -v:q
dotnet build 'Архив документов.sln' -c Release --no-restore -m:1 -v:q
dotnet test tests/DocView.Tests/DocView.Tests.csproj -c Release --no-build --no-restore --filter 'FullyQualifiedName~DocView.Tests.DocumentOutput&Category!=Performance' -v:q --logger 'console;verbosity=detailed' -- RunConfiguration.TestSessionTimeout=240000 RunConfiguration.TreatNoTestsAsError=true
dotnet test tests/DocView.Tests/DocView.Tests.csproj -c Release --no-build --no-restore --filter 'FullyQualifiedName~ArchitectureTests|FullyQualifiedName~MvvmTests|FullyQualifiedName~DocumentEditingStateTests|FullyQualifiedName~DocumentEditingSessionTests|FullyQualifiedName~EditorDisplayGeometryTests' -v:q -- RunConfiguration.TestSessionTimeout=90000 RunConfiguration.TreatNoTestsAsError=true
git diff --check
```

Focused format+verify только четыре modified Infrastructure .cs и новый test .cs:
PASS. Four Release builds: каждый exit0/0 warnings/errors. New/current quick suite
**144 discovered/executed/PASS, 0 FAIL/SKIP, exit0** (132 old+12 new), total2.3370min.
Required existing regression filter: **63 discovered/executed/PASS, 0 FAIL/SKIP, exit0**.

Independent [VSTest session supervisor](https://learn.microsoft.com/en-us/visualstudio/test/configure-unit-tests-by-using-a-dot-runsettings-file)
4min для quick /90s existing; zero tests error. Default test inner supervisor3min,
hook wait10s, failure cleanup cancels/await actual batch up to30s; fast cases finite
10/20/30s. Без dedicated process-killing wrapper. Actual testhost native exit0.
Все native filesystem files synthetic/private roots, source/final hashes проверены;
raw paths/bytes/logs/fixtures не коммитились.

Performance1GiB **не повторялся**: copy loop/buffers не менялись, old measurements
historical. Existing actual NTFS collision/junction/readonly cleanup/identity tests
повторно PASS; cancellation/deadline/observer controlled hooks обозначены отдельно.
Full mapping и exact test names: [validation C1 section](validation.md#b1403-c1-correction-evidence--06102026).
Windows/.NET runtime executed Agent B; coordinator independent source review
не выдаётся за независимый повтор этих runtime tests.

## Exact changed files / whitelist

Diff **actual starting8df57bb → final HEAD: 9 files**, все в narrow correction list:

- src/DocView.Infrastructure/DocumentOutput/LocalDiskOutputPublisher.cs
- src/DocView.Infrastructure/DocumentOutput/LocalDiskOutputPublisher.Publication.cs
- src/DocView.Infrastructure/DocumentOutput/BoundedDiskOutputExecutor.cs
- src/DocView.Infrastructure/DocumentOutput/LocalDiskOutputContracts.cs
- tests/DocView.Tests/DocumentOutput/LifetimeTimeoutCorrectionTests.cs
- docs/features/document-output-filesystem/implementation-assignment.md
- docs/features/document-output-filesystem/integration-guide.md
- docs/features/document-output-filesystem/validation.md
- docs/features/document-output-filesystem/correction-handoff.md

```powershell
git status --short --branch
git diff --check
git diff --check 8df57bbebd7dcbc64e0f3409b7a03975e9daea13...HEAD
git diff --name-only 8df57bbebd7dcbc64e0f3409b7a03975e9daea13...HEAD
```

0 файлов А/coordinator/Application/Domain/projects/packages/tools/SQL/UI/startup.
Original handoff/performance/shared DIV/реестры не изменены. No schema/column
checks/hooks, SQL/GUI/production/UNC tests. Пределы production pin B12/B13,
LogDownload-before-mark/exact server targets/local no-audit, real rights/native
TIFF-PDF fidelity, GUI, UNC/cloud/crash/hostile namespace/long-path gates сохранены.
После публикации ожидаем повторное review/новое задание в своей ветке;
B15/B16/new functional stage самостоятельно не начинаем.
