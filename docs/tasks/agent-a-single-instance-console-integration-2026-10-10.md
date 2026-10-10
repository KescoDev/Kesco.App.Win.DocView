## Уточнение пользователя 10.10.2026 19:20 МСК — GUI + консоль

[CONSOLE-GUI-LAUNCH-01](../features/management-console-launch.md) обязателен: public --console запускает штатный GUI (либо активирует existing primary) и отдельную наблюдающую консоль. Вариант Б подтверждён; прежнее требование публичного offline-only запуска отменено. Остальные задания сохраняются.

> Область CONSOLE-RAW-01: текущий этап тестирования/отладки приложения, обычная запускаемая пользователем консоль --console, без отдельной тестовой консоли/профиля. Все данные в ней без маскирования. Это не утверждение постоянного снятия защиты в будущем production release; file/export/email policy прежняя. Формулировки ниже применяются в этой границе.

# A-SINGLE-INSTANCE-01 — startup и интеграция консоли

## Приоритетное уточнение 10.10.2026 15:08 МСК — обычная консоль без маскирования

Пользователь явно подтвердил вывод всех данных без маскирования в обычную консоль и отверг отдельную тестовую консоль/профиль. Обязателен [CONSOLE-RAW-01](../features/console-output-policy.md): исходный SQL, все значения параметров, пароли/токены/cookies и полные строки подключения показываются в обычной консоли без редактирования содержимого. Все пять пресетов, detail/configuration/error views. Обычный --console включает это поведение без отдельного test/reveal/unsafe переключателя или дополнительного approval. Политика файлов/export/email прежняя. А передаёт исходные данные, Б разделяет raw console и protected file projections до redaction. Прежние несовместимые запреты для консоли отменены; они остаются для файлов/экспорта. Остальной scope/ownership38/merge hold/fax pause прежний.

ACTIVE ADDENDUM revision38 к A-NONFAX-COMPLETE-R2. Ветка **codex/agent-a-logic-completion-2026-10-10**. Прежние R2 logic/menu/remainder/stamp/imageless tasks сохраняются, merge удержан, fax paused.

## Единственный экземпляр
Реализовать/проверить [DOCVIEW-SINGLE-INSTANCE-01](../features/single-instance-requirements.md) целиком в своих Program/Program.Startup/StartupCommandLine/WindowsLaunchIpc/launch dispatcher/MainWindow activation files и affected tests. Current WindowsLaunchIpc.RouteName включает deploymentRoot; убрать эту production scope зависимость. Проверить empty LaunchRequest/NoAction: повторный запуск без args обязан активировать existing main/modal window. Избрание владельца до splash/SQL; bounded startup handshake, no duplicate execution/foreign cleanup. Existing legacy arguments/UDC workers сохранить.

Не вводить stand lock между агентами. Явный synthetic test namespace отдельно от production identity, без неявного bypass при произвольном --demo* аргументе. Actual two-process normal/minimized/modal/starting/race/crash proof по правилам, недоступные SID/session честно выделить.

## Связь с B-MANAGEMENT-CONSOLE-01
Б получил [консоль/полные логи](agent-b-management-console-2026-10-10.md). Его новые модули и Application/Logging + Infrastructure/Logging теперь исключительно Б по ownership38; не править их параллельно. Program/StartupCommandLine/current launch IPC, DataAccess resolver/executor, settings composition и бизнес-workflows остаются А.

Твои задачи интеграции:
- Публичный `DocView.exe --console` выполняет обычный GUI startup либо активацию existing primary и дополнительно запускает отдельную консоль. Разобрать ManagementConsoleLaunch до legacy decoder, сохранить ApplicationArguments; ранний observer-only return разрешён только внутреннему --management-console-observer. Сохранить native worker dispatch и --debug-console. Применить CONSOLE-GUI-LAUNCH-01 и B typed contract, без рекурсивного запуска.
- В normal primary один owned диагностический host, остановка/drain вместе с приложением, без зависимости от доступности UI Dispatcher для самого diagnostic transport. Heartbeat фиксирует задержку UI, не блокирует IPC.
- Подключить typed hooks Б в открытие документа/страницы/сохранение: очередь, SQL/open/I/O/decode/render, существующая correlation и cancellation, без изменений бизнес-результата/SQL patterns/защищённого DocumentEditingHostService.
- Если editor DB требует нового validation/configuration API — additive узкий adapter к действующему resolver, не вторую политику sources. Обычный startup/preflight всегда read-only; только explicit console Save может менять выбранный HKCU key.
- Не дать старым appsettings/CLI/global LoggerFactory levels отрезать полный file stream; маппинг UI settings с новыми контрактами Б. Не возвращать SQL log throttle30s: только notifications/display.

Б публикует versioned typed interface/protocol и pinned narrow handoff в docs/handoffs/management-console-01/. До его доступности закончить SingleInstance и собственный R2, не выдумывать публичный ABI и не добавлять reflection/stubs. Exact cross-branch контракт/перенос — через координатора; без merge/import moving refs. Подготовку consumer patch не выдавать за assembled validation; после разрешённого узкого переноса реализовать wiring и actual `DocView.exe --console` proof. Отсутствие integration на текущей отдельной ветке — INTEGRATION_PENDING, а не полный PASS.

Отчёт docs/audits/agent-a-single-instance-01-2026-10-10/report.md/json: exact source/product SHA/tree, legacy anchors, session/product identity, actual two-process/foreground evidence, отдельная матрица console entrypoint и instrumentation, зависимости/остатки. Обычный push своей ветки, без integration/main merge. R2 report отдельно.

## Дополнение 10.10.2026 14:54 МСК — SQL-команды

Пользователь добавил пятый пресет «Только SQL-команды». В существующем DataAccess executor подключить typed execution start/end records для всех фактических Text/StoredProcedure выполнений, а не только failures: исходный SQL CommandText/имя процедуры и значения параметров для обычной консоли, DS_*, CommandId/OperationId, клиентская длительность и result/error/cancel. Полный контракт и acceptance в разделе дополнения [задания Б](agent-b-management-console-2026-10-10.md). Б — records/display/file pipeline; А — existing executor hooks. Без повторного выполнения/чтения результатов или изменения SQL/server tracing. Значения параметров и исходный динамический CommandText передавать в тестовый console projection без маскирования; file/export projection сохраняет прежнюю защиту. Не применять irreversible common redaction перед разделением sinks. Полный файл и этот SQL-режим не подавляют разные выполнения30s UI throttler. Остальные задачи/ownership38/merge hold сохраняются.
