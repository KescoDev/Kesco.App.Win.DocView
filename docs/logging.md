> **Указание пользователя12.10.2026:** локальный файл Trace..Critical по умолчанию содержит исходные bounded значения (`Logging.DisableAnonymization=true`), включая SQL, параметры, подключение и ошибки. `false` явно включает защищённый режим. Export/email и console settings защищены независимо от локального файла. Каталог по умолчанию — `logs/<дата>/<запуск>/docview.jsonl` рядом с EXE; CLI/environment override сохраняет приоритет. Старые отчёты подтверждают только собственные SHA.

Управляющая консоль имеет [единый экран фильтров](features/management-console/filters.md).
`2 Логи → F → 2` показывает все ошибки. `F → 5 → K → T → Q → Enter` задаёт пересечение
SQL-ошибок, фактического подключения, строгого `>N` клиентского времени и подстроки
SQL/имени процедуры. Набор7 — медленные завершённые SQL. Source/importance/presentation
независимы, условия идут до свёртки; R сохраняет только формат. Raw search не пишется
в version2 settings или именованные наборы. Connection identity — opaque GUID от
DS/effective provider configuration до password redaction, без изменений Persist
Security Info/registry/SQL patterns. Error/Timeout producer теперь пишет Error,
Cancelled — Information. SQL source включает command3101 и existing failure1095
без выдуманных текстов/метрик при отказе до dispatch. Фильтры observer не уменьшают файл.

# Общий движок логирования DocView

`Program → LoggerFactory → JsonFileLoggerProvider → Serilog Async → File`.
Application, DataAccess, инфраструктурные адаптеры и ViewModels получают обычный
`ILogger` через composition. Domain не зависит от логирования. Новая мигрируемая
логика записывает начало, результат, длительность, отмену и безопасные ID; scope
`OperationId` сохраняется через await, вложенный `DatabaseOperationId` связывает БД.
Поля и уровни находятся в движке приложения, сообщения агента пишутся обычным языком.

## Локальный журнал

- Файл принимает все события `Trace..Critical`, включая Microsoft/System,
  успешные SQL-команды и каждую отдельную неудачную попытку. Экранные пресеты,
  фильтры, pause и старые level overrides не уменьшают файл. `None` означает
  отсутствие самого события в API, а не выключение файлового consumer.
- Default корень журнала — `AppContext.BaseDirectory`, непосредственно рядом
  с основным exe, независимо от текущего каталога и будущей single-file упаковки.
  `appsettings.json/Logging` содержит уровни, размер части 16 MiB, хранение
  3 календарных дня включая сегодня (допустимы1–3, верхний предел72ч), очередь 1024 события, deadline завершения 5 секунд.
  `RetainedFileCount=null` сохраняет все части каждого оставленного дня;
  `FileSizeLimitBytes=null` явно отключает размерное разделение.
  Env overrides: `DOCVIEW_LOG_LEVEL`, `DOCVIEW_LOG_DIRECTORY`, `DOCVIEW_LOG_DISABLE_ANONYMIZATION`, `DOCVIEW_LOG_RETENTION_DAYS`; SQL UI flag — `DOCVIEW_SQL_SHOW_NOTIFICATIONS`.
  Каталог должен быть абсолютным локальным путём. Неверные/избыточные/дублированные
  настройки дают безопасный код предупреждения и defaults, без вывода значений.
- Независимые `yyyy-MM-dd/<ApplicationInstanceId>/docview[_nnn].jsonl` разделяются по размеру внутри каталога дня,
  retention действует между запусками. Дата — локальная дата исходного события,
  поэтому очередь, пересёкшая полночь, не переносит старые события в новый день.
  `shared:false`: каждый новый запуск получает отдельный GUID-каталог/файл;
  `ApplicationInstanceId` и `ProcessId` различают их. UTC timestamp, SourceContext,
  EventId, ThreadId, correlation и безопасные Properties доступны в каждом событии.
