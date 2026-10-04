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

## Дополнение 03.10.2026: exe, дневной файл и диагностика запуска

Перед возвратом к B12 выполнить всё дополнение, затем тесты/конечный GUI:

1. Default каталог — непосредственно `AppContext.BaseDirectory`, рядом с exe;
   этот контракт работает и для будущего self-contained single-file host.
   Последнее уточнение пользователя заменяет один файл в день: подкаталоги
   `yyyy-MM-dd`, внутри общие `docview[_nnn].jsonl`, разделение по 16 MiB.
   Несколько запусков/экземпляров дописывают в общий журнал дня. Retention 14
   календарных дней, все части за эти дни сохраняются по умолчанию. Cleanup при
   открытии/смене дня, без таймера, только owned dated directories/известные файлы,
   без recursive delete, без удаления чужих файлов/папок и перехода через junction.
   `FileSizeLimitBytes=null` явно отключает размерную ротацию, если нужно.
2. Строго разобрать `--full-page-cache true|false`, `--log-directory <absolute
   local path>`, `--log-level <standard .NET level>`, `--debug-console`; поддержать
   также `--name=value` для параметров со значением. Приоритет defaults → JSON →
   env → CLI. Дубликат/пустое/некорректное значение — безопасный код и exit 2
   до запуска WPF/БД; не печатать raw arguments. Сохранить действующие demo flags.
3. По `--debug-console` открыть собственную Windows console до WPF, либо писать
   в уже присоединённую консоль без изменения её режима/владения. Debug и выше
   проходят общий sanitizer, отдельную bounded nonblocking очередь; файл сохраняет
   свою level/category policy. Консольные failures/drops наблюдаемы отдельно;
   paused/blocked sink не задерживает producers и независимый файловый consumer.
4. Отразить effective startup policy безопасными полями; кэш только внутренний
   JSON/env/CLI флаг. Недоступный exe каталог не вызывает скрытой смены пути:
   failure counter и optional console warning, переопределение доступно оператору.
5. Обновить AGENTS/config/README/контракт. Self-contained публикация всего продукта
   относится к B20: нынешние browser/imaging workers и native файлы остаются
   отдельными deployment units. Не объявлять проверенную single-file поставку.

Приёмка: default location/14-day/day-directory/size rotation, calendar переход,
shared append/safe retention, parsing/precedence/rejection без утечки, console Debug vs file
Warning, sanitizer обоих sinks, независимый overflow/finite drain; supervised
GUI с реальными launch flags/console, cache CLI против env, actual process exit.
Уточнение пользователя: обычный production запуск не выводит чувствительные
данные. Все file/console/mail каналы сохраняют общую policy: запрет raw secrets,
credentials/connection strings, документов/сообщений, персональных имён/адресов/
телефонов и raw exception messages. Расширить named structured redaction и
проверить её при Information и диагностическом Debug; safe IDs остаются доступны.
Новая обязательная policy по запросу пользователя: запрет считать SensitiveNames
основой защиты. Ввести .NET classification/standard redaction + typed LoggerMessage
с фиксированными templates; reviewed разрешённые поля/типы, неизвестное маскировать
по умолчанию. Microsoft.Extensions.Compliance.Abstractions/Redaction и
Microsoft.Extensions.Telemetry поддерживают AddRedaction/EnableRedaction.
Typed classified values редактируются до enqueue/sinks; финальный sanitizer
не должен раскрывать исходные classified values и остаётся защитой для старых
ILogger call sites/scopes. Ревизия source call sites запрещает dynamic templates,
raw exception text/SQL/contents. Тесты renamed/unknown fields, scopes, classified
values, file/console/mail и perf без отключения privacy в Debug. Новый safe field
contract документировать; отсутствие классификации не означает public.
Статус дополнения: реализовано, StandVerified 03.10.2026. Final full SQL-stand
regression 1445 PASS / 0 FAIL / 0 SKIP, Release build 0 warnings/errors,
focused format + verify. До поправки asynchronous test readiness было
1444 PASS / 1 FAIL; isolated retry PASS. DocumentLazyPanelTests теперь ожидает
событие exact new owner после immediate command revocation, а не синхронное
завершение отдельной очереди; продуктовая логика не менялась.

Standard compliance contracts: four focused PASS (включая direct-provider bypass
защиту), ранее 58 focused logger/mail/architecture PASS, далее все включены в
1445-test regression; результаты не складываются как разные тесты.
Supervised logging GUI 10 checks PASS, effective CLI против env, actual WPF/
diagnostic console creation/drain/exit 0. Artifact directory только TEMP:
`docview-logging-ui-c6d36b788bfb4762be947b9915390c51`; main checkpoint просмотрен.
Первые два конечных GUI запуска обнаружили ошибку сценария: первый HWND был
консолью, elevated console title имел префикс. Выбор WPF по AutomationId/process
и собственной консоли по class/exact PID title suffix исправлен; deadlines
сохранены, чужие окна не активируются. Реальная SQL/native preview regression:
`docview-native-content-ui-ebac24de480649fa9fd2239323d95c44`, PDF repeat cache hits 2,
TIFF 116737622 bytes / 200 pages / 9 realized containers, hashes unchanged,
actual app/worker exit 0. SMTP simulated; single-file distribution/production
stand parity на момент этого historical run не проверены. Поздняя stand x64
single-file/private-runtime публикация подтверждена отдельно в
[deployment ledger](../deployment-stand.md), без production parity.

Проверки 02.10.2026: 32 focused PASS; full regression with local SQL enabled
1166 PASS/0 SKIP до добавленного directory-failure теста, после него 32 focused
PASS. Supervised logging GUI: 5 checks/actual zero process exit, no error/fatal.
Real SMTP host/mailbox не предоставлены и не проверены. См. [контракт](../logging.md).
