# Agent A — B14-IG2: release admission provider primitives

Дата: 06.10.2026. Ветка: `audit/codex-agent-a-remediation`.
Ориентир: самостоятельный implementation slice примерно 6–8 часов без
искусственного заполнения. B14-IG1 принят на completion
`890fe34e2e4b423ef53bfb0cc3055a6d6c2a1db1` по review
`docs/audits/agent-a-b14-release-gate-evidence-review-2026-10-06.md`.

## Результат

Реализовать и проверить три **A-owned, B-independent** primitive:

1. fresh exact send-rights observation через существующий single-document/null
   scalar `dbo.fn_ПраваНаОтправкуДокументаИзАрхива`;
2. exact legacy reason projection через существующие
   `Инвентаризация.dbo.fn_ReplaceKeySymbols` → `fn_SplitWords`;
3. single archive audit admission через один autocommit INSERT в `logSaveDisk` с
   пятью legacy client targets и положительным actual `SCOPE_IDENTITY()`.

Это не B facts adapter и не output activation. Не реализовывать source selection,
ContentVersion, native mark, artifact bridge, destination publisher, workflow,
startup/UI или local-source owners. Новый код не должен ссылаться на типы Agent B,
копировать их или создавать substitute `OutputItemFacts`/registry/store.

## Точные источники и зависимости

- Accepted evidence: B14-IG1 assignment/validation/handoff и DIV-134–136 на
  `890fe34e2e4b423ef53bfb0cc3055a6d6c2a1db1`.
- Legacy: main `cda8bc4eb27e7c72189ed40781b1d10cbebf1537`, Data
  `e04c55a34e04b207020138eadbacd9336fee0159`, Document
  `cde65781b44a50b6abeef150baec2e23688e6cbd`.
- Exact source: Data `SendRightsHolder.cs`, `DocumentDALC.cs` single-item method,
  `LogDownloadDALC.cs` single-item overload, `SearchOptionsHandler.cs` reason
  projection; Document `CreateDownloadControl.cs` audit order.
- Existing current patterns: `IDatabaseExecutor`,
  `INonTransactionalDatabaseExecutor`, `SqlDatabaseExecutor`, B13 SQL providers,
  existing SQL stand guard. `IDocumentRightsReader`/`SqlDocumentRightsReader`
  are the B11 employee rights-list contract and must not be reused or changed.

## Whitelist

Исполнитель может менять только:

- `src/DocView.Application/DocumentRelease/DocumentReleaseContracts.cs` (new);
- `src/DocView.Application/DocumentRelease/DocumentReleasePorts.cs` (new);
- `src/DocView.Application/DocumentRelease/DocumentReleaseAdmission.cs` (new);
- `src/DocView.Persistence.SqlServer/DocumentRelease/SqlDocumentReleaseRightsReader.cs` (new);
- `src/DocView.Persistence.SqlServer/DocumentRelease/SqlDocumentReleaseReasonProjector.cs` (new);
- `src/DocView.Persistence.SqlServer/DocumentRelease/SqlArchiveDownloadAuditWriter.cs` (new);
- `tests/DocView.Tests/DocumentReleaseContractsTests.cs` (new);
- `tests/DocView.Tests/DocumentReleasePersistenceTests.cs` (new);
- `tests/DocView.Tests/DocumentReleaseSqlStandTests.cs` (new);
- `docs/features/agent-a-b14-release-admission-primitives-assignment.md` (new);
- `docs/features/agent-a-b14-release-admission-primitives-validation.md` (new);
- `docs/audits/agent-a-b14-release-admission-primitives-handoff.md` (new).

Все прочие файлы read-only. Не менять project/package/config/schema, DataAccess
executor implementations, existing DocumentRights, editing/save owners, native
imaging, runtime/UI/startup, progress/plan/DIV или coordinator-owned files.

Семь Agent B roots строго read-only:
`src/DocView.Domain/DocumentOutput/`, `src/DocView.Application/DocumentOutput/`,
`src/DocView.Infrastructure/DocumentOutput/`, `tests/DocView.Tests/DocumentOutput/`,
`docs/features/document-output-planning/`, `docs/features/document-output-disk/`,
`docs/features/document-output-filesystem/`.

## 1. Pre-code contract

До production edits создай assignment doc с exact signatures/state table и
source → SQL → parameters → outcome → failure mapping. Контракты должны быть
узкими, без B types и без глобального cache/registry.

Минимальные semantics:

- send-rights observation сохраняет raw independent mask Email=1, Download=2,
  Print=4; неизвестные bits, отсутствующая/лишняя row и malformed value — protocol
  failure, не permission;
- archive input принимает только positive document ID; explicit unsaved/local
  observation использует `NULL`, никогда fake zero/archive ID;
- `CanDownload` выводится только как `(mask & 2) != 0`; cached Min/Max, B11
  employee rights, edit access и Print mask не fallback;
- reason имеет отдельно raw captured value и projected audit value. Trim/bounds
  выполняются явно; SQL failure не возвращает raw reason как successful projection;
- audit request immutable и содержит ровно positive document/image IDs, machine,
  destination **directory** и already projected reason;
- успешный audit receipt возможен только для одного positive actual identity;
  zero/negative/missing/multiple/malformed response — failure;
