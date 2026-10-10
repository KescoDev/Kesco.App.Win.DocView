## Дополнение 10.10.2026 14:54 МСК

Пятый экранный пресет **«Только SQL-команды»** показывает все реальные SQL выполнения, успешные и неуспешные, безопасный текст/процедуру, correlation, длительность и исход. Не путать с фильтром только SQL-ошибок. Command events сохраняются в полном файле при любом пресете; разные выполнения не подавлять UI notification throttle30s. Точный safe-text контракт и acceptance — [задание Б](tasks/agent-b-management-console-2026-10-10.md). Raw parameter values/credentials не разрешены, SQL patterns не меняются.

# Приоритет revision38 — LOG-FULL-FILE-01, 10.10.2026 14:46 МСК

Пользователь требует удобную детализацию человеческого вывода при полном файловом журнале для анализа агентом. [Задание и приёмка](tasks/agent-b-management-console-2026-10-10.md).

Файл получает все безопасные structured events Trace..Critical независимо от экранного пресета/категорий/фильтров/паузы/закрытия консоли. Старые global/category Information/Warning thresholds не отсекают файловые данные. Каждый фактический SQL failure сохраняется отдельно; **30s throttling ниже теперь относится только к notifications и человеческому отображению**, не файлу. Один уже зарегистрированный failure не дублировать через outer catch. Эта часть старого LOG-SQL-NOTIFY-01 явно заменена.

Секреты защищены всегда, документные/параметрические дампы не разрешены. Date/run partition, retention<=3 days, bounded async consumers/drain остаются; реальные потери/ошибки носителя обозначаются degraded/loss, без обещаний абсолютной сохранности. Б владеет logging pipeline/session/display, А startup и существующими SQL producers. Implementation acceptance ещё впереди.

---

# Логи и уведомления о SQL-ошибках — LOG-SQL-NOTIFY-01

Прямое требование пользователя09.10.2026 17:43 МСК. Обязательно для текущей разработки, конфигурации по умолчанию, поставки и приёмки. Ранее обязательная анонимизация, хранение14дней и общий файл нескольких запусков заменены правилами ниже.

## Параметры и значения по умолчанию

| Параметр | Default | Семантика |
| --- | --- | --- |
| Logging.DisableAnonymization | true | Анонимизация диагностических данных отключена |
| Logging.RetentionDays | 3 | Максимум3дня хранения; больше3 запрещено |
| SqlErrors.ShowNotifications | true | Показывать пользователю закрываемые SQL-уведомления |
| SQL duplicate interval | 30секунд | Одинаковую ошибку выводить/логировать не чаще1раза за30секунд |

Имена новых параметров здесь — единый контракт реализации, JSON/templates/parser/preflight/tests/runbook должны совпадать. Это новые logging settings, не переименование DS_user/DS_doc/DS_person/DS_buh. Если уже есть иной retention key, привести к одному документированному mapping без двух противоречивых источников истины. Defaults → JSON → env/CLI следуют существующему общему механизму; новые env/CLI aliases документировать и тестировать вместе, не изобретать разные варианты в модулях.

## Анонимизация

- При Logging.DisableAnonymization=true диагностические значения и сообщения ошибок сохраняются в читаемом виде без стирания/обезличивания только потому, что они содержат имена/пути/имена объектов БД или иные диагностические данные. Не оставлять скрытый ErasingRedactor/SafeLogState/SensitiveNames, который фактически анонимизирует данные вопреки флагу.
- При false включается прежняя политика classification/redaction для всех соответствующих sinks. Проверять оба режима и фактический результат, а не наличие switch.
- Аутентификационные секреты (password/token/private key) не выводятся независимо от флага. Полные connection strings с credentials не сериализовать; показывать назначение/legacy key подключения и диагностический контекст без секретов. Это защита секретов, не сохранение прежнего blanket запрета на читаемые диагностические данные.
- Флаг не означает автоматическую выгрузку содержимого документов/писем, SQL parameter values и произвольных объектов в лог. Существующие bounded structured logging, защита от log injection, HTML encoding, очереди/размеры и owned shutdown сохраняются.
- Общий ILogger pipeline один: применить выбранный режим последовательно к file/debug console/ошибочным reports, если соответствующий sink включён. Внешнюю отправку email этот флаг не включает; USER_DEFERRED/SMTP enable сохраняются. Не помещать полученные реальные журналы в Git/отчёты агентов.

## Дата, запуск и хранение

- Разделить журналы по локальной дате исходного события **и каждому запуску приложения**. Рекомендуемая структура: yyyy-MM-dd/<ApplicationInstanceId>/docview[-part].jsonl. ApplicationInstanceId уникален при каждом запуске; PID/время старта — metadata, один PID не identity.
- Ни два параллельных экземпляра, ни последовательные перезапуски не пишут в один файл. shared:true для общего файла разных запусков больше не соответствует контракту. Независимые workers внутри запуска имеют process/role identity и отдельные файлы при необходимости.
- При переходе полуночи новый день, тот же ApplicationInstanceId. Асинхронный flush относит событие к его исходной дате. Существующее size rolling внутри date/run допустимо.
- По умолчанию3дня и **жёсткий верхний предел3дня** для всех overrides. Значение выше3 не должно дать эффективное хранение4/14/30дней; отклонить/ограничить с понятным config issue. Поддержать меньший срок в разрешённом диапазоне1–3.
- Хранить максимум текущий и два предыдущих календарных дня; cleanup не должен оставлять журналы старше72часов при смене часов. Cleanup при запуске и переходе даты/rolling в длинном запуске, без необходимости перезапуска для ротации.
- Удалять только собственные маркированные log directories/files. Не удалять чужие файлы, reparse targets, пользовательские документы; обработать locked files/ACL без падения UI. Если очистка не удалась, честно диагностировать retention failure; невозможность удаления не объявлять успешно применённой ротацией.

