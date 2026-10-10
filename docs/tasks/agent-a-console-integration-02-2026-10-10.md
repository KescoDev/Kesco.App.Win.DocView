# A-CONSOLE-INTEGRATION-02 — завершить GUI + console на объединённой базе

ACTIVE revision39. Рабочая ветка **codex/agent-a-console-integration-2026-10-10**.
Объединённая продуктовая база: **4a4c73ca3ee0bc929a8a8fc46246e0438dde7207**, tree **5ae4f73cf2b2199fc3822f87361c7a7f97b5eaa1**.
Точные исходные handoffs: A c68077a705c84c8488f0d0fc767ad933b12b1333, B 9edfde933cc38ab9b625c869c9f449426f12ee5e. Теперь B typed modules находятся в рабочей базе: прежняя блокировка INTEGRATION_PENDING_B_TYPED_CONTRACT снята именно наличием кода. Источники не брать из moving refs.

Пользователь подтвердил B-вариант и поручил merge. [CONSOLE-GUI-LAUNCH-01](../features/management-console-launch.md): **public --console запускает обычный GUI плюс отдельную наблюдающую консоль**. При существующем primary — штатная активация/forwarding плюс консоль к нему, без второго основного экземпляра. Старое требование public offline-only отменено.

## Владение и порядок
Ты единственный исполнитель изменений объединённой базы в своей новой ветке. Б после компонентного handoff ожидает review и не правит этот scope параллельно. Разрешены необходимые изменения startup/composition/DataAccess producers и узкие изменения переданных B console/logging APIs для причинно необходимой совместимости/исправлений в этом задании. Не начинать другие новые features или широкий refactoring. Integration/main не писать; ordinary commit/push только новой A ветки. Сохранить local/untracked/protected/experiments, безопасный switch/worktree, no reset/clean/force/rebase.

Сначала собрать exact base и записать первый результат. Исправлять доказанные merge regressions, не притворяться, что базовая сборка уже проверена координатором. A/B builds были отдельными; combined Windows build/runtime пока не выполнены.

## 1. Настоящий entrypoint
- Использовать существующие ManagementConsoleLaunch.Parse / ManagementConsoleEntryPoint / ManagementDiagnosticHost и docs/handoffs/management-console-01/contract.md.
- После имеющихся native worker routes, до legacy parsing выделить public --console. Только exact private --management-console-observer делает ранний observer-only return; пользовательский --console продолжает standard application startup.
- ApplicationArguments сохранить, поддержанные legacy opendoc/search/UDC contracts не ломать; не передавать public --console дочернему observer и не запускать его рекурсивно.
- Избрать один primary SID/session/product до тяжёлого startup. При существующем primary — обычная активация/forwarding и запуск observer к нему; не создавать второй host/GUI/SQL runtime.
- Общий logger/host включить достаточно рано для startup diagnostics. Observer запускать независимо без ожидания выхода, GUI продолжает startup. Сбой запуска observer диагностировать, GUI не закрывать.
- Один owner transport/heartbeat/subscriptions/drain. Закрытие/Esc/Ctrl+C консоли не отменяет сохранение и не закрывает GUI. Dispatcher heartbeat асинхронен; транспорт остаётся доступным для диагностики зависшего GUI. GUI exit/disconnect показывается честно.

## 2. Реальные SQL и operation producers
- В existing SqlDatabaseExecutor и его фактических execution paths подключить IManagementDiagnostics/SqlCommandObservation. Уникальный CommandId на выполнение, один ID для Active и final; DS_*, OperationId, CommandType, текст/процедура, параметры и направление в соответствии с действующим CONSOLE-RAW-01, elapsed/outcome и rows только если реально известны.
- Не ограничиться main Query: инвентаризировать реально используемые query/nonquery/procedure/transaction/original/native paths. Отсутствующее покрытие перечислить; перед завершением закрыть доступные пути. Не повторять SQL/чтение результата ради метрик и не менять server-visible SQL patterns.
- Подключить open document/page display/save: queue, DB-open/roundtrip, file I/O, decode/transform, render/UI только где измерено. Monotonic elapsed, parent/correlation, cancellation/error; parallel spans не складывать.
- Не менять protected DocumentEditingHostService.cs; использовать доступные внешние границы/ports. Отсутствующие измерения не показывать как нули или реальные данные.
- File Trace..Critical сохраняется независимо от пяти пресетов/паузы; SQL UI30s не отсекает разные execution/file events. Console/file/export политики остаются действующими; не переопределять пользовательское направление в этом задании.
- Сохранить общий DesktopExceptionObserver/logger, диагностировать actual GUI/handled failures через ту же систему. Не делать второй независимый exception log.

