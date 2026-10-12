# Разбор пользовательских журналов 12.10.2026, 14:24 МСК

Координатор прочитал оба приложенных файла полностью как JSONL, сопоставил события и проверил относящийся к ним код на bc8b6f46dcee5fa99acac4f7fa9130a14a3e1f7f. Windows/GUI не запускался. Исходные журналы содержат raw данные; в Git публикуется только этот разбор без строк подключения, SQL payload, cookies и адресов реального окружения.

## Исходные данные и пределы

| Файл | Строки | Размер, bytes | SHA256 |
|---|---:|---:|---|
| docview(1).jsonl | 14395 | 16779568 | d1983e778be0052dcb731005cab8db7bd0632a4a3a7ccafb33aaf5d7471ff683 |
| docview_001.jsonl | 2058 | 2368784 | 6e38db19a53608e76248ba876689701aa0962a5b131e84e9dec7b1f9cca89e8b |

Итого16453 корректных JSON записей, ошибок разбора0. Один ApplicationInstanceId 28053fd1-23e0-429b-8d97-83f7b2b557f6, основной PID940; части последовательно охватывают **14:03:45–14:19:28 МСК** (в файлах UTC11:03:45–11:19:28).
60 Error,53 Warning,12980 Information,3360 Debug. Все Error/Warning находятся в первой части. Последняя запись не является подтверждением завершения приложения.
Startup version1.0.0.0 не устанавливает точный commit/package. Нельзя приписывать логи последней сборке только по времени. TIFF diagnostics показывают Native; worker fingerprint4BB790F3B6341CA719B1CC91FDBA1D5E3C2123C0C0B56B0A3B2B4875577ABC76.

## Электронные формы: подтверждённые события

169 записей с browser/electronic-form шаблонами. Все10 выборов engine — Legacy:8 document routes,2 workflow routes.
10 Navigate:7 completed,3 failed с TaskCanceledException. Длительности неуспешных20004/10171/5738ms. Последние две отмены **не доказанные timeout**: причина отмены не записана.

- Первая часть, строки2749–2752:14:10:38.279 Starting →14:10:58.279 Navigate failed,20004ms → resources released → Electronic form view failed BrowserProcessException. В OwnedBrowserProcess.SendAsync у команды Navigate стоит20s deadline; это сильное соответствие, но фактический trigger отсутствует в записи.
- Строки3727–3731:14:12:42.090 Loaded → Resize completed →14:12:52.090 EndOfStreamException, через9.999s. BrowserStart718ac677-2b18-4bde-a3eb-957807bea04c.
- Строки3790–3794:14:13:03.904 Loaded → Resize completed →14:13:13.902 EndOfStreamException, через9.999s. BrowserStart77507e9f-9be0-4145-a1ff-82ef06d33b45.
- Перед этими двумя EOF нет записанного Closed/успешного Close. В других lifecycle EOF появляется после штатного Close/Closed (например1443–1447,10893–10895), поэтому сам EndOfStreamException не равен установленному crash.

Пользователь сообщает исчезновение формы после самостоятельного подключения SignalR **после завершения загрузки страницы**. В логах нет событий подключения SignalR/выбранного транспорта; временна́я и причинная привязка EOF к нему не установлена. Не объявлять SignalR виновником и не лечить его отключением.

## Чего в диагностике форм не хватает

Наблюдаемые поля browser/form events: engine, address source, State/Code, тип команды, elapsed, ProcessId, OperationId; DocumentId есть на разрешении адреса, но не проходит единым контекстом всей сессии/команды.
Нет структурированных событий JS error, HTTP/resource failure, documentMode/compatMode, WebSocket/SignalR lifecycle, host exit code/reason, причины Abort/Clear/Dispose и cancellation owner/deadline. Host ProcessId и app ProcessId смешаны под одним именем в разных событиях.
В прочитанном коде OwnedBrowserProcess.DrainStderrAsync полностью выбрасывает stderr, исключения команд/VM часто логируются только по типу; LegacyHost.Main имеет catch без сохранения причины. ScriptErrorsSuppressed скрывает сообщения ошибок, не отключает JavaScript.
**Для установления причины новых отказов форм информации недостаточно. Расширение логирования обязательно по приложенному заданию.**

## Отказы TIFF/изображений — разные классы

17 Decoder refused и4 Existing stamp read failed. Не все случаи являются неисправностью TIFF-декодера.

| ImageId | Причина в журнале | Строки первой части |
|---|---|---|
|11300,11522|WangValues / DocumentValuesRejected / UnsupportedEncoding; CodePage0, Actual1|1582,1594,1773,1793;1890,1910|
|11424|WangEnvelope / EnvelopeRejected / InvalidLength; Expected196612 и Actual196612 одинаковы — текущая диагностика не объясняет нарушенный инвариант|2890,2910|
|11381,4744|SourceOpen / AccessDenied / UnauthorizedAccessException|2997,3017;4787|
|11260|SourceMetadata / ByteLengthMismatch:44442→45550 bytes|4887,4902|
|7907|SourceMetadata / ByteLengthMismatch:38650→37244 bytes|4992,5004|
|7999|SourceMetadata / ByteLengthMismatch:298220→300834 bytes|5097,5109|
|11389,10103|StampResult / BaseFileEvidenceRetainedAfterComposition|3279,3311;5383,5406|

Последний случай соответствует ранее известному противоречию: EditingWorkerTransport.StampComposition.cs возвращает composed PageFrame с SourceEvidence исходного файла вопреки комментарию; теперь есть пользовательское runtime evidence для двух ImageId. Это приоритетный read/render blocker, а не разрешение отключить stamp integrity.
AccessDenied требует проверки пути/прав обычного пользователя, не запуска от администратора. ByteLengthMismatch требует сверить source selection/metadata/file identity, не править БД и не снимать проверки автоматически.
Один Worker codec diagnostics пример(строка235): TiffDiagnostics записан как '[DocView.Imaging.Contracts.TiffRequestDiagnostics]' — содержимое DTO потеряно. Нужна явная проекция диагностических scalar полей, без общего разрешения сериализовать произвольные объекты.

## Следующее действие

А выполняет [дополнение](../../tasks/agent-a-legacy-interaction-followup-2026-10-12.md) в текущей ветке. Новые реальные отказы расширяют его scope на перечисленные TIFF read/render/stamp diagnostics; прежние запреты полного fidelity/replacement/fax/close122 сохраняются.
Оригиналы доступны координатору в upload/docview(1).jsonl и upload/docview_001.jsonl. Эти scratch пути не означают доступность файлов Windows-агенту. Агент использует таблицы/точные строки и совпадающие локальные журналы по hash; при отсутствии оригиналов не утверждает, что прочитал их. Работа по source/fixture/новой диагностике не блокируется.