- Producer не ждёт диск; переполнение отбрасывает события и увеличивает счётчик.
  Размер строки ограничен 64 KiB; formatter пишет только целую JSON-строку.
  `DroppedCount`, `WriteFailureCount`, `LastWriteError`, `ShutdownTimedOut` доступны
  владельцу. Последнее сообщение — только тип/код ошибки, без пути/содержимого.
  Недоступный каталог обнаруживается до показа WPF, учитывается как sink failure
  и не препятствует запуску. После восстановления каталога следующий event повторно
  открывает собственный sink и записывает `CollectorGap` перед обычным событием.
  Счётчики потерь сохраняются: потерянные события не восстанавливаются. Нет фонового
  replay, бесконечного повтора или скрытого сетевого fallback.
  Cleanup запускается при startup/смене дня/size trigger, без UI-таймера. Только dated directories
  с `.docview-log-day` и GUID-run `.docview-log-run` markers; удаляются известные docview JSONL parts,
  каталог удаляется только пустым, нерекурсивно. Неизвестные файлы/подкаталоги,
  unowned directories и reparse points сохраняются. Scan ограничен 4096 каталогами
  и 65536 файлами за проход, safe failure/limit counter при невозможности cleanup.
- В anonymized режиме неизвестные поля маскируются; сложные объекты не сериализуются в обоих режимах. Обязательный
  фильтр чувствительных имён полей
  (password/pwd/passphrase, tokens/cookies, private keys, connection strings, contents/SQL parameters/body) действует в обоих режимах; остальные diagnostic names/paths читаемы при default DisableAnonymization=true.
  Не более 32 исходных полей, 1024 символов на строку/шаблон, 8192 на значения.
  Локально сохраняются тип/цепочка/HResult и первые 16 методов стека.
  Запрещены интерполированные сообщения с данными: движок не может распознать
  персональные сведения, заранее встроенные разработчиком в буквальный шаблон.

## Параметры основного exe

Текущий default Logging.DisableAnonymization=true сохраняет bounded diagnostic
paths/names/reasons. False включает closed protected mapping для classified и
неизвестных values в file/email/export. Общий factory использует NullRedactorProvider,
чтобы сохранить оригинал до разделения потоков: final SafeLogState защищает
file/email, отдельная raw projection обслуживает обычный `--console`.
Известный pooled JustInTimeRedactor материализуется в bounded
span до возврата в producer pool. Произвольные объекты не сериализуются. Секретные
поля, password/token/cookie/private-key assignments, full connection strings и
неявные document/SQL-parameter payloads исключены из file/email/export независимо от флага.
На текущем этапе отладки обычный `--console` показывает исходные значения без маски,
включая параметры, полную строку подключения и исключение. Управляющие символы
обратимо отображаются как `\\uXXXX`, обратная косая черта как `\\\\`; ANSI из данных
не выполняется. Техническое усечение обозначается явно. Скрытого raw-файла нет.

Logging.RetentionDays default3, hard1–3; optional env
DOCVIEW_LOG_DISABLE_ANONYMIZATION / DOCVIEW_LOG_RETENTION_DAYS.
SqlErrors.ShowNotifications defaulttrue, independent env
DOCVIEW_SQL_SHOW_NOTIFICATIONS. Общий SqlDiagnosticSession записывает каждую
отдельную SQL-ошибку до admission; одинаковое UI-уведомление допускает раз за30секунд
monotonic time, thread-safe/bounded/no active eviction,
no replay timer. Owned SqlErrorNotificationPresenter показывает закрываемое
немодальное окно на Dispatcher и отменяет queued delivery при shutdown. Текущие
executor/background hooks и shared composition подключает А по pinned handoff Б;
повторный outer catch уже зарегистрированного события не создаёт вторую копию.
Подробный [typed handoff](features/b19-b20/new-mandatory-contracts-handoff.md).

```powershell
.\DocView.Presentation.Wpf.exe --full-page-cache false --log-directory "D:\DocViewLogs" --log-level Warning --debug-console
```

`--full-page-cache true|false`, `--log-directory <absolute local path>`,
`--log-level Trace|Debug|Information|Warning|Error|Critical|None` принимают значение
отдельным аргументом либо `--name=value`. `--debug-console` — флаг без значения.
Приоритет defaults → JSON → env → CLI. Дубликат/неверное/отсутствующее значение
завершает запуск с exit 2 до WPF/БД; stderr содержит только фиксированный issue code.
Категорийные overrides сохранены. Cache UI переключатель не добавляется.

