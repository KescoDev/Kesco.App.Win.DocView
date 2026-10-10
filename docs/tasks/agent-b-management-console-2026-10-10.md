# B-MANAGEMENT-CONSOLE-01 — консоль обслуживания и полный файловый журнал

Назначено пользователем 10.10.2026 14:46 МСК. ACTIVE ADDENDUM revision38.
Ветка: **codex/agent-b-legacy-ui-polish-2026-10-10**.
Это дополнение к B-UI-COMPLETE-R2: незавершённые H01/H02/H03, styling/localization/accessibility/evidence не отменены. Сначала закрыть аварийное H03 и текущий незавершённый безопасный этап, затем выполнять этот пакет. Merge запрещён; факсы paused, кроме прежнего минимального blocker-fix у А.

Обязательные источники: AGENTS.md revision38; [ownership38](non-fax-completion-r2-ownership-2026-10-10.json); [SingleInstance](../features/single-instance-requirements.md); [новые правила логов](../logging-sql-notification-requirements.md); [БД](../database-connection-requirements.md). Архитектура .NET10/C#, portable contracts, Windows adapters; без XAML и GUI waits. Выбор TUI-библиотеки — по существующим правилам зависимостей, не вводить внешний сервис.

## 1. Запуск, жизненный цикл и меню

Публичный запуск: `DocView.exe --console`. Тот же поставляемый exe, отдельный процесс обслуживания, без запуска WPF/бизнес-сервисов/соединений БД. Режим разбирается до обычного single-instance forwarding. Работающий основной экземпляр не активируется вместо консоли. Старый `--debug-console` остаётся совместимым режимом диагностического вывода; документировать различие.

В production один основной DocView на SID+SessionId. Консоль подключается только к нему через аутентифицированный локальный канал; при отсутствии — офлайн-меню (сохранённые логи, конфигурация, явная проверка подключения). Никакого поиска чужих сеансов. Список экземпляров/PID нужен лишь для явных изолированных test contexts, не для нескольких production-копий. Несколько наблюдателей допустимы с ограничением ресурсов; изменения настроек защищены от перезаписи параллельным редактором. Разрыв канала не закрывает GUI и не отменяет его операции.

Меню:
1. Состояние: версия, PID/start time, время работы, активные операции, CPU/память, workers/очереди, heartbeat UI и диагностического канала.
2. Логи: live и сохранённые файлы, фильтры и раскрытие события.
3. Монитор операций «Torch»: активные операции, этапы и статистика.
4. Подключения к БД: просмотр источников, редактирование, явный test/save.
5. Настройки отображения/диагностики: пресеты и фильтры, здоровье сборщика.
6. Отчёт: безопасный snapshot и выбранный диапазон журналов/измерений.
0. Выход только из консоли.

Стрелки/Enter и цифры; Esc возвращает родительское меню, в корне предлагает выход. Esc из live view отписывает наблюдателя, не останавливает бизнес-операцию. Черновик редактирования при выходе: сохранить/отбросить/остаться. Ctrl+C и закрытие окна консоли также завершают только её owned tasks. Поддержать resize, небольшой терминал, Unicode RU, отсутствие color/redirected IO: понятный конечный режим без busy-loop. Строки данных не исполняют ANSI/control-последовательности.

## 2. Читаемые логи — основной приоритет пользователя

Четыре экранных пресета, переключаемые одной клавишей и через меню:
- **Кратко**: ошибки/предупреждения и итоговые пользовательские операции; успешный результат в одну строку, повторы свёрнуты со счётчиком.
- **Обычно** (default): начало/результат операций, длительность и значимые этапы; технический шум скрыт.
- **Подробно**: Debug, этапы, безопасные свойства; стеки раскрываются по выбору.
- **Всё**: все собранные уровни включая Trace, со скроллом/виртуализацией; без принудительного раскрытия каждой структуры.

Пресет не равен только уровню ILogger: использовать EventId/category/operation metadata для смысловой сводки, не парсить локализованные сообщения как API. Ошибки по умолчанию видимы во всех пресетах. Фильтры: уровни, компоненты (SQL/изображения/файлы/UI/startup), OperationId, интервал, текст, только медленнее порога. Активные ограничения всегда видны, есть «Сбросить фильтры». Поиск — безопасный bounded plain text; regex необязателен. Enter раскрывает полное безопасное событие, свойства, stack и связанные записи операции. Пауза замораживает экран, а не сбор. Прокрутка не скачет обратно без команды «К последним».

