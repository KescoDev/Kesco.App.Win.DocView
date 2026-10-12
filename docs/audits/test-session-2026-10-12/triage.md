# Разбор пользовательского запуска 12.10.2026

Статус: CONFIRMED_FAILURES / ROOT_CAUSES_PARTIAL, не исправлено. Источник — предоставленный пользователем docview.jsonl, SHA256 feb0b4955231561b3f7f0f02c438c92ae79d060f73663801016b7f999cdbe225; 6970443 bytes, 6002 JSON events, malformed0. Исходный файл содержит реальные connection/SQL/parameter values и остаётся вне Git; не копировать его в отчёты/публичные bundles.

Период 10:10:22.037–10:14:26.092 МСК (UTC07:10:22–07:14:26). Один app instance; 4749 Information,1207 Debug,6 Warning,39 Error,1 Fatal. Это 39 записей, не 39 независимых дефектов. Код для сопоставления: integration2e29048fc6258d677e62ab3001f1d99f5736d17b. Лог сообщает Version1.0.0.0 и Native TIFF diagnostics, но не source SHA/полные binary hashes; exact deployed build не доказан.

## INC48-1 — аварийное завершение UI, приоритет P0, А

Строка5997,10:14:25.842 МСК, Event1003 UnhandledUiFailure: ArgumentNullException, parameter item. Цепь: DataGridAutomationPeer.CreateItemAutomationPeer → ItemsControlAutomationPeer.GetChildrenCore → DataGridAutomationPeer.GetChildrenCore → AutomationPeer.ValidateConnected → RaisePropertyChangedEvent → ToggleButtonAutomationPeer.RaiseToggleStatePropertyChangedEvent → ToggleButton.OnIsCheckedChanged → BindingExpression.TransferValue.

Затем ApplicationShutdownStarted, resource drain131ms, collector dropped0/writeFailures0. Исключение UI вызвало намеренный общий shutdown. Это не признак установленного memory leak, не SQL timeout и не прежний B45-CLOSE-122.
MainWindow.CreateDocumentGrid создаёт DataGrid с virtualized rows/columns и checkbox IsRead. Это конкретный candidate, а не доказательство, что null пришёл именно из ItemsSource или именно этой таблицы; возможен transient peer/container lifecycle. Определить реальную таблицу/коллекцию/момент refresh/read-state, не просто отключить accessibility или проглотить все Dispatcher exceptions.

## INC48-2 — неподдержанные аннотации, P1, Б

Шесть Content error events (три пары Page/SourcePage): строки533/542,1792/1801,5270/5279.
Корреляция через OperationId и SQL parameter identity:
- document3862335/image11183;
- document3862805/image11300 (повторное открытие).
ProcessPageRenderer отображает worker UnsupportedContent общей фразой об аннотациях TIFF/формах PDF. Native backend наблюдался в этом запуске. Это не устанавливает конкретный Wang tag/type/font/encoding, повреждение файла либо общий дефект C libtiff. Нужны actual readonly source bytes или минимальный воспроизводимый annotation stream и точный worker refusal.
Wang envelope/value/raster readers имеют explicit unsupported paths; прежний успешный synthetic bitmap proof не покрывает реальные документы.

## INC48-3 — DB-штампы не загружаются, P1, Б

Шесть Warning и шесть Content errors: document3863920/image11389 (две пары), document3864004/image11671 (одна пара). Warning строки413/441/1233/1264/5965/5975: Stamp.ComposePage, InvalidDataException.
DocumentStampOverlayService.Run пишет только type и заменяет exception новым DocumentContentException без inner. Поэтому исходная причина утрачена. Возможные места: metadata/signature equality, appearance bytes/limits/change, validation результата compositor. Нельзя выбрать одно по этому логу.
Это отдельный DB overlay path, не синоним встроенных Wang annotations. Не скрывать штампы и не объявлять такую картинку полноценным исправленным отображением.

## INC48-4 — проверка соответствия файла БД, P1 triage, Б

Три Content errors строки1350/1354/1402, document3862793/image11303. Сообщение ProcessPageRenderer соответствует IntegrityViolation. Из одного сообщения нельзя установить: неверная archive copy, outdated metadata, page count/size/format mismatch, либо ошибка клиентской проверки.
Сопоставить readonly DB facts и actual file/worker measurements. Не отключать проверку и не менять БД/исходные документы ради PASS.

## INC48-5 — электронная форма не доходит до navigation, P1, А

В логе0 Content.ElectronicForm queries и0 electronic-form/browser navigation events. Единственный web event: selection listener deferred/no configured port; listener выбора лиц/сотрудников сам по себе не доказывает причину отказа просмотра.
В актуальном SqlDocumentContentReader.ReadFormAsync уже читается ТипыДокументов.URL.
Но WebFormConfiguration.FromEnvironment берёт origins исключительно из DOCVIEW_WEB_ALLOWED_ORIGINS, empty disables navigation. ElectronicFormViewModel.ApplyAsync при origins.Count==0 возвращает status до вызова navigation.ResolveAsync/чтения URL. ElectronicFormNavigationPolicy затем требует origin в allowlist, default browser Chromium; IE-compatible mapping отдельный.
Это подтверждённая кодом дополнительная конфигурационная преграда; что именно сработало в данном запуске (empty origins, electronic variant не выбран/не создан, другая composition) требует runtime trace. Пользователь прямо указывает URL в таблице и legacy как источник expected behavior. Не смешивать просмотр с незавершённой HTML-печатью.

## Достоверность и дальнейшие действия

Windows здесь не запускался; это разбор attached log и опубликованного source. Предыдущее ACCEPTED_SCOPED не было production acceptance; реальные failures выявили пробелы прежних synthetic/stand proofs. Приоритетное исправление и regression обязательны.
Missing inputs для точного reproduction: deployed source/binary manifest, readonly copies проблемных TIFF, для формы один document/type example и наблюдаемый UI status/config. Сначала исполнители используют уже доступные им данные; при отсутствии доступа дают один конкретный запрос, не выдумывают файлы/URL/metadata. В Git только допустимые безопасные metadata/hashes/repro commands, без исходного лога/реальных документов/connection strings.


## Дополнение пользователя 12.10.2026 10:42 МСК — INC48-6…9

Пользователь сообщил отсутствие иконок главного дерева, избыток кнопок страниц, несохранение нового документа из PDF с диска и уход приложения за другие окна после закрытия поиска. Источник — сообщение пользователя; самостоятельный Windows repro не выполнен.
image(9).png доступен и просмотрен, несмотря на исходное уведомление об ошибке чтения: это только фрагмент page toolbar. Код fa5cb966 подтверждает текстовый TreeViewItem.Header без icon template и пять page action buttons First/Previous/Go/Next/Last. Нельзя по фрагменту оценить остальное окно.
В активном search пути Owner устанавливается, закрытие асинхронно отключает child и дожидается drain; явного возврата активации в просмотренном пути нет. Причина focus loss пока не установлена.
В предыдущем docview.jsonl не найден коррелированный Save/Import/Acquisition/Output operation trace для нового PDF. Нельзя ни объяснить отказ, ни заключить, что сохранения не было. Нужен маршрут пользователя и лог соответствующего запуска/времени; сначала использовать доступные агентам fixtures. [Задание и непересекающийся scope](../../tasks/test-session-followup-2026-10-12.md).