Старый `--debug-console` — отдельная bounded async ветвь общего provider; Debug и выше,
независимо от полного файла Trace..Critical. Она получает **те же очищенные
данные**, что файл. Это прежний совместимый вывод, а не новая управляющая
консоль `--console`. Trace в старый вывод не включается. Созданная консоль
принадлежит процессу; existing attached console не меняет режим/владельца. QuickEdit
отключается только в собственной консоли. Нельзя закрывать её крестиком для штатного
закрытия DocView: Windows может завершить присоединённый процесс. Закрывать основное
окно, чтобы выполнить bounded drain. `ConsoleAvailable`, `ConsoleDroppedCount`,
`ConsoleWriteFailureCount` позволяют отличить terminal failures от файловых.
Заблокированная консоль не задерживает UI или независимый файловый consumer;
оставшийся после shutdown deadline drain остаётся наблюдаемым.

## Управляющая консоль

`DocView.exe --console` — обычный полноценный запуск WPF/компонентов и параллельное
окно сервисного меню для ручных GUI-сценариев. Отдельный внутренний процесс
наблюдателя не повторяет инициализацию WPF/SQL; публичный флаг не заменяет GUI.
Компоненты Б реализованы; dispatch основного exe и producer hooks подключает А.
До фактической проверки собранного exe статус — **INTEGRATION_PENDING**.
[Руководство](features/management-console/README.md),
[контракт подключения](handoffs/management-console-01/contract.md).

Пять экранных пресетов: Кратко, Обычно, Подробно, Всё, Только SQL-команды.
Файл от них не зависит. SQL-пресет группирует start/end одной команды по CommandId,
но сохраняет разные повторные/параллельные выполнения. Live-ring ограничен1024
events по умолчанию (`Logging.ConsoleQueueCapacity`,1–8192), observer history4096;
sequence gap обозначает потерю истории наблюдателя, а не файлового журнала.
Файловая async очередь1024 (`QueueCapacity`) не ждёт UI/терминал и не семплируется;
переполнение/IO-failure явно учитываются. Неполный журнал нельзя объявлять полным.

Raw console capture:48properties,12000символов общего бюджета,8192на значение,
передача одной записи в bounded256KiB frame; технический предел виден в detail.
SID+SessionId проверяются на обеих сторонах pipe,8одновременных observers, deadline5с.
Отключение/пауза/выход наблюдателя не отменяют resident и не останавливают файл.
Настройки сохраняют только структурированные фильтры; поиск/компонент/DS draft
остаются в памяти и не создают plaintext cache исходных значений.