Пользовательские пресеты/фильтры сохранять в отдельной per-user настройке консоли, применяются сразу и НЕ меняют файл, уведомления или исходные бизнес-настройки. Указывать число скрытых/свёрнутых событий отдельно от реально потерянных. Фильтрация и группировка работают одинаково при live/readback.

**Файл — полный структурированный поток безопасных событий Trace..Critical**, независимо от пресета, фильтра, pause, наличия/закрытия/скорости консоли. Проверить admission во всех слоях: LoggerFactory/provider IsEnabled/Serilog MinimumLevel/category rules и sink; прежние Default=Information, Microsoft/System=Warning и Trace exclusion не должны молча отрезать данные. Старые --log-level/DOCVIEW_LOG_LEVEL/JSON overrides не имеют права уменьшать полноту файла: сохранить совместимость парсинга и явно документировать их новое назначение для отображения, либо выдавать понятное уведомление об устаревшей настройке; не молча игнорировать.

Не заменять полный поток экранной сводкой. Сохранять timestamp, level, EventId, category, process/instance, OperationId/parent, этапы, duration/result, безопасный exception context и свойства. Не превращать полноту в дамп документов, SQL parameter values, токенов/паролей/cookies/полных connection strings. Существующий DisableAnonymization и обязательная защита секретов остаются.

**SQL:** прежние 30 секунд оставить для пользовательских уведомлений и свёрнутого человеческого вывода. Каждое реальное повторное SQL-событие записывать в файл отдельно до UI throttle, с безопасным fingerprint и correlation. Повторный outer catch того же уже зарегистрированного события не создаёт ещё одну копию; разные неудачные попытки с одним fingerprint не теряются. No replay/retry SQL. Обновить SqlDiagnosticSession, SqlDiagnosticLogging и тесты; прежнее подавление файловых повторов отменено последним требованием пользователя.

Единый ILogger pipeline, раздельные bounded consumers; медленная консоль не блокирует запись/GUI. Файловый поток не семплировать и не отбрасывать штатно ради читаемости. Сохранить date/run partition, size rolling, retention <=3 дня, finite drain. При disk-full/ACL/перегрузке/аварии невозможно обещать абсолютную сохранность: показывать явный degraded status и loss counters, сохранять gap/health marker после восстановления, не объявлять такой журнал полным. Не скрывать существующий drop-on-full под новой вывеской; документировать политику и подтвердить отсутствие потерь в расчётной нагрузке. Не вводить бесконечную память/очередь или синхронный flush на UI.

## 3. Монитор операций

Переиспользовать DiagnosticOperationScope/OperationId и добавить typed наблюдение. Не вычислять метрики из уже отфильтрованного/дедуплицированного текста. Первые полностью инструментированные сценарии: открытие документа, отображение/смена страницы, сохранение. Очередь, connection-open/SQL roundtrip, file I/O, decode/transform, render/UI — только где реально измерены.

Активный список: операция, correlation, стадия, elapsed, состояние. Завершённые: duration, success/error/cancel; count/mean/max/p95 за выбранное ограниченное окно; МБ/с или страниц/с только с реальными объёмами. Монотонные часы для длительностей; wall clock для отметок. Parallel spans не складывать; client SQL duration не называть server execution time; missing/uninstrumented показывать честно.

Pause/reset/filter/drill-down/save measurement. Reset очищает только статистику наблюдателя, не file log. Bounded ring/window, CPU/memory sampling с обоснованной частотой, тест накладных расходов без широкого benchmark. Никаких тестовых записей в production БД и автоматического повторного запуска бизнес-операций.

## 4. Редактор подключений

Точные независимые DS_user/DS_doc/DS_person/DS_buh; действующий resolver registry-first остаётся авторитетным. Показывать источник, сервер/базу/тип auth; секреты маскированы, не сериализуются в report/log. Редактирование по полям плюс опциональный ввод полной строки со скрытием секретов; прочие keywords не потерять. Черновик -> локальная валидация -> явный тест выбранного подключения -> diff -> сохранить. Тест необязателен для сохранения синтаксически допустимого черновика; недоступный сервер не должен вынуждать менять credentials.

