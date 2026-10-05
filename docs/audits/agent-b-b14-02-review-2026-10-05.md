# Независимый review Agent B: B14.02

Дата: 05.10.2026. Репозиторий: `KescoDev/Kesco.App.Win.DocView`.
Ветка: `audit/codex-agent-b-b14-output`.
Проверенный HEAD: `51a8f67ff50801bd152cf358c31a18e50c30c16e`.
База задания: `19695a12b5ad0ae1dabcfc0107837d5cd4f68381`.

## Вывод

B14.02 выполнен в назначенных границах как изолированный Domain/Application
контракт. Приёмку всей функции Download проводить рано: реального publisher,
подключения текущих фактов, подготовки архивной метки и новых тестов ещё нет.
Найдены два дефекта управления workflow, которые необходимо закрыть до интеграции.

Продолжение: [B14.03 — filesystem publisher, hardening и тесты, около 8 часов](../tasks/second-agent-b14-filesystem-hardening-8h.md).
Это отдельное расширение полномочий Б; прежнее ограничение «без adapter/tests»
было границей B14.02, а не постоянным запретом на следующую задачу.

## Что проверено независимо

Сопоставлены GitHub diff, все четыре новые `.cs`, обе README, задания B14.01/02,
handoff, acceptance matrix, decision candidates и исходное задание Agent A.
Проверены зависимости существующих Infrastructure и test projects, а также
контракты существующих владельцев B12/B13 для определения границ нового adapter.

Три собственных коммита Б:

| Commit | Содержание |
| --- | --- |
| `9720ec2d3b735686f321a0d5f9f99b3f3c849160` | Legacy analysis и assignment до реализации |
| `b28609804b6f4b91463ae4af40df4baa3d10bf42` | Domain/Application workflow и ownership contracts |
| `51a8f67ff50801bd152cf358c31a18e50c30c16e` | Acceptance matrix и handoff |

Diff от базы: 11 файлов, только в трёх разрешённых roots:
`src/DocView.Domain/DocumentOutput/`,
`src/DocView.Application/DocumentOutput/`,
`docs/features/document-output-disk/`.
Изменений UI/SQL/B13/projects/tests/tools нет. Новые четыре `.cs` содержат
536 добавленных строк. Это проверка объёма, не метрика качества.

Непосредственно прочитаны legacy источники по gitlinks baseline:

- `KescoDev/Kesco.Lib.Win.Document@cde65781b44a50b6abeef150baec2e23688e6cbd`,
  `Controls/CreateDownloadControl.cs`, `TryToDownloadFile`, `StartDownload`,
  `MakeDownloadTask`;
- `KescoDev/Kesco.Lib.Win.Data@e04c55a34e04b207020138eadbacd9336fee0159`,
  `DALC/Documents/LogDownloadDALC.cs`, `Log(int,int,string,string,string)`.

Они подтверждают `_copy_N` для Download, отсутствие rollback batch,
LogDownload до сохранения архивного результата, отсутствие audit для local,
исходные пять insert-полей и проблемную проверку успеха через File.Exists.
Другие legacy утверждения handoff остаются его source map, а не независимо
выполненной здесь runtime/GUI проверкой.

## R1 — после ошибки cleanup продолжается приобретение ресурсов

Приоритет: высокий, ownership/resource bounds.

Источник: `src/DocView.Application/DocumentOutput/DiskOutputWorkflow.cs`:
`ExecuteAsync`, строки 53–70; `ExecuteItemAsync`, строки 98–105 на проверенном SHA.

Cleanup Failed/TimedOut возвращается отдельно от publication. В `ExecuteAsync`
условие stop учитывает только Unknown и WorkflowIssue ProtocolViolation.
Следующий item всё равно вызывает AcquireAsync/PrepareAsync. После batch флаг
running обнуляется, а unresolved leases не передаются явному recovery owner.