Тестовая x64 single-file поставка с общим private runtime проверена на этой VM:
[структура и фактические GUI/runtime проверки](deployment-stand.md). B20 сохраняет
отдельные ImagingWorker/BrowserHost/CEF deployment units. Путь к журналам не использует
Assembly.Location/extraction directory: [официальный контракт .NET](https://learn.microsoft.com/en-us/dotnet/core/deploying/single-file/overview).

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

HTML формируется исходным `Kesco.Lib.Win.Log/Letter.xslt`, встроенным как
`DocView.LegacyErrorLetter.xslt`: Verdana, бордовые заголовки, CommonInfo,
отдельная таблица каждой причины и жёлтые блоки полного стека. Источник —
`docView_old/Kesco.Lib.Win.Log/Letter.xslt`, SHA-256
`B80D4C56DFA1AB0A82C8069D498A27C3191CE9F5DB42D49D471D22E8FF18D32F`.
Subject сохраняет legacy `Error [DocView]component:message` (Critical имеет
отдельный префикс), удаляет управляющие символы и ограничен 254 символами.
Применяется только встроенный доверенный XSLT без script/document()/внешнего
resolver. Это общий формат всех категорий проекта, через существующий provider
и SMTP transport, без отдельного сборщика B13/B14.

Письмо содержит ReportId, UTC, версию, экземпляр/процесс, категорию, уровень,
EventId, безопасный шаблон/context и **полные method stacks всех inner exceptions**.
Каждое значение HTML-encoded; без скриптов, внешних изображений, вложений, документов
или копий файлов журналов. Raw exception.Message/Data и source file paths исключены:
ошибки драйверов могут содержать SQL/секреты. Это сознательная политика приватности,
не усечение стека. Если exception не передан, отчёт явно помечает стек точки
логирования; места обработки исключений передают объект через общий provider.
Отчёт более 256 KiB/256 исключений отвергается с локальным предупреждением.

## Корреляция Save и archive output

`DiagnosticOperationScope` в Application переносит исходный `OperationId` через
await в уже существующий ILogger pipeline. Запись или ошибка sink не меняет
исход операции и владение cleanup. Поля содержат только проверенные GUID,
числовые IDs реально подтверждённых объектов и закрытые коды этапов/результатов.
GUID `ItemId` — идентификатор элемента плана, не EWS ItemId.

| События | Наблюдение |
| --- | --- |
| 2301–2303, 2317–2319 | durable Save phase, исход/отказ/неожиданная ошибка, действие Save/Recover/ContinueCompletion, подтверждённые archive/document/image IDs и completion flags |
| 2340–2347 | Download batch, source/destination preparation, последняя проверка прав, publication, cleanup, результаты каждого элемента включая пропущенные, recovery с исходным OperationId |
| 2360–2363 | native StageTemp/VerifyTemp/InspectCanonical/ReleaseOwned, длительность/отмена/отказ и безопасная причина |
| 2370–2374 | native capture, оригинальный Download audit с actual LogId, marked output, Print review/preview/prepare/render и отказ |
| 2380–2382, 2390–2394 | native mail Send/Reconcile с исходным OperationId; EWS request GUID, исходная операция, HTTP status, закрытый protocol issue, безопасный стек/отказ |

Неожиданные исключения передаются общему provider объектом: в локальном журнале
безопасные type/HResult/method frames; в production письме полная цепочка safe
method stacks. Raw Message/Data, SQL, адреса/URL, имена, пути, причины выдачи,
контент документов/писем не записываются даже при Debug.

Для отладки включать `--log-level Information` (при необходимости `Debug`) и
`--log-directory <absolute local directory>`. Нужна полная цепочка JSONL за
проблемный запуск, а не последняя строка: отбирать по ApplicationInstanceId,
ProcessId и OperationId, затем вложенному DatabaseOperationId. Уровень Warning
скрывает последовательность успешных фаз. Проверять также dropped/write-failure
счётчики: отсутствие строки при потерях не означает отсутствие действия.

Лог не заменяет durable journal, read-only reconciliation и фактическую проверку
серверного/файлового результата. После lost reply статус Unknown сохраняется;
одна строка dispatch не доказывает commit, получение письма или физическую печать.
Реальные EWS/SMTP и оборудование проверяются в рабочем тестовом домене по решению
пользователя; здесь выполнены mock transport/privacy tests и native Print preview
без отправки/изменения бизнес-аудита.

## Native EWS: конфигурация для рабочего тестового домена

Это отдельный прикладной EWS transport; письмо об ошибках общего движка по-прежнему
использует SMTP и original Kesco.Log HTML. Native EWS включается только через
`DOCVIEW_EWS_ENABLED=1`; обязательны `DOCVIEW_EWS_ENDPOINT` (HTTPS без userinfo/query),
`DOCVIEW_EWS_MAILBOX`, `DOCVIEW_EWS_SENT_FOLDER_ID`, `DOCVIEW_EWS_FOLDER_IDS`
(реальные IDs, включая Sent, разделитель `|`) и `DOCVIEW_EWS_SENDERS`
(заранее разрешённые SMTP addresses, разделитель `|`). Folder display names не
заменяют IDs. `DOCVIEW_EWS_SERVER_VERSION` — Exchange2010_SP1 по умолчанию либо
Exchange2013. `DOCVIEW_EWS_RESPONSES_ENABLED=1` включает controlled Reply/Forward
из подтверждённой переписки по DIV-144. Windows credentials/TLS штатные, redirects,
certificate bypass, primary-address mutation и автоматические send retries отсутствуют.
При отсутствующей конфигурации команды отключены; при enabled malformed scope —
явный безопасный отказ до сетевого запроса, без demo fallback.

Для разбора EWS ошибки нужны OperationId и вложенные RequestId/Operation/HTTP status/
protocol issue. Незнакомый ResponseCode классифицируется Unknown; MessageText,
SOAP, opaque mailbox/message/folder IDs и внешние исключительные сообщения запрещены.
HTTP200 не означает успешный EWS response или принятую отправку. UID reconciliation
после перезапуска использует original protected audit metadata текущего Windows
пользователя и только исходные LogEmail IDs. Не удалять эти journals для retry.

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

Дополнение 03.10.2026 verified: full SQL-stand regression 1445 PASS / 0 FAIL /
0 SKIP; Release build без warnings/errors, focused format verified. Classified
redaction (включая параметр `Operation`), unknown scopes/fields, direct provider
без factory, all sinks и typed runtime schema проверены. Daily directories /
size parts/shared startup/14-day safe retention/day transition и blocked console /
independent disk/finite drain проверены. Supervised logging GUI — 10 checks PASS,
CLI priority/cache/console/actual exit 0, main screenshot reviewed; source Native
PDF/TIFF GUI — PASS, compressed 116737622 bytes / 200 pages, two cache hits и
bounded lazy visuals, source hashes unchanged. Подробные artifacts и исправленная
asynchronous test readiness: [assignment](features/logging-assignment.md).
Реальная SMTP-доставка и production эксплуатация не проверены. Ранняя stand
single-file/private-runtime публикация не заменяет production acceptance B20.
### Native fax source diagnostics

Events2400/2401 observe Capture/OpenPreparedSource/ReleaseCapture with closed outcome,
elapsed time and internal capture RequestId. During B13 preparation the original
save OperationId scope remains intact. Actual dependency exceptions enter the same
safe stack/error-letter pipeline; expected refusal/cancellation is Warning.
Source names, folder paths, sender/recipient defaults and document hashes are not
diagnostic fields. CaptureService logs actual unexpected causes before translating
them to its closed application issue. Information level is sufficient to locate
capture/preparation/release failure; a phase log does not establish DB commit.

Events2320 and2313/2316 retain safe actual causes for creation/default reads,
required finalization and optional follow-ups. Unexpected faults enter Error/support
mail before conversion to closed application issues; expected refusal/cancel stays
Warning. Confirmed native IDs and completed groups remain on the original receipt.

NativePrintProcess has an additive optional ILogger argument. Production Print/WIA
composition passes the common factory. Events2410–2413 show internal RequestId,
original Intent/OperationId, closed driver stage/issue, numeric HRESULT/job ID and
elapsed time, including actual transport/owned cleanup cause before conversion.
No printer/device label, executable/pipe/source path or command payload is logged.
Numeric JobId is an explicitly reviewed spooler identifier; it proves neither
physical printing nor UDC completion. Existing dispatch/cancel/cleanup semantics
and bounded isolated STA worker remain unchanged.

### File sharing and finished-resource diagnostics (B, 08.10.2026)

The common sanitizer extracts numeric Windows causes from up to16 nested exceptions:
`ExceptionHResults`, `WindowsErrorCode`, `WindowsErrorCodes`, and `FileSharingIssue`
(`SharingViolation`=32 / `LockViolation`=33). Access denied remains code5 and is not
mislabelled as sharing. Extraction never reads Message/Data/path text. The same safe
context appears in the unchanged original Kesco.Log error-letter layout.

Events2420/2421 identify UDC held-source inspect/review/release under the original
intent. Events2422–2424 correlate finished acquire/transfer/stream-close/hold-release
with internal RequestId and opaque artifact ItemId, even when later cleanup has no
parent scope. The acquire event retains its original OperationId. A consumer failure
still exposes only the existing safe public exception; logging does not weaken the
one-shot transfer, read sharing, immutable seal, or independent cleanup retry.

Event2425 captures actual local disk publication failures before result translation:
OpenStaging, ReadFinishedSource, FlushStaging, CloseStaging, PinStaging, PublishTarget,
ReleasePublication. Native/archive and local desktop compositions supply the same
project logger. OperationId + ItemId identify the attempt without a document filename.

Private source/native-output, archive-stage and owned-cleanup IPC replies carry an
optional validated numeric HRESULT_FROM_WIN32 only on errors. They carry no remote
exception message/path/stack and no new success authority. An old absent field stays
compatible; malformed or success-plus-failure evidence is rejected. Parent events2363,
2426/2427 preserve sharing/ACL cause before safe UI/refusal translation. These events
contain the local receiver stack, not a claim of obtaining the worker's original stack.
Preparation/annotations/groups/stamps use nested RequestId instead of replacing the
parent Save/Download OperationId. Real ReOpenFile failures retain GetLastWin32Error.

Diagnose by original OperationId, then Step/ItemId/RequestId and numeric cause. A
SharingViolation alone cannot identify a foreign process; the application never
claims an external lock owner or terminates another process. Do not broaden FileShare
or repeat Save/audit/send to bypass it. Explicit cleanup retries release only retained
owned resources; read-only verification can resume after the blocker is closed.

### Durable UDC job and Return diagnostics

Events2430/2431 report original UDC capture/dispatch/observed-job persistence,
read-only reconciliation and retained adapter cleanup under actual submitted
OperationId. Failure before driver entry is distinct from Unknown after the
dispatch barrier. A metadata/receipt failure after submission never grants replay.
Events2432/2433 identify callback phases ValidateCallback, ReadProfile,
ValidateProfile, ReadJob, ValidateCompletedJob, OpenOriginal, InspectTiff and
BindVersion, with closed IssueCode and safe actual cause. Original filenames,
queue names, callback paths, request fingerprints and metadata contents are absent.
Events2434–2436 identify native Return refusal, admission/recovery and resource
release; a cleanup failure retains the original owner. Existing common provider,
Windows sharing classification and original Kesco.Log letter apply unchanged.
Collect the original operation across job, callback, held source and B13 events.
Missing-job/completion evidence is not inferred from a TIFF filename or queue
disappearance. ReturnStarted with no original B13 journal remains unresolved;
support must not reprint, re-audit or resubmit that intent to conceal the gap.

### Final B13/B14 entry, fax-mail and close coverage

Event2437 retains an actual safe optional UDC navigation cause after confirmed Save;
the committed receipt is preserved. Events2438/2439 cover fax-mail source capture,
fresh facts, protected intent/preparation, finished hold and resource-only close.
Events2440/2441 report established EWS acceptance followed by original fax mark
outcome/failure; event2442 records the actual dependency cause at ReadCurrent or
OriginalUpdate before its closed mark state. These events never authorize resend.
Numeric FaxId is explicitly allowed alongside OperationId/RequestId/ItemId; neither
fax filename/folder nor addressing or body is allowed.

Event2443 reports OpenSave/OpenRendition/OpenRecovery entry failure. Event2444 records
local incoming/fax OpenReady kernel sharing/ACL causes before Busy/Unavailable.
Its operation/source GUID identifies the owned attempt; it cannot identify the
foreign process holding a lock. The isolated network incoming protocol still has
closed remote refusal evidence, not an original remote exception stack. Event2445
covers native fax OpenMail/CloseOriginal failure. CleanupRequired keeps committed
identities and retains resource owners. Events2446/2447 pass actual B13 owned-window
close/presentation causes through the same sanitizer; existing operation correlation
is retained, and no presentation flow or retry policy changes.

Information shows ordinary phases; Warning covers closed expected refusal/retained
cleanup, Error covers unexpected entry/source/transport causes. Diagnose the first
failed phase and numeric HResult/Win32 cause, then verify the original journal and
IDs. A later successful explicit cleanup is not another business dispatch. Actual
Error emails use the unchanged legacy Kesco.Log XSLT and project-wide safe context;
SMTP delivery and external EWS remain user-deferred on the current stand.

