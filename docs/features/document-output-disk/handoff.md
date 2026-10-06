# Agent B: завершение изолированного B14.02

Дата: 05.10.2026. Локальная ветка `audit/agent-b-b14-output`, push не выполнялся.
Работа B14.02 завершена как Domain/Application контракт; actual publication,
общие B14 тесты и production parity **не подтверждены**.

## История и границы

- B14.01 baseline: `5fdb0bc076e51ffc20f9fc44497c72621af55b3e`.
- Starting HEAD нового задания: `19695a12b5ad0ae1dabcfc0107837d5cd4f68381`
  (fast-forward из origin, до изменений Agent B; единственное изменение — task).
- `9720ec2`: legacy analysis и implementation assignment до кода.
- `b28609804b6f4b91463ae4af40df4baa3d10bf42`: вся реализация, README и уточнения источников.
- Final HEAD — локальный коммит `Complete B14.02 acceptance matrix and local handoff`,
  добавляющий этот файл и матрицу/кандидатов. Его точный SHA определяется командой
  `git log -1 --format=%H -- docs/features/document-output-disk/handoff.md`.
  Самоссылочный hash не встраивается в содержимое коммита; точный SHA также передан
  в финальном сообщении агента.

Собственные изменения проверять `git diff --name-only 19695a1...HEAD`:

| Разрешённый каталог | Файлы |
| --- | --- |
| src/DocView.Domain/DocumentOutput | DiskOutputRequest.cs, DiskOutputReceipt.cs, README.md |
| src/DocView.Application/DocumentOutput | DiskOutputPorts.cs, DiskOutputWorkflow.cs, README.md |
| docs/features/document-output-disk | legacy-analysis.md, implementation-assignment.md, decision-candidates.md, acceptance-matrix.md, handoff.md |

Требуемое заданием сравнение `git diff --name-only 5fdb0bc...HEAD` дополнительно
содержит **уже поступивший из origin** `docs/tasks/second-agent-b14-disk-output-workflow.md`
из `19695a1`, не изменение Agent B. Он не редактировался/не удалялся ради проверки.
Других roots нет. B14.01 feature docs, общий DIV/реестр, tests/tools, projects,
UI/Imaging/Infrastructure/Persistence/DataAccess/B13 не менялись. Agent A не
merge/rebase/cherry-pick; история не переписывалась. Legacy checkout readonly.

## Контракты и поведение

Domain: DiskOutputRequest, DiskOutputDestination, DiskOutputCollisionIntent.CopyName;
DiskOutputReleaseReview.Check; DiskOutputStatus/Issue/CleanupStatus;
DiskPublishedFile, DiskPublicationOutcome, DiskOutputItemResult, DiskOutputBatchResult.
Существующий OutputPlan и OutputItemFacts переиспользованы, новые граф/права не созданы.

Application: DiskOutputWorkflow.ExecuteAsync, DiskOutputPreparationRequest,
DiskOutputPreparation<T>, DiskArchivePreparation; порты IDiskOutputArtifactSource,
IDiskOutputArtifactLease, IDiskOutputPublisher, IDiskOutputDestinationLease,
IDiskOutputReleaseFacts и IDiskOutputReleaseGuard. Это контракт выпуска готового
artifact, без renderer, DB audit API, SQL или filesystem реализации.

Один in-flight batch на instance, без очереди; последовательные элементы в порядке
OutputPlan, один finished artifact/destination lease одновременно. Busy возвращает
Skipped для каждого элемента. Known failure продолжает batch, ранее опубликованные
файлы не откатываются. CopyName остаётся и для одного attachment. Replace/skip/cancel
collision-dialog отдельного редактора в Download не включены.

Publisher вызывает final guard после последней destination/collision проверки.
Guard требует ровно одну актуальную строку с тем же source/version/editor revision,
доступностью, Download authorization и exact-option support. Никакого captured
rights fallback или подстановки свежего graph. Guard — наблюдение, не DB lock.
При archive acquire обязательны реальные совпадающие doc/image IDs и положительный
LogDownload identity от внешнего audit/mark owner; local admission запрещён.
Это не криптографическое доказательство и не утверждение об исполнении DB workflow:
доверенный owner/реальное SQL wiring и fidelity метки остаются integration gate.

Published проверяется по attempt/item/destination, nonempty publication identity,
длине finished artifact, точному base.extension либо base_copy_N.extension. Нет
Exists-success. Wrong receipt даёт Unknown ProtocolViolation. Корректный подтверждённый
Published без guard или повторённый publication identity сохраняется как факт плюс
WorkflowIssue ProtocolViolation; дальнейшие элементы не выпускаются. Это диагностика
нарушения адаптером контракта, а не разрешение обойти guard.

