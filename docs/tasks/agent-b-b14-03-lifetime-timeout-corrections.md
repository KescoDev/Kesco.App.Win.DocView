# Agent B — B14.03-C1: исправления lifetime и timeout

Дата: 06.10.2026. Ветка: audit/codex-agent-b-b14-output.
**Correction-only** по [review](../audits/agent-b-b14-03-review-2026-10-06.md)
completion 95464ffb300c64f56ecb0b114344b0977d48da1c. Новый этап не назначен. Объём — ровно найденные проблемы,
без требования заполнить 6–8 часов. B14.03 ещё не принят.

## 0. Контекст

Получи updates только своей origin branch обычным fast-forward/merge, сохрани
локальную работу. Прочитай AGENTS, branch workflow, START-HERE/state, review,
B14.03 task и current filesystem handoff/validation/implementation contract.
Запиши actual starting SHA, assignment SHA и checked source SHA 95464ffb300c64f56ecb0b114344b0977d48da1c.
Не менять coordinator state/tasks/prompts. Original B14.03 handoff оставить
историческим; новый correction handoff создаётся отдельно.

Предыдущие R1/R2 workflow hardening сохраняются. Новый R1/R2 ниже называется
**B-R1/B-R2**, чтобы не спутать review findings.

## 1. Whitelist

Минимально необходимые изменения только в:

- src/DocView.Infrastructure/DocumentOutput/LocalDiskOutputPublisher.cs;
- src/DocView.Infrastructure/DocumentOutput/LocalDiskOutputPublisher.Publication.cs;
- src/DocView.Infrastructure/DocumentOutput/BoundedDiskOutputExecutor.cs;
- src/DocView.Infrastructure/DocumentOutput/LocalDiskOutputContracts.cs — только
  narrow lifetime/deadline test observation, если без неё нельзя доказать repair;
- tests/DocView.Tests/DocumentOutput/LocalDiskOutputTests.Ownership.cs;
- tests/DocView.Tests/DocumentOutput/LocalDiskOutputTests.cs;
- новый LifetimeTimeoutCorrectionTests.cs в том же test root при необходимости;
- docs/features/document-output-filesystem/implementation-assignment.md,
  validation.md, integration-guide.md — только эти corrections/actual evidence;
- docs/features/document-output-filesystem/correction-handoff.md.

Application/Domain behavior, receipt factories и protocol validation read-only:
не убрать проверку ложного Cancelled, чтобы скрыть executor bug. Если repair
действительно требует изменения этих API — сначала exact blocker/source proof,
не расширять scope самостоятельно. Никаких других roots, projects/packages,
startup, UI, SQL, B12/B13/Imaging, общих реестров/DIV/tools/AGENTS/coordinator files.
Ownership прежний: А продолжает B13 desktop recovery/stand completion;
его код и current branch импортировать не нужно.

## 2. B-R1 — validation before owned workers

Reproduction текущего source:

~~~csharp
new LocalDiskOutputPublisher(new LocalDiskOutputLimits(Registrations: 0));
~~~

Field initializer executor = new() уже запускает два PumpAsync; constructor
Validate бросает, caller не получает publisher и не может Dispose/complete channel.
Повтор invalid budget создаёт retained suspended jobs, несмотря на отсутствие IO.

1. В implementation-assignment заранее описать lifetime construction contract.
2. Провести все synchronous limits validation до resource/pump acquisition.
   Constructor отказ должен transfer/create 0 workers; не бросать из constructor
   после запуска owned asynchronous lifetime без гарантированного owner.
3. Не чинить finalizer/GC collection или fire-and-forget disposal. Valid publisher
   должен сохранить two pumps/max8 jobs и observed drain.
4. Добавить meaningful regression repeated invalid construction и valid
   construction/disposal. Assert.Throws недостаточно: требуется deterministic
   observation create/start/drain count или equivalent lifetime proof.
   Узкий opt-in technical observer только в Infrastructure/tests допустим;
   без reflection/private constructor invocation, public global mutable counters,
   зависимости от GC/ThreadPool.GetAvailableThreads/working-set noise.
5. Existing close/quarantine/reconcile semantics и resource budgets не ослабить.

Acceptance B-R1: invalid config → 0 new live owned workers/resources; valid
create → ровно bounded pumps; dispose → фактический drain. Ни один failed
construction не требует cleanup, который caller не способен вызвать.

## 3. B-R2 — typed internal deadline

Reproduction current public path:

- workflow operationTimeout 5 minutes, caller live;
- local finished file/registered destination;
- CopyChunk hook первого item ждёт Task.Delay(Timeout.Infinite, suppliedToken);
- default executor 2-minute deadline cancels его job;
- PublishCore ловит OCE и возвращает Cancelled; executor не получает OCE;
- workflow при live caller/whole-batch token считает это ProtocolViolation,
  ошибочно останавливает batch.

1. В assignment опиши кто owns each deadline и карту caller/workflow/owner/job
   cancellations. Precommit known no-effect, confirmed commit и Unknown не смешивать.
2. Internal executor timeout должен доходить до caller как Failed/TimedOut.
   Не сравнивать только operation token внутри PublishCore, где это уже linked job
   token; сохрани provenance/outer token либо корректный executor outcome mapping.
3. Caller cancel остаётся Cancelled, owner close сохраняет свою семантику;
   genuine broken Cancelled receipt всё ещё ProtocolViolation.
4. Confirmed rename сохраняется Published даже при late timeout/cancel.
   Unknown commit не becomes Failed или retry/replay; reconciliation остаётся.
5. Добавь regression через actual local publisher + real finished file, не fake
   publisher. До final commit internal timeout → TimedOut/no final, staging и source
   release успешны, counters clean, owner Ready.
6. Batch с двумя items: only first stalls; internal deadline первого expires,
   whole-batch ещё live; второй permitted item реально publishes correct bytes.
   Нет false ProtocolViolation и искусственного NotAttempted.
7. Отдельно caller cancel и late-after-confirmed outcome. Existing 150ms workflow
   timeout case сохранить: он не заменяет internal-job deadline regression.

Для internal timeout regression допустим finite targeted 2-minute wait с независимым
supervisor. Если вводишь короткий test deadline, он должен использовать тот же
executor production cancellation/mapping path, быть narrow explicit opt-in,
валидироваться до workers и не менять default two-minute contract. Нельзя
бесконечные таймеры, fake timeout outcome, reflection, sleep без finite ownership
или ad-hoc новый executor. Отдельно показать default deadline mapping.

## 4. Проверить только затронутый slice

После полной логики поправок — meaningful новые tests согласно AGENTS.
Focused dotnet format changed C# и verify; Domain/Application/Infrastructure и
solution Release build по existing policy без schema/column guard/hooks.

Выполнить:

~~~powershell
dotnet test tests/DocView.Tests/DocView.Tests.csproj -c Release --no-build --no-restore --filter 'FullyQualifiedName~DocView.Tests.DocumentOutput&Category!=Performance' -v:q
dotnet test tests/DocView.Tests/DocView.Tests.csproj -c Release --no-build --no-restore --filter 'FullyQualifiedName~ArchitectureTests|FullyQualifiedName~MvvmTests|FullyQualifiedName~DocumentEditingStateTests|FullyQualifiedName~DocumentEditingSessionTests|FullyQualifiedName~EditorDisplayGeometryTests' -v:q
git diff --check
~~~

У targeted slow timeout case и всех waits finite external supervisor.
Actual discovered/executed/pass/fail/skip/exit, zero tests не PASS.
Performance 1GiB повторять только если repair меняет copy loop/buffers/performance;
иначе прежние measurements остаются историческими. SQL/GUI/production/full remote
suite не нужны для этих isolated corrections.
Existing resource cap, cleanup/quarantine/recovery/concurrency/unknown/late commit
tests должны пройти; бюджеты и typed factories не ослабить ради зелёного result.

## 5. Handoff / DoD

Создай docs/features/document-output-filesystem/correction-handoff.md:

- task + assignment SHA, starting/code-validation/completion commits;
- checked completion 95464ffb300c64f56ecb0b114344b0977d48da1c, B-R1/B-R2 dispositions;
- failing reproduction до repair, actual source cause, exact repair;
- named meaningful regressions и direct lifetime observations;
- timeout provenance table и actual first/second item effects;
- safe commands/finite supervisor/native exit/counts; raw paths/bytes/logs вне Git;
- actual OS tests vs deterministic hooks vs not rerun external gates;
- exact changed files/whitelist; 0 файлов А/coordinator;
- прежние production pin/audit/fidelity/UNC/crash/GUI gates не сняты.

DoD: B-R1/B-R2 имеют source-backed repair и выполненные regressions,
existing quick/required regression green, finite ownership/counters/no final
on timeout, confirmed/Unknown outcomes сохранены. До repeat review новый этап
не начинать. Если reproduction/validation blocked — сообщить exact condition,
не выдавать source inference за independently executed runtime.

Обычные понятные commits и push только в свою ветку; no force/history rewrite/
чужие ветки/main/submodules/tags. После push проверить remote SHA и дать final
handoff; self-containing commit hash не выдумывать. Ждать coordinator review.
