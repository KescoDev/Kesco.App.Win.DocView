# Agent A — повторная проверка A-R01

Дата: 06.10.2026. Решение: **A-R01 accepted, в пределах correction-only slice**.
Проверенная опубликованная работа: [541242b658f11c0572b05d6b1ed0009d84226a27](https://github.com/KescoDev/Kesco.App.Win.DocView/commit/541242b658f11c0572b05d6b1ed0009d84226a27).
Implementation checkpoint: 9a0d71cf2f9473e6199b6c2ddc7b9093ed3e6e93.
Сравнение: d1c3ef40e9af383aeede15a2677dd935cf5f600e → 541242b658f11c0572b05d6b1ed0009d84226a27.
Task assignment: f5614e1dff8af148258d330e097f87a420e931b4,
[текущее проверенное задание](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/541242b658f11c0572b05d6b1ed0009d84226a27/docs/tasks/agent-a-regression-fixture-corrections.md).
[Новый handoff](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/541242b658f11c0572b05d6b1ed0009d84226a27/docs/audits/agent-a-regression-fixture-handoff.md)
относится именно к A-R01, не к прежнему remediation.

## Что проверено независимо и что сообщено исполнителем

Координатор получил текущие AGENTS, branch workflow, coordination-state и
START-HERE обеих веток; прочитал actual changed files, текущие production
SqlWorkBatchStore и SqlDatabaseExecutor, исходные legacy sources и exact gitlinks.
Локальные Python-проверки метаданных compare и атрибутов C# выполнены независимо:
10 изменённых файлов; 0 production src; 0 файлов семи roots Б; в шести affected
classes ровно 23 SqlStandFact (5+3+3+4+3+5). Новые два cases присутствуют; прежние
десять имён из review находятся в текущем коде. Нет изменения runner/projects,
seed, coordinator state, схемы или новых exclusion/skip механизмов в diff.

**Не выполнялись здесь** dotnet build/test, SQL, Windows GUI или чтение локальных
TRX с VM: dotnet отсутствует, стенд недоступен. 1756/1756 PASS, 0 FAIL/SKIP,
native exit 0 и повтор 23/23 — self-reported runtime evidence из handoff с
точными opt-ins, unfiltered command, TRX paths и описанием конечного supervisor.
Это не независимый runtime-прогон координатора. Оценка не основана только на
числе PASS: проверены реальные assertions, isolation, cleanup и сохранение
исходных executor-owned commits. Сырые TRX и snapshots не требовалось коммитить.

## Закрытие прежних замечаний

| Замечание | Actual source / проверка | Решение и критерий закрытия |
| --- | --- | --- |
| A-R1: WorkBatch/History требуют globally empty activity | [ActivityPreservingExecutor](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/541242b658f11c0572b05d6b1ed0009d84226a27/tests/DocView.Tests/SqlStand/ActivityPreservingExecutor.cs#L15-L46), [WorkBatch fixtures/faults](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/541242b658f11c0572b05d6b1ed0009d84226a27/tests/DocView.Tests/WorkBatchSqlStandTests.cs#L77-L119), WorkHistorySqlStandTests | CLOSED. Actual SQL/result/calls передаются реальному executor. Для read-enabled writes current synthetic actor проверяется, row/range блокируется, timestamp восстанавливается до commit. Copy/move без read не получают этот lock. Есть failure/cancel/timeout/ownership-refusal и partial-setup cleanup cases. |
| A-R2: unrelated activity блокирует substitution/message setup | [Substitution fixture](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/541242b658f11c0572b05d6b1ed0009d84226a27/tests/DocView.Tests/SubstitutionSqlStandTests.cs#L103-L152) и его DisposeAsync | CLOSED. Убрана activity-empty предпосылка; grant/revoke/savepoint и access assertions сохранены. Rollback scope имеет bounded open/begin/commands/rollback; partial setup наблюдает cleanup; после dispose сравнивается baseline. MessageSqlStandTests использует тот же исправленный fixture без правки source. |
| A-R3: options read проверяет COUNT=0 | [OptionsRead](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/541242b658f11c0572b05d6b1ed0009d84226a27/tests/DocView.Tests/MessageReadSqlStandTests.cs#L54-L70) | CLOSED. Сначала actual existing value + unchanged full snapshot, затем absent/default 5000 и explicit 777 внутри rollback-owned scope; каждый read сравнивает before/after. |
| A-R4: duplicate settings INSERT и empty message/queue assertions | [MessageSend](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/541242b658f11c0572b05d6b1ed0009d84226a27/tests/DocView.Tests/MessageSendSqlStandTests.cs#L38-L54) | CLOSED. Missing/hidden отказы проверяют equality полного snapshot; default true и explicit false подготовлены в rollback scope без постоянного удаления existing settings. |
| Full regression без исключений и после него affected repeat | [handoff commands/results](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/541242b658f11c0572b05d6b1ed0009d84226a27/docs/audits/agent-a-regression-fixture-handoff.md) | CLOSED по source-backed + reported runtime evidence. Все 23 facts существуют, original ten остаются; reported final unfiltered 1756/0/0 и same-stand repeat 23/0/0. Native exit gap первого wrapper отдельно обозначен и закрыт reported повтором с process handle. |

[SqlFixtureSnapshot](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/541242b658f11c0572b05d6b1ed0009d84226a27/tests/DocView.Tests/SqlStand/SqlFixtureSnapshot.cs)
читает шесть explicit ordered payloads с row-count limits и 30s deadline; все
25 settings fields перечислены, сравниваются keys/values, а не только counts.
Хэши не восстанавливают таблицы и не используются для blind overwrite.
Current actor compensation происходит под lock в той же транзакции; unrelated
concurrent baseline mismatch приводит к FAIL. Это тестовая изоляция, не доказательство
того, что timestamp реально был committed наружу.
Identity allocations могут продвинуться при rollback; handoff честно не обещает
reseed/возврат identity counter. Полная schema verification не запускалась.

## Production/source contracts

Текущий production executor после QueryAsync действительно выполняет собственный
CommitAsync; тесты не заменили multi-connection commits внешним rollback:
[SqlDatabaseExecutor](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/541242b658f11c0572b05d6b1ed0009d84226a27/src/DocView.DataAccess/SqlServer/SqlDatabaseExecutor.cs#L58-L78).
[SqlWorkBatchStore](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/541242b658f11c0572b05d6b1ed0009d84226a27/src/DocView.Persistence.SqlServer/Work/SqlWorkBatchStore.cs)
сохраняет оригинальные message range/read procedure calls; в этой correction работе
production diff равен нулю.

Read-only legacy baseline cda8bc4eb27e7c72189ed40781b1d10cbebf1537 имеет exact
gitlinks Data e04c55a34e04b207020138eadbacd9336fee0159,
Document cde65781b44a50b6abeef150baec2e23688e6cbd; проверены через Git tree.
Прочитаны SettingsDALC/MessageDALC на exact Data revision, а также
[AddDBDocDialog](
https://github.com/KescoDev/Kesco.Lib.Win.Document/blob/cde65781b44a50b6abeef150baec2e23688e6cbd/Dialogs/AddDBDocDialog.cs#L818-L852)
и [SaveToArchiveComponent](
https://github.com/KescoDev/Kesco.Lib.Win.Document/blob/cde65781b44a50b6abeef150baec2e23688e6cbd/Components/SaveToArchiveComponent.cs#L141-L208).
Stored stand schema SQL недоступен в текущем GitHub tree; schema line references
handoff оценены как reported source evidence, не как прочитанный координатором SQL.
Correction не меняет application/server-visible access patterns.

## Следующее независимое задание

A-R01 больше не требует correction task. Следующий полезный объём — конкретная
desktop-композиция B13 read-only recovery и explicit completion **на существующем
stand backend**: portable DocumentSaveCompletionViewModel и coordinator API уже
есть, concrete recovery/confirmation window и root entry отсутствуют.
Основание: [current B13 remaining](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/541242b658f11c0572b05d6b1ed0009d84226a27/docs/audits/agent-a-remediation-handoff.md#L128-L143),
[desktop assignment](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/541242b658f11c0572b05d6b1ed0009d84226a27/docs/features/document-save-desktop-assignment.md),
[DIV-132](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/541242b658f11c0572b05d6b1ed0009d84226a27/docs/legacy-divergences.md).
Не добавлять новый native SQL retry workflow. Native capability остаётся read-only/gated.

[Новое задание](../tasks/agent-a-b13-recovery-desktop.md).
Agent B completion 95464ffb300c64f56ecb0b114344b0977d48da1c не принят: ему назначается только B14.03 correction
в его прежних roots. Ownership не меняется; A не импортирует/wire B14.
В task определены whitelist, actual-worker/GUI checks, expected handoff и DoD.

## Неснятые gates

B13.01/B13.02 остаются InProgress; native master/file CAS, merge/document/form
delete, full native save parity, SQL Server 2008 R2 runtime, external selectors,
DIV-063/080/121/122/123 и недоступные production integrations не закрыты.
1756 PASS не повышают ParityVerified или whole-stage acceptance.
