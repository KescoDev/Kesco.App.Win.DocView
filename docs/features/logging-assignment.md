# Общий сбор логов — приоритетное задание 02.10.2026

Пользователь попросил сначала реализовать типовую схему сбора логов, затем
продолжить текущий B10. Это дополнение к фундаменту B00/B01 и сквозное требование
[migration-agent-plan](../migration-agent-plan.md), без смены порядка бизнес-миграции.

Исходная реализация: Infrastructure/JsonFileLoggerProvider — собственная очередь
256 JSON-строк, файл на запуск с отсечением после 16 MiB, минимальный Debug.
WPF/Program создаёт LoggerFactory; MainWindow дренирует при закрытии. Application
и DataAccess уже используют ILogger/scopes. Нет общей конфигурации уровней,
ротации/retention и обработки необработанных исключений. ExceptionType теряет
цепочку причин. Эти факты проверены в исходниках нового проекта; это техническое
расширение логирования, не изменение бизнес-семантики legacy.

Выполнить всю логику перед тестами:

1. Сохранить Microsoft ILogger в слоях. Общий Infrastructure provider на
   Serilog + Extensions.Logging + Sinks.File + Sinks.Async с открытыми лицензиями;
   без статического Log.Logger и отдельных файлов для каждой функции.
2. Ограниченная очередь с non-blocking overflow, JSON Lines, дневная/размерная
   ротация, общий retention, run/process/category/event/thread/correlation context.
   Конфигурация Logging/LogLevel в поставляемом JSON и явные env overrides.
   Некорректная конфигурация даёт безопасный warning/defaults, не обрывает бизнес.
3. Защитить structured properties/scopes и цепочку ошибок от raw exception
   messages, SQL/connection strings, tokens, document/page/message contents.
   Размер событий ограничить; неизвестные сложные объекты не сериализовать.
4. Ошибки приёмника/переполнение наблюдаемы, не маскируют исходную ошибку и не
   блокируют UI. Один owned off-UI drain, конечный shutdown deadline, без таймеров.
5. Startup/shutdown, startup failure и WPF/AppDomain/unobserved task errors
   собираются общим engine; Critical для fatal, Error для task failure. Не
   возобновлять аварийное окно как будто операция успешна. Документировать
   best-effort ограничения аварийного завершения процесса.
6. Добавить актуальное требование в AGENTS, архитектуру, docs/logging.md,
   README Infrastructure и notices/поставляемые лицензии. Новая бизнес-логика
   получает logger от общей composition; чистые Domain rules логирует use case.
7. Уточнение пользователя: production HTML error mail с полным стеком и цепочкой
   исключений. Общий engine → bounded async queue → MailKit SMTP/TLS; без legacy
   synchronous SMTP. Default Information, noisy system Warning, mail Error/Critical.
   Explicit Production + enabled + valid sender/recipients/host; password env only.
   HTML encoding, repeat/rate suppression, deadline/shutdown и локальный warning
   при ошибке отправки. Не отправлять реальные письма с тестового стенда.
   Сервер/ящик пока не предоставлены: настроить capability, проверить симулятором.

Приёмка после логики: level/category filters, correlation через async/provider,
все уровни, structured redaction/exception chain, rolling retention и несколько
запусков, overload/non-blocking failure, нормальный drain и timeout; solution
build и регрессия. Для не меняющей визуал схемы отдельная legacy-компоновка не
нужна; проверка startup/shutdown в существующем supervised demo GUI допустима
в тестовой фазе этого задания. B10 tests/GUI по-прежнему после всей логики B10.
После проверки — локальный коммит, сразу возврат к B10, без push.

Реализация logic/config/privacy/fatal hooks/production capability завершена.
Проверки 02.10.2026: 32 focused PASS; full regression with local SQL enabled
1166 PASS/0 SKIP до добавленного directory-failure теста, после него 32 focused
PASS. Supervised logging GUI: 5 checks/actual zero process exit, no error/fatal.
Real SMTP host/mailbox не предоставлены и не проверены. См. [контракт](../logging.md).
