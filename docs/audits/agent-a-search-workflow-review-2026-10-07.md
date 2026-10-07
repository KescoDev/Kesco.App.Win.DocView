# Review A-DEV-06 — 07.10.2026

Candidate/report: `4b3341d1f833817c54f750d2b3ea510b44bc2981`; source/test/tool: `58ff295fa9f03894bbc690ddfb5528dd29439559`.
Assignment baseline: `4389162b645047d40e255d83ac42652645d1ad80`.
[Handoff](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/4b3341d1f833817c54f750d2b3ea510b44bc2981/docs/audits/agent-a-search-workflow-handoff.md) · [receipt](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/4b3341d1f833817c54f750d2b3ea510b44bc2981/docs/audits/agent-a-search-workflow-receipt.json).

## Решение

A-DEV-06: **CHANGES_REQUESTED / GUI_BLOCKED**, не полная приёмка.
Проверены source diff, переносимые регрессии, инструменты и вызывающие A-owned окна.
BUI04-A-CLOSE-01 закрыт **по source review**: picker ставит final Close в Dispatcher queue даже при синхронном cleanup; completion зависит от actual Closed и drain. Это не подтверждение исполнения WPF на стенде.

Остался единый correction batch [A06-R1/R2](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/codex/agent-a-development/docs/tasks/agent-a-search-workflow-review-followup.md).
Нового функционального этапа и передачи READY_FOR_VISUAL этим review нет.
Б продолжает B-UI-05; remote `f8e9c72a92640dd0077208f672416f72d3d27f7a` пока содержит назначение, нового результата нет. Это не утверждение об отсутствии локальной работы.

## A06-R1 — вызывающий код не освобождает ссылку при ошибке cleanup

[MainWindow.SharedFolders.cs](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/58ff295fa9f03894bbc690ddfb5528dd29439559/src/DocView.Presentation.Wpf/MainWindow/MainWindow.SharedFolders.cs), OpenSharedMembershipAsync:
`try { await view.ShowAsync(); } finally { await view.CloseOwnedAsync(); workWindow = null; ... }`.

Теперь оба вызова возвращают один faulted `shutdown.Completion` при ошибке CleanupAsync.
Ошибка из повторного await в finally пропускает `workWindow = null`, reconciliation и UpdateState.
Окно уже закрыто, но shell сохраняет занятость. Внешний RunAsync сообщает ошибку, однако не очищает workWindow.
Это установленный по исходникам путь, не воспроизведённый GUI.

Исправить A-owned вызывающую сторону: безусловное освобождение captured view reference и восстановление UI при ошибке закрытия; ошибку наблюдать, неопределённый результат/NeedsRefresh не терять, новый DB write не повторять.
Сохранять identity check, чтобы старое завершение не очистило ссылку на новое окно.
Проверить остальные A-owned потребители изменённого faulting completion в рамках того же batch.
SharedFolderAccessWindow и остальные B-reserved Views не менять.

## A06-R2 — обычное закрытие DocumentWork теряет наблюдение shutdown outcome

[FoundSearchWindow.cs](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/58ff295fa9f03894bbc690ddfb5528dd29439559/src/DocView.Presentation.Wpf/FoundSearchWindow/FoundSearchWindow.cs), OpenSelectedDocumentAsync:
новый обработчик child.Closed очищает documentWindow/documentOperation, но не наблюдает новый `DocumentWorkWindow.shutdown.Completion`.
При обычном пользовательском закрытии никто не обязан вызвать CloseOwnedAsync; после Closed окно исчезает и из OwnedWindows.
SearchWindowShutdown сохраняет ошибку cleanup в faulted Completion, а данный owner отбрасывает последнюю ссылку без await.
Это нарушение контракта наблюдаемой ошибки именно в изменённом пути, даже если штатное закрытие успешно.

Нужен один owned lifetime observer, связывающий actual Closed, drain и его outcome, включая обычный user-close и owner-close.
Не возвращать необработанный async-void Dispose и не объявлять успех до drain.
Сохранить RequiresOwnerRefresh и освобождение ссылок независимо от результата.
Проверить основной MainWindow consumer DocumentWorkWindow тоже: его прежний Closed-handler повторно await operation.DisposeAsync, а новые ошибки adapter cleanup этим не наблюдаются.
FoundSearchWindow сейчас альтернативный View, не текущий main search entry; это ограничивает runtime-reachability, но не устраняет дефект его нового owner-контракта.

В том же close-adapter проверить гонку уже закрывшегося FolderNameWindow во время await FinishAsync:
Closed сейчас подписывается только после await, а затем безусловно вызывается Close.
Не утверждаем воспроизведение; детерминированно проверить этот порядок при исправлении observer.
FolderNameWindow остаётся B-reserved: использовать его действующие публичные возможности, не править его исходник.

## Что принято и что проверено

- Сравнение деревьев assignment/candidate подтвердило неизменность всех30 B-reserved Views и LegacyParityVisuals/CommandIcons.
- Source change не затрагивает Application, Persistence/DataAccess, SQL, project files, shared supervisors, B tools или coordinator ownership/state.
- Обе принятые настройки ContextMenu font picker сохранены.
- Retry/clear-selection, page-integrity status, late metadata/paint, exact Edit draft проверены по реализации и тестам.
- Report commit меняет только README/features/progress/handoff/receipt; source/test/tool SHA остаётся58ff295.
- Executor сообщает Release build 0 warnings/errors, один unfiltered portable gate: **2170 total /1965 PASS /205 skipped /0 FAIL**, включая14 новых regressions.53/53 и6/6 промежуточных прогонов не прибавляются к итоговому числу уникальных тестов.
- Координатор не запускал Windows, dotnet, SQL или GUI. TRX/binaries/private TEMP artifacts недоступны; опубликованные hashes не выданы за независимо пересчитанные.

## GUI/evidence и оставшиеся gates

GUI: **BLOCKED до запуска**, CasesStarted=0. По receipt две попытки допуска, вторая после завершения scoped test process,8 unreadable processes/GetOwner=2; MutexReturned=true, StandReleaseSuccess=false.
Новых PNG нет; визуальная приёмка и эквивалентное before/after сравнение не выполнялись.
Старые screenshots не подтверждают новый layout/retry button.

Не повторять GUI при неизменном блокере и не ослаблять guard/ACL, не завершать чужие процессы.
После доказанного устранения причины допуска — один связный разрешённый сценарий с actual exit и доступным безопасным evidence.
До этого F06/catalog-startup остаются OPEN / CURRENT_RUNTIME_DIAGNOSIS_BLOCKED, не NOT_REPRODUCED/PASS.
SQL2008R2, production, native/B14/browser, legacy-runtime/high-DPI, schema OFF и full-page-cache default неизменны.
Никакого product source transfer/integration; screenshots/embedded bundles не входят в integration/main.

## Публикация

Только review/task/START-HERE/state и текстовые уточнения координации.
Ownership revision8 и exact30 whitelist не меняются. Исполнитель А выполняет correction текущего A-DEV-06; Б продолжает собственный пакет без повторения старой GUI matrix.