Запись только по явному Save в HKCU текущего пользователя, с указанием общего scope Kesco. Для Environment показать, что сохраняем override в HKCU; не менять process/system/user environment автоматически. Перед записью проверить, что исходное значение не изменено извне, иначе конфликт с reload/review; не затирать чужую правку. Сохранять только выбранный ключ; не делать plaintext backup с секретом. Применение после перезапуска основного приложения, без автоматического restart/горячей смены БД.

Тест — ограниченное по времени явное подключение к выбранному draft, без DDL/schema checks/write и каскадных probes. DS_buh не проверять автоматически; запрет реальных внешних прогонов агентом сохраняется, acceptance на fake/разрешённом fixture. Офлайн-режим работает без валидных DS. Редактор/Windows writer — отдельный adapter, без второй политики разрешения источников. Изменения существующего DataAccess resolver согласуются с А exact handoff.

## 5. Владение и интеграция с А

Твой исключительный scope по ownership38: Application/Logging, Infrastructure/Logging, новые ManagementConsole roots, выделенные logging tests и собственные docs/tools. Сохранять внешние APIs либо additive compatibility adapters, чтобы ветка А продолжала собираться. Email delivery scope не расширять. Existing Program.cs/Program.Startup.cs/StartupCommandLine/WindowsLaunchIpc/MainWindow/business producers/DataAccess остаются А.

В начале опубликовать узкий typed контракт консоли/диагностического host, shutdown/subscription и протокол подключения: docs/handoffs/management-console-01/contract.md, exact files/commit. Это промежуточный контракт, не финальная сдача. Б реализует и проверяет свои реальные production components через собственный isolated harness; А отвечает за раннюю диспетчеризацию --console в основном exe, server lifetime и точки измерения в принадлежащих ему workflows. Не писать Program параллельно и не внедрять reflection/dynamic stubs для обхода отсутствующего контракта.

Для cross-branch wiring — exact additive handoff координатору с минимальным patch для A-owned файлов; перенос конкретного проверенного контракта координируется отдельно, без merge веток/импорта moving refs. Продолжать независимые части. Полная приёмка --console в поставляемом exe требует actual assembled entrypoint proof; если ещё нет A wiring, статус INTEGRATION_PENDING, не «готово». Это не разрешение вернуть прежние H01/H02/H03 как unapplied patches — их Б исправляет непосредственно у себя.

## 6. Приёмка и отчёт

Affected build и проверки на synthetic controlled inputs:
- Каждый пресет/фильтр/пауза/закрытие/slow consumer меняют экран, но детерминированный набор Trace..Critical/EventIds с повторами целиком найден в JSONL; отдельные SQL failures сохранены при одном UI notification за30с.
- Console disconnect/crash/Esc/root exit не останавливают resident/сохранение; resident exit даёт офлайн-состояние и finite cleanup.
- Нет GUI/SQL-startup в offline console; лишние/конфликтующие flags дают понятную ошибку.
- Секреты-маркеры отсутствуют во всех sinks/export/errors и Git; control characters не управляют терминалом.
- Queue pressure/disk failure/degraded recovery/drain/rotation/retention проверены отдельно, неполный лог маркируется.
- DB draft cancel/no-change/conflict/save только выбранного ключа, прочие keywords/DS неизменны; нет автоматического DS_buh, environment writes или hot reload.
- Monotonic timings, nested/parallel/cancel/failure, bounded statistics; actual open/page/save correlation сдаёт А по интеграционному дополнению.
- Actual TUI клавиатура/Esc/resize, readable обычный экран; native запуск и SingleInstance matrix в связке с А — только с exact evidence.

Отчёт docs/audits/agent-b-management-console-01-2026-10-10/report.md + report.json: product/source/tree, changed files, commands/results, logging loss policy, measured overhead, coverage menu, integration status, остатки, точный handoff А. Документация пользователя в docs/features/management-console/, настройки/пример запуска в docs/logging.md. Реальные логи и credentials не коммитить. R2 UI-report отдельный, прежние evidence не переписывать. Обычный push своей ветки; затем review, без merge/integration push.
