# Review B14.03-C1 — lifetime/timeout corrections

Дата review: 06.10.2026. Ветка: `audit/codex-agent-b-b14-output`.

## Решение

**ACCEPTED для correction slice и для изолированного local B14.03.**
Проверенный completion SHA: `25dc81831cf1a670d4563da38574d349ee3b102a`.
Предыдущий отклонённый completion: `95464ffb300c64f56ecb0b114344b0977d48da1c`.
Assignment: `docs/tasks/agent-b-b14-03-lifetime-timeout-corrections.md`,
assignment SHA `6959801e1741afd998ae7d5ef98c1eaa3c6b547c`.
Handoff: `docs/features/document-output-filesystem/correction-handoff.md`.

Это принятие закрывает только ранее проверенные B-R1/B-R2 и завершает
изолированный B14.03 local filesystem slice. Оно не доказывает production
composition, SQL/audit/rights parity, native TIFF/PDF fidelity, GUI, UNC/cloud,
crash/power-loss durability, hostile namespace или arbitrary long paths.

## Что проверено независимо по GitHub source

Диапазон `8df57bbebd7dcbc64e0f3409b7a03975e9daea13...25dc81831cf1a670d4563da38574d349ee3b102a`
содержит 3 commits и 9 файлов. Все файлы входят в correction whitelist:
4 Infrastructure files, новый correction test file и 4 filesystem docs. Файлов
Agent A, coordinator state/prompts, Application/Domain behavior, projects,
packages, startup, SQL, UI и shared DIV нет.

### B-R1 — закрыто

- В `LocalDiskOutputPublisher.cs` executor больше не создаётся field initializer.
  Constructor сначала выполняет `LocalDiskOutputLimits.Validate()` и
  `LocalDiskOutputTestOptions.Validate()`, затем последним resource-producing
  шагом создаёт `BoundedDiskOutputExecutor`.
- В `BoundedDiskOutputExecutor.cs` два pump task остаются в массиве `workers`,
  channel закрывается в `DisposeAsync`, а `Task.WhenAll(workers)` наблюдает
  drain. Observer instance-scoped; callback exceptions изолированы.
- `RepeatedRejectedConstructionCreatesNoOwnedPumpsAndValidDisposeDrainsBoth`
  проверяет пять invalid variants, 16 повторов каждого, ноль worker events при
  отказе, ровно два Created/Started и два Drained для valid instance.
- `ThrowingTechnicalObserverCannotRefuseConstructionOrOrphanAPump` проверяет,
  что diagnostic callback не ломает construction/drain.

Вывод: reviewed source устраняет первоначальную последовательность
«workers start -> validation throws -> owner не возвращён». B-R1 closed.

### B-R2 — закрыто

- `DestinationLease.PublishAsync` передаёт в `PublishCoreAsync` отдельно
  linked executor job token и outer workflow token.
- До confirmed rename `OperationCanceledException` при cancelled job token и
  live outer token даёт `DiskOutputIssue.TimedOut`, а не `Cancelled`.
- Caller/owner cancellation остаётся `Cancelled`; confirmed publication
  возвращается `Published`; unrelated OCE без cancelled tokens по-прежнему
  обнаруживается workflow как broken Cancelled receipt / ProtocolViolation.
- `BoundedDiskOutputExecutor` сохраняет default two-minute deadline и
  конвертирует необработанный internal OCE в typed `TimedOut`.
- Regression использует actual local publisher: первый item зависает на
  CopyChunk до internal deadline, получает Failed/TimedOut и cleanup; второй
  item в ещё живом batch публикуется и сверяется полным hash. Отдельные cases
  покрывают caller cancel, owner close, late timeout after confirmed rename и
  unrelated OCE.

Вывод: reviewed control flow больше не превращает internal executor timeout в
ложный batch ProtocolViolation. B-R2 closed.

## Проверки и происхождение evidence

Независимо выполнены coordinator-ом:

- fresh ref/state/task/handoff read на GitHub;
- full changed-file/ownership comparison;
- source tracing constructor -> executor pumps -> dispose;
- source tracing outer token -> linked deadline -> publication outcome ->
  workflow stop policy;
- inspection новых test assertions and finite supervisors.

Agent B сообщил Windows/.NET execution:

- focused format + verify: PASS;
- Domain/Application/Infrastructure и solution Release builds: exit 0,
  0 warnings/errors;
- DocumentOutput quick suite: 144 discovered/executed/PASS, 0 fail/skip;
- required regression filter: 63 discovered/executed/PASS, 0 fail/skip;
- default two-minute deadline case: elapsed 120,011.126 ms;
- controlled mutation reproduction: 6 expected failures, exit 1, затем source
  восстановлен и green suites повторены.

Эти runtime results **не были независимо повторены координатором** и считаются
executor-reported Windows/NTFS evidence. Performance 1 GiB не повторялся, что
допустимо: copy loop/buffers/hash path correction не меняла. SQL/GUI/production
checks не выполнялись и не объявляются PASS.

## Почему не назначается новый independent implementation slice

Current source-backed integration guide фиксирует named gate: production B12/B13
owners пока не предоставляют публичный безопасный finished-byte borrow/read seam
с удерживаемым handle/hold. `ProcessEditingArtifactProvider.Output.cs` и B13 save
ownership принадлежат Agent A. Реальные release facts, legacy
LogDownload-before-mark/output, пять server write targets, shared DIV и GUI/startup
composition также принадлежат A.

Семь B roots уже содержат planning, workflow и local filesystem adapter.
Следующее полезное действие требует точного A-owned seam и интеграционного
решения. Самостоятельное добавление второго store, повторного open по path,
`ReadAllBytes`, нового DB workflow, UI composition, durable recovery registry,
UNC support или B15/B16 было бы выдуманным/пересекающимся контрактом.

Поэтому опубликован отдельный integration-gate task: Agent B сохраняет принятый
код и не начинает новую реализацию до coordinator activation после появления
точных A-owned prerequisites. Это осознанная координационная пауза, а не попытка
заполнить 6–8 часов искусственной работой.

## Закрытие review

- B-R1: closed на `25dc81831cf1a670d4563da38574d349ee3b102a`.
- B-R2: closed на `25dc81831cf1a670d4563da38574d349ee3b102a`.
- B14.03 isolated local slice: accepted.
- Production parity: open named gates above.
- Следующее действие B: выполнить только
  `docs/tasks/agent-b-b14-integration-gate.md` — сохранить ветку без code changes
  и ждать activation/new executable task.