Минимальный сценарий: два valid items; первый published или failed; его
destination ReleaseAsync и/или artifact ReleaseAsync падает до освобождения
ресурса. Второй item будет приобретён. При повторениях удерживаемые artifacts,
handles или staging могут накапливаться, хотя контракт обещает ограниченное
число удерживаемых ресурсов.

Нужное исправление: сохранить фактический Published, попытаться освободить оба
lease независимо, но остановить дальнейшее приобретение при неизвестном cleanup.
Также запретить повторное использование того же owner до явного cleanup recovery
либо доказанного освобождения. Одна остановка текущего foreach не закрывает
повторные submissions. Recovery никогда не повторяет publication и не удаляет
final target. Должен существовать bounded владелец unresolved leases.

Это статически подтверждённая ветка кода; runtime воспроизведение на .NET ещё
не выполнено в этом review. Новое задание требует regression tests.

## R2 — ProtocolViolation останавливает batch непоследовательно

Приоритет: средний, нарушение собственной fail-stop политики.

Источник: тот же файл, `PrepareAndPublishAsync`, строки 110–128;
`ExecuteAsync`, строка 66 на проверенном SHA.

Null acquisition, null publisher preparation и destination lease с чужой
Preparation возвращают `Failed + Publication.Issue=ProtocolViolation`.
Однако stop смотрит только `WorkflowIssue=ProtocolViolation`, а в этих ветках
он остаётся None. Следующие items продолжаются. Это расходится с XML/handoff
политикой остановки при нарушении publisher protocol.

Минимальный сценарий: plan из двух items; PrepareAsync первого возвращает lease
другого запроса; workflow фиксирует Failed ProtocolViolation, освобождает lease,
а затем запускает второй item.

Нужное исправление: единая политика для ProtocolViolation в любом диагностическом
поле/ветке. Известное отсутствие публикации остаётся Failed, а не выдуманным
Unknown; оставшиеся items становятся NotAttempted. Обычная известная filesystem
ошибка с успешным cleanup по-прежнему позволяет продолжить batch. Это также
статически подтверждено, с обязательным runtime regression в B14.03.

## Оставшиеся gates, которые не являются нарушением прошлого задания

- Все A01–A23 пока являются планом приёмки. 21 existing architecture/MVVM tests
  не исполняют DiskOutputWorkflow; отсутствие новых тестов было явным ограничением
  B14.02, а не самовольным пропуском агента.
- IDiskOutputArtifactLease не предоставляет byte-reader. Это обозначенная
  integration boundary; следующий adapter должен иметь узкий технический bridge,
  не импортировать private B13 coordinators и не добавлять второй imaging pipeline.
- ArchivePreparation с положительным LogDownloadId — декларация доверенного
  preparation owner, а не доказательство SQL или fidelity архивной метки.
- CancellationTokenSource ограничивает кооперативные порты. Он не прерывает
  произвольный зависший native filesystem call. Нельзя обещать принудительный
  timeout, отбрасывая ещё работающую задачу.
- Actual Windows/UNC semantics, reopen/fidelity, memory/throughput и crash recovery
  ещё не проверены. Unknown нельзя автоматически ретраить; File.Exists не является
  подтверждением publication или reconciliation.

## Что в реализации сохранять

Переиспользование OutputPlan, отдельные Download rights, точную request/item
привязку, last-moment guard, per-item receipts, отсутствие whole-file buffering,
неизменность подтверждённого Published при поздней отмене, независимый cleanup
обоих leases, известный partial batch без rollback и safe typed diagnostics.
Существующий server-visible audit-before-output pattern не менять.

## Пределы проверки

В этой среде отсутствует `dotnet`; Windows VM/GUI/SQL недоступны. Повторных
build/test запусков здесь не было. Release build с 0 warnings/errors и
21 PASS/0 FAIL/0 SKIP — результаты из handoff Б, не независимо повторённые проверки.
Никакой production/SQL2008R2/UNC parity этим review не подтверждена.

Новая задача оставляет общую UI/SQL/imaging/B13 интеграцию у А, но переносит
реализацию изолированного локального publisher и его тестовую фазу к Б.