## SQL-уведомления и повторные ошибки

- При SqlErrors.ShowNotifications=true (default) показывать пользователю ошибки установления/открытия соединения, выполнения команды/процедуры и timeouts подключения/выполнения. Ошибки async/background SQL тоже попадают в общий механизм. Добровольная пользовательская отмена не называется SQL timeout.
- Уведомление видно на экране и имеет кнопку закрытия. Предпочтительно немодальная панель/toast в принадлежащем приложению UI, без каскада blocking MessageBox, зависания worker или захвата чужого окна. Показ на UI Dispatcher через portable notification contract.
- Текст различает «не удалось подключиться», «ошибка выполнения», «истекло время ожидания»; содержит относящийся к операции DS_* key/контекст, код и понятное диагностическое сообщение с учётом выбранного режима отображения/защиты секретов. Не скрывать реальную SQL причину одним общим «операция не выполнена».
- При false SQL popup/panel не показывается; ошибки продолжают учитываться и логироваться по30-second policy. Logging.DisableAnonymization и ShowNotifications — независимые флаги.
- Кэш повторов существует только в памяти текущего запуска и сбрасывается при новом запуске. Первая ошибка данного вида показывается и записывается сразу.
- Одна и та же ошибка: fingerprint включает logical DB key/role, connection-vs-execution-vs-timeout, стабильный operation/command type, provider error number/state/class либо тип/HResult и нормализованную причину. Случайные OperationId/время/stack instance не должны превращать повтор в новую ошибку; разные базы/причины не объединять. Не хранить секреты/connection strings в ключе.
- Для каждого fingerprint — **не чаще одного показа и одной log-записи за30секунд**, включая concurrent calls и повторное логирование того же exception на разных слоях. Дедупликация выполняется до разветвления logger sinks; разные sinks могут получить один admitted event, но не повторное событие на каждую повторную ошибку.
- Закрытие уведомления не очищает cooldown. Повтор через5/29секунд не создаёт новый popup/log; повтор по достижении30секунд допускается. Если уведомление ещё открыто, можно обновить его/счётчик вместо создания второго; это не отменяет log throttling.
- Счётчик подавленных повторов можно включить в следующую разрешённую запись. Не писать отдельную строку на каждый suppressed event и не обходить лимит вторичными Error/Warning. Обычные диагностические события начала/окончания операций сохраняются, но не должны дублировать текст подавленной SQL-ошибки.
- «Каждые30секунд» означает допуск **нового поступившего повторения**, не бесконечный replay старой ошибки таймером после её исчезновения. При отсутствии новых ошибок повторных уведомлений/записей нет.
- Использовать монотонное время для интервала, thread-safe admission, bounded resources. Ограничение кэша не должно позволять вытеснить активный fingerprint и снова показать ту же ошибку раньше30секунд. Shutdown/close отменяет отложенный UI delivery и очищает session state.
- Ошибки logger/notification самого механизма не создают рекурсивных SQL popup/лог-штормов; исходная операция сохраняет свой success/failure/Unknown и recovery semantics.

## Приёмочные проверки

1. Флаги по умолчанию true; explicit false каждый независимо. Реальное readable diagnostic value при disabled anonymization; redaction при false; secrets не утекли в обоих режимах.
2. Два одновременных запуска, перезапуск с повторным PID и переход полуночи дают правильные date/run files; очередь не меняет дату события.
3. Retention1/3 и invalid4/14, startup/длинный запуск, locked/unowned/reparse files. Проверить очистку старше предела и honest failure.
4. Фальшивые clock/SQL ports: t=0 первыйshow/log, t=5/29 no duplicate, t=30 repeat allowed, t=31 suppressed; many concurrent identical failures → ровно1 admitted event. Новый run → сразу1. Другая DB/error → отдельное событие.
5. Close popup не сбрасывает30секунд; flagOFF → no popup, logging остаётся; нет новогоfailure → нет replay. Смены часов не сокращают cooldown.
6. Реальный supervised WPF показ/закрытие уведомления на синтетической connection/execution/timeout ошибке, UI отзывчив, multiple/background failures, shutdown с pending delivery; никакой настоящей отправки или записи в БД ради этой проверки.
7. Проверить, что common executor/outer catches не удваивают SQL error logs. Source/contract assertions отдельно от actual UI evidence, без full-suite rerun.

## Разделение исполнения

**А:** Logging configuration и defaults, redaction toggle в общем движке, day/run file layout/retention; portable session SQL-diagnostic admission/dedup service с30секундами и его contracts; WPF закрываемый notification presenter, settings/template/preflight/docs и focused tests. Основной B19/B20 scope сохраняется.

**Б:** SQL error classification и единая публикация события из DataAccess/executor/потребителей B01–B18; wiring в shared Program/MainWindow, устранение duplicate outer error logging, DB-key routing из DB-CONNECTIONS-LEGACY-01. Не писать второй throttler/logger, не менять параллельно А logging policy/presenter. Не проглатывать исходное exception/receipt.

DataAccess **configuration/factory** остаётся у А, executor SQL-error publication у Б. Контракт notification/admission сначала оформить typed handoff; если общий интерфейс ещё не опубликован — продолжать независимые части, описать требуемый seam без duplicate реализации. Локальные изменения сохранить; exact handoffs объединяет координатор, moving refs не импортировать.

Оба агента подтверждают LOG-SQL-NOTIFY-01 в следующем handoff: defaults, изменённые paths, actual checks, remaining gates. Это обязательное изменение требований по прямому поручению пользователя, не повод остановить основные задания. DB schema/column checksOFF, cacheOFF, independent invocation/no shared lock и ограничения внешних effects сохраняются.
