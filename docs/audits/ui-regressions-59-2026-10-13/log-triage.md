# UI59 — разбор пользовательского лога, 13.10.2026

Источник: пользовательский `docview_ui_errors.jsonl`, SHA256 `72cf7273e3997e50f9c2fe446652ea7d01355ea15640c7e2f22d1f494e1936bf`. 2848 записей, 2623107 bytes; период 18:07:38–18:08:44 МСК (15:07:38–15:08:44 UTC). Уровни: Information1956, Debug679, Warning135, Error78. Raw log не помещать в Git: он содержит реальные URL, токены и данные. Ниже только техническое извлечение.

## Форма исчезает после загрузки

- Engine Legacy/MSHTML. Иконки owner small/big диагностируются успешно.
- 18:07:50.855 МСК: host Loaded, main document загрузился; navigation заняла около4419ms.
- 18:07:50.960: FrameNavigation `about:blank`, MainFrame=true, Denied.
- 18:07:50.961: FrameNavigation к `signalr/connect`, **transport=foreverFrame, clientProtocol=2.1**, MainFrame=true, Allowed.
- 18:07:50.996: DocumentNavigated того же streaming endpoint, **MainFrame=false**.
- 18:07:52.119: unexpected process exit, CloseRequested=false, exit **-2146233078 / 0x8013150A**, приблизительно через1.26s после Loaded.
- Затем host exited after load, EndOfStreamException/transport failure. StderrDrain: Captured=0;Discarded=0.

Подтверждён факт завершения subprocess. Нет основания объявлять его обычной сменой выбранного документа или штатным Clear. Различие MainFrame в последовательных событиях — конкретный путь для проверки COM frame identity/redirect policy, но не готовое доказательство причины. Код выхода сам по себе не устанавливает исключение/причину. В логе нет достаточного fatal stack браузерного subprocess.

Регрессионный fixture должен воспроизводить **classic SignalR foreverFrame**, streaming iframe после Loaded, включая служебный about:blank. Предыдущий ASP.NET Core JSON/WebSocket/polling proof этот транспорт не доказывает. Persistent connection создаёт сама форма после загрузки; оно не продлевает курсор ожидания.

## Изображения: отдельное наблюдение

25 PageStructuralFailure с PageCountMismatch; expected2/3/5/6/7/15/17/342, actual всегда1; backend Native. Это не25 независимых первопричин: несколько уровней пишут одну ошибку. Есть10 ThumbnailFailureAdmission, scope Image, ExplicitRefreshOrSourceChange. По имеющемуся фрагменту не доказано, неверна ли БД, выбранная копия или подсчёт страниц декодером; отсутствие доступного исходного файла не даёт объявлять его одностраничным или автоматически менять БД.

Для B59 navigation проверок учитывать ошибки/deferred completions и не превращать их в автоматический возврат selection либо бесконечные reload. Отдельная переработка TIFF backend и SQL в семь UI задач не включена; подтверждённый дефект декодера зафиксировать отдельным finding/handoff.

## Границы

Это source/log triage, не runtime воспроизведение координатором. Содержимого TIFF и полного browser fatal stack нет. По UI-геометрии и сканеру требования пользователя — самостоятельные acceptance criteria, обычный log их не подтверждает и не опровергает.