## 3. Подключить оставшиеся shared UI contracts
Проверить docs/handoffs/non-fax-logic-09/r2-caption-and-view-contracts.md и B ui-completion-r2 a-handoff. B caption additions/typed print choice уже объединены. Применить только необходимое совместное wiring; не повторять старые семь menu patches (уже применены А).

Три editor-main popup failures в B evidence относятся к его отдельному old A source. На combined source проверить actual popup Escape и показать итог; не объявлять их автоматически новым дефектом и не скрывать настоящие failures. H03 synchronous/delayed WebSelection shutdown и H01 native print chooser affected smoke без физических output.

## 4. Приёмка настоящего exe
Обязательно actual compiled DocView.exe, shared source/binary hashes, bounded own-process supervisor:
1. Первый --console: один нормальный GUI, отдельный observer; действия в GUI появляются в консоли.
2. Второй --console / plain repeated launch: один primary, корректные activation/forwarding, отсутствие повторных business effects.
3. Observer exit/Esc/закрытие окна; GUI остаётся рабочим и операции продолжаются. GUI exit, restart, startup failure и потеря связи — finite cleanup, no recursion.
4. All five presets, SQL-only успешная/ошибочная/отменённая команда, детали/пауза/фильтр. Controlled fixtures проверяют реальные producer boundaries; не только PublishSql вручную в harness.
5. Документ открыть/сменить страницу/сохранить на разрешённых controlled ports: actual correlation/stages/duration; не simulator fallback в production composition.
6. Shared logger/SQL duplicate policy и file completeness unaffected checks; exception delivery и sink-loss distinction.
7. DB draft Save semantics и process environment editor из готового B-контракта сохраняются; проверять на fake/изолированных fixture, реальные настройки/credentials/production не менять.
8. SingleInstance видимое/свёрнутое/tray/race/crash/resume/copy-root affected matrix. Actual modal foreground выполнить при доступном owned foreground; другой SID/session и native DPI только при доступном окружении, иначе exact BLOCKED_ENV. Не обходить ОС foreign input/cleanup.
9. Аffected build/tests/GUI; нет полного suite/benchmark ради количества. Focused format без посторонних source changes. Сборка с предупреждениями честно фиксируется.

## Сохраняющиеся границы
Факсы paused, только прежний минимальный доказанный non-fax blocker; не C08-I1. ADR0007/source overwrite/HTML/native/domain/device decisions неизменны. SQL2008R2 patterns, schema/column checks OFF, full-page cache OFF, registry-first independent DS/no auto DS_buh. Legacy/submodules/main/tags/protected files read-only. Независимые synthetic namespaces без shared stand lock, cleanup только своих PID/starttime/session/дерева/TEMP.

## Сдача
docs/audits/agent-a-console-integration-02-2026-10-10/report.md и report.json.
Указать merge base, product SHA/tree, source/binary pins, actual commands/results/первые failures, выполненный --console startup flow, coverage SQL/operation hooks, resolved R2-CONSOLE-ENTRY / R2-CONSOLE-PRODUCERS и точные внешние gates. Component-only harness не заменяет assembled PASS. Никаких реальных credentials/raw console captures в Git.

После полного доступного выполнения ordinary push новой A ветки и handoff для review. Не merge обратно integration самостоятельно и не объявлять production readiness. Координатор проверит результат отдельно. Эта публикация задания сама не запускает внешний агентский процесс.
