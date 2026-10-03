# ADR 0005: общий сбор логов и production error email

Решение 02.10.2026, по запросу пользователя. Существующий custom JSON writer
не обеспечивал межзапусковую ротацию, настройки уровней, retention и fatal hooks.

Сохраняем стандартный Microsoft ILogger во всех слоях; единственный Infrastructure
provider использует Serilog + Extensions.Logging + File + Async. Все компоненты
закреплены по версии, Apache-2.0. Альтернатива — расширять собственный writer;
штатные sinks дают поддерживаемую ротацию/retention и bounded non-blocking collection.
Обёртка до Serilog отвечает только за приватность, limits и единое владение.

Email: стандартный MailKit SMTP/TLS (MIT), один bounded consumer с event-based
dedup/rate/deadlines. Рассмотрен Serilog.Sinks.Email: его transport контракт не
передаёт CancellationToken, что мешает принятому конечному desktop shutdown.
Не пишем свой SMTP и не используем синхронный legacy mail. Небольшая очередь
обеспечивает lifecycle/политику допуска; библиотека реализует SMTP/TLS/MIME.
Официальные источники: [Async](https://github.com/serilog/serilog-sinks-async),
[File](https://github.com/serilog/serilog-sinks-file),
[Email](https://github.com/serilog/serilog-sinks-email),
[MailKit](https://github.com/jstedfast/MailKit).

Production defaults Information, system Warning, mail Error/Critical. Отправка
отключена без явной production-конфигурации. Полные method stacks/inner chains
сохраняются без raw exception messages/Data/source paths; HTML encoded, без
вложений/PII/документов. Почтовые сбои остаются локальными, без retry/recursion.
Нет global static logger, отдельных pipeline на feature, polling, durable outbox
или гарантии доставки при crash. См. [контракт](../logging.md).

Дополнение 03.10.2026 по окончательным указаниям пользователя: default корень
рядом с host exe (`AppContext.BaseDirectory`, single-file совместимый API),
подкаталоги локальных дней `yyyy-MM-dd`, стандартная size rotation 16 MiB,
retention 14 календарных дней без ограничения количества частей по умолчанию.
Рассмотрены файлы с датой в одном каталоге; пользователь предпочёл дневные папки,
поэтому небольшой routing adapter держит один стандартный File logger на consumer
и чистит только marked expired directories/reserved parts. Без recursive delete,
перехода через junction, таймера или дополнительной файловой очереди. Старые журналы
из предыдущей схемы не импортируются/не удаляются автоматически.

Launch overrides JSON/env/CLI и отдельный Debug console consumer сохраняют общую
sanitization policy и независимый файловый threshold. Консоль открывается явно,
не вмешивается в родительский terminal и имеет bounded queue/drop/deadline counters.
Пауза терминала не блокирует producers/file consumer. Windows allocation/режим
только в Infrastructure, без WPF/WinForms в переносимых контрактах.
