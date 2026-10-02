# Общий движок логирования DocView

`Program → LoggerFactory → JsonFileLoggerProvider → Serilog Async → File`.
Application, DataAccess, инфраструктурные адаптеры и контроллеры получают обычный
`ILogger` через composition. Domain не зависит от логирования. Новая мигрируемая
логика записывает начало, результат, длительность, отмену и безопасные ID; scope
`OperationId` сохраняется через await, вложенный `DatabaseOperationId` связывает БД.
Поля и уровни находятся в движке приложения, сообщения агента пишутся обычным языком.

## Локальный журнал

- По умолчанию `Information`; категории `Microsoft` и `System` — `Warning`.
  `Trace/Debug` включаются на время диагностики. Поддерживаются все стандартные
  уровни до `Critical` и `None`, правило наиболее длинного префикса категории.
- `appsettings.json/Logging` содержит уровни, размер файла 16 MiB, максимум
  14 файлов/14 дней, очередь 1024 события, deadline завершения 5 секунд.
  Только явные env overrides: `DOCVIEW_LOG_LEVEL`, `DOCVIEW_LOG_DIRECTORY`.
  Каталог должен быть абсолютным локальным путём. Неверные/избыточные/дублированные
  настройки дают безопасный код предупреждения и defaults, без вывода значений.
- Общие `docview-yyyyMMdd[_nnn].jsonl` ротируются по дню/размеру, retention действует
  между запусками. `shared:true` разрешает совместную запись нескольких экземпляров;
  `ApplicationInstanceId` и `ProcessId` различают их. UTC timestamp, SourceContext,
  EventId, ThreadId, correlation и безопасные Properties доступны в каждом событии.
- Producer не ждёт диск; переполнение отбрасывает события и увеличивает счётчик.
  Размер строки ограничен 64 KiB; formatter пишет только целую JSON-строку.
  `DroppedCount`, `WriteFailureCount`, `LastWriteError`, `ShutdownTimedOut` доступны
  владельцу. Последнее сообщение — только тип/код ошибки, без пути/содержимого.
  Недоступный каталог обнаруживается до показа WPF, учитывается как sink failure
  и не препятствует запуску; локальная запись остаётся недоступной до следующего
  запуска с рабочим каталогом. Нет бесконечного повтора или скрытого сетевого fallback.
- Неизвестные сложные объекты не сериализуются; чувствительные имена полей
  (пароли, tokens, connection strings, SQL, URLs, XML, contents, email/body) маскируются.
  Не более 32 исходных полей, 1024 символов на строку/шаблон, 8192 на значения.
  Локально сохраняются тип/цепочка/HResult и первые 16 методов стека.
  Запрещены интерполированные сообщения с данными: движок не может распознать
  персональные сведения, заранее встроенные разработчиком в буквальный шаблон.

## Production email

Дополнительная ветвь **того же** движка: Error/Critical → bounded queue16 →
`IErrorEmailTransport` → MailKit SMTP/TLS. По умолчанию выключена. Нужны одновременно
`DOCVIEW_ENVIRONMENT=Production`, `Logging.ErrorMail.Enabled=true` и валидные
Host/Port/Security/From/To. Разрешены `StartTls` (обычно 587) и `SslOnConnect`
(обычно 465), проверка сертификата штатная. До пяти адресатов без display names.
Никаких автоматических писем с обычного стенда.

Несекретный пример (оператор подставляет собственные адреса):

```json
"ErrorMail": {
  "Enabled": true, "Host": "smtp.example.org", "Port": 587,
  "Security": "StartTls", "From": "docview@example.org",
  "To": ["support@example.org"]
}
```

Для аутентификации только `DOCVIEW_ERROR_MAIL_USER` и
`DOCVIEW_ERROR_MAIL_PASSWORD`; значения не попадают в JSON/логи. Если оба отсутствуют,
возможен настроенный оператором TLS relay без аутентификации. Неполная пара — ошибка.

HTML содержит ReportId, UTC, версию, экземпляр/процесс, категорию, уровень,
EventId, безопасный шаблон/context и **полные method stacks всех inner exceptions**.
Каждое значение HTML-encoded; без скриптов, внешних изображений, вложений, документов
или копий файлов журналов. Raw exception.Message/Data и source file paths исключены:
ошибки драйверов могут содержать SQL/секреты. Это сознательная политика приватности,
не усечение стека. Если exception не передан, отчёт явно помечает стек точки
логирования; места обработки исключений передают объект через общий provider.
Отчёт более 256 KiB/256 исключений отвергается с локальным предупреждением.

Повтор категории/EventId/шаблона/типа исключения подавляется на 10 минут,
всего допускается три отчёта в минуту. Обе проверки событийные, без polling/timer.
Словарь максимум 128 записей. Все исходные Error/Critical остаются в локальном
журнале, даже когда email подавлен. Один consumer, 10 секунд на SMTP-попытку;
ошибка/timeout пишется локально как Warning и не запускает рекурсивное письмо.
Автоматического повторения нет: отсутствие SMTP acknowledgement не доказывает,
что письмо не доставлено. Счётчики sent/failed/suppressed/rejected доступны.

При штатном закрытии прекращается приём новых событий, email дренируется максимум
3 секунды и отменяется, затем off-UI закрывается файловый sink в общем deadline.
Некорректный адаптер, игнорирующий cancellation, не создаёт параллельных отправок:
его единственная оставшаяся задача наблюдается, consumer останавливается.
Очередь не является durable outbox; crash/FailFast/kill/полный диск могут потерять
события. Fatal UI error инициирует owned close с ненулевым exit code; AppDomain
termination логируется best effort, гарантии доставки при аварийном завершении нет.

## Проверка

Задание и порядок: [logging assignment](features/logging-assignment.md).
Unit/integration tests используют временные каталоги, заблокированный test sink,
управляемый clock и fake SMTP port. Реальный сервер/ящик ещё не предоставлены;
настоящая SMTP-доставка и production эксплуатация пока не проверены. Тесты не
отсылают реальные письма. Проверено 02.10.2026: 32 focused tests прошли; полный
regression run с DOCVIEW_TEST_SQL=1 — 1166 PASS/0 SKIP до последнего добавленного
directory-failure теста, затем обновлённые 32 focused PASS. Supervised
`tools/Test-DocViewLogging.ps1` — 5 checks, actual zero exit, startup/operation/drain
JSON events, без неожиданных ошибок/окон. Первый запуск во время полной suite
не уложился в startup deadline; второй выявил obsolete MetadataTab в сценарии.
Сценарий исправлен под существующую composition и прошёл; конечные deadlines
сохранены. Артефакты остаются в TEMP. Это проверка logging lifecycle, не приёмка B10.