- отказ/ошибка до dispatch отличается от uncertainty после возможного dispatch.
  Любая неопределённость после передачи команды executor считается `Unknown` и
  запрещает automatic retry. Используй существующий
  `DatabaseFailureException.CommitOutcomeUnknown`; already-cancelled token проверяй
  до вызова, а cancellation, пришедший из начатого non-atomic call, не переименовывай
  в доказанный rollback. Не выдавать invented receipt.

Public surface должен быть минимальным и reusable будущей A composition. Не
создавать B-shaped DTO, second item registry, permission token, DB lock/CAS,
aggregate batch writer или audit compensation API.

## 2. Exact rights reader

Используй `IDatabaseExecutor` и один parameterized scalar read существующей
функции. Не добавлять table/view joins, cache, batch query или readback.

Acceptance:

- one exact nullable parameter; positive archive ID либо explicit `DBNull` route;
- один bounded result; null/row-shape anomaly/unknown bits не разрешают Download;
- finite cancellation/deadline в Application owner, caller cancellation сохранена;
- timeout/dependency/protocol outcomes различимы безопасными типами, без raw SQL,
  IDs или exception messages в логах;
- повторный read реально повторяет observation; результат не становится capability.

## 3. Exact reason projector

Сохрани порядок legacy SQL functions и отдельный SQL read. Input не пустой после
trim и минимум два символа. Не логировать raw text.

Acceptance:

- exact parameterized projection; одна scalar row;
- projected value не null/empty и не превышает offline bound nvarchar(300);
- ни client reimplementation SQL functions, ни silent fallback/truncation;
- failure/timeout/cancellation не запускают audit;
- unit tests фиксируют whitespace, Unicode, oversize and malformed results;
  реальное содержимое причины в assertions/log output не публиковать.

## 4. Exact archive audit writer

Используй `INonTransactionalDatabaseExecutor`; никакой outer transaction,
implicit retry или batch. SQL — один existing-pattern INSERT в `logSaveDisk` и
actual `SCOPE_IDENTITY()` response.

Разрешены ровно пять client targets:

- `КодДокумента`;
- `КодИзображенияДокумента`;
- `СетевоеИмяКомпьютера`;
- `Путь` — captured destination directory, не logical/full target filename;
- `ПричинаСохранения` — уже projected reason.

`КодСотрудника` и `ВремяСохранения` не входят в SQL/parameters/readback: они
server-owned. Не добавлять rights SELECT внутрь writer, audit readback, UPDATE,
DELETE compensation, new field, transaction, replay или stored procedure.

Bounds до dispatch: machine <=50, path <=500, reason <=300; IDs positive. Не
обрезать. Positive receipt не доказывает mark/output; writer возвращает только
audit admission. При success + later failure строка должна остаться. Этот task
не создаёт later output и не пытается cleanup audit.

## 5. Tests и stand

### Independently executable

- Unit tests с private fakes захватывают operation name, SQL, parameter names/
  values, executor choice и call count; подтверждают отсутствие sixth target,
  retry, transaction/readback и raw diagnostics.
- Проверить rights masks 0..7, independent bits, unknown bits, null/multiple rows,
  malformed audit receipts, pre-dispatch validation, caller cancellation, timeout,
  dependency failure и post-dispatch Unknown/no retry.
- Проверить, что reason failure блокирует audit и что writer сам не принимает raw
  unprojected/oversize input как success.
- Architecture/MVVM tests должны подтверждать правильные project directions и
  отсутствие B/WPF/Imaging references.

### Guarded SQL stand

Разрешены только read-only exact function/reason probes после неизменённого
synthetic marker/SID/Developer/140-doc guard. Не выводить actual IDs/names/reason.
Подтвердить unsaved/archive mask shape и one harmless synthetic reason projection.

**Не писать `logSaveDisk` на стенде** в этом задании: current guarded facts дают
mask4 и не предоставляют положительный Download admission. Не менять rights,
fixtures, triggers/defaults или схему ради green test. Native positive audit,
server trigger/current employee/time и SQL2008R2 остаются BLOCKED runtime gates.

## 6. Checks и handoff

Обязательны:

- focused `dotnet format` и verify только changed C#;
- Release build;
- focused new tests + architecture/MVVM;
- full unfiltered regression с существующими SQL/save opt-ins, без exclusion/filter
  для final full run и без fixture reset/reseed;
- finite supervisor/native exit evidence; все red runs и unavailable gates честно;
- `git diff --check`, exact whitelist, zero B/coordinator/project/schema/DIV changes;
- server-visible before/after table: два existing reads и один existing five-target
  write only, with **zero** new server objects/columns/patterns.

Expected handoff:
`docs/audits/agent-a-b14-release-admission-primitives-handoff.md`.

Handoff содержит assignment/starting/code/final SHA, exact changed files, actual
commands/results, source vs executed vs blocked evidence, SQL parameter/write table,
outcome/Unknown state table and remaining gates. Не объявлять production B14,
positive audit runtime, mark fidelity, B adapter/activation или GUI готовыми.

DoD: A предоставляет independently testable exact provider primitives с finite
ownership/failure semantics и без wiring. Если existing executor не позволяет
достоверно отличить pre-dispatch от possible-commit uncertainty, зафиксировать
консервативный `Unknown` и no-retry contract, а не менять DataAccess или выдумывать
receipt. Обычный push только своей ветки; после handoff ждать review.