При remote commit acknowledgement loss либо escaping exception после входа в
publication отсутствие эффекта неизвестно: Unknown, дальше Skipped NotAttempted,
никакого автоматического retry. Publisher сам возвращает known no-effect
Cancelled/Failed при отмене до commit; после подтверждения commit — Published,
даже если token уже cancelled. Stop после unknown/protocol имеет приоритет над
поздней отменой для оставшихся элементов. Нет persistent idempotency store: GUID
коррелирует попытку, но не разрешает повторный вызов без reconciliation.

Whole-batch deadline default 2 min (конфигурируемый <= 24 h), release каждого lease
default 15 s (<= 1 min), независимый от caller cancellation. Destination и artifact
release происходят при любом исходе, даже если первый release падает. Cleanup status
отделён от publication; final target не удаляется. Port должен соблюдать token и
finite native timeout/supervisor; workflow не оставляет непослушную задачу в фоне
и не обещает принудительно прервать произвольный зависший adapter.

## Подтверждённый legacy и передача Agent A

Источники/методы полностью перечислены в [legacy-analysis](legacy-analysis.md).
Download: reason validation, текущий attachment order, `_copy_N`, отсутствие batch
rollback, archive LogDownload **до** marked SaveFile; local без audit. DB insert
того overload пишет только doc/image/computer/path/reason, не server-owned
employee/save-time. Audit success + publish fail сохраняет audit. Перенос audit
после output и новые column writes не разрешены.

Agent A остаётся выполнить:

1. Зарегистрировать/проверить destination и lifetime исходных ресурсов; UI reason,
   legacy naming projection и error presentation.
2. Через существующих B12/B13 owners закончить подготовку точного artifact, удержать
   lease, предоставить bounded metadata этому workflow. Adapter читает/стримит или
   перемещает готовый artifact своим техническим интерфейсом. Здесь нет private
   coordinator import; ReleaseAsync освобождает borrow, не исходный editor/source.
3. Реализовать файловый publisher с staging/copy-name races, OS names, bounded I/O,
   final guard, точными receipts, cleanup и сохранением owner metadata для Unknown
   reconciliation после release временных handles. Batch/cross-volume/SQL atomicity
   не обещать. Универсальный artifact byte API здесь намеренно не добавлен: формат
   технического доступа согласует владелец существующей аренды с adapter.
4. Подключить существующий audit-before-mark путь с реальными IDs и неизменными
   server-visible write targets/effects. Проверить reason/path projection и метку;
   не выдавать наличие identity в DTO за доказательство SQL parity.
5. Оформить необходимые [кандидаты](decision-candidates.md) в единственный DIV до
   изменения работающего поведения; выполнить общую B14 test phase по
   [матрице](acceptance-matrix.md), platform faults/fidelity/finite GUI supervisor.

Независимый контракт завершён; blockers для подключения: отсутствующие production
publisher/artifact bridge/current-facts wiring/archive audit-mark integration.
Это границы задания, не основания выдумывать provider/SQL/OS semantics.
Email/Print, UDC/PDF24, B15/B16, общая интеграция и дальнейшие этапы не начаты.

## Выполненные проверки

| Проверка | Результат |
| --- | --- |
| Focused dotnet format Domain и Application, только четыре новые .cs | Passed |
| Focused verify-no-changes обоих проектов | Passed, 0 изменений |
| Domain Release --no-restore | Passed, 0 warnings/errors |
| Application Release --no-restore | Passed, 0 warnings/errors |
| Solution Release --no-restore -m:1 | Passed, 0 warnings/errors; финальный проход 4.59 s |
| Existing ArchitectureTests OR MvvmTests, Release --no-build --no-restore | 21 passed, 0 failed/skipped, длительность тестов 1 s |
| git diff --check / staged check, собственные roots | Passed |

Обычный restore не потребовался. Schema/column checks/hooks/baseline regeneration,
production SQL, filesystem publication, GUI automation, imaging workers и profiling
не запускались. Существующие regressions проверяют слой/MVVM, **не** новый workflow.
Новые tests по заданию не добавлены; A01–A23 — неисполненный план общей приёмки.
Production parity, network guarantees, mark/page/annotation fidelity и performance
адаптеров не заявлены. После этого handoff агент остановился по заданию B14.02.
