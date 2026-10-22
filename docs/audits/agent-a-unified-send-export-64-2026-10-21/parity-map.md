# А64 — карта исходного поведения общей формы

22.10.2026. Исследован read-only checkout `C:\docView_migration\docView_old`, commit `cda8bc4eb27e7c72189ed40781b1d10cbebf1537`. Это карта требований по фактическим исходникам и ресурсам; она сама по себе не подтверждает реализацию или визуальную приёмку новой формы. Итоговый статус и проверки должны фиксироваться в `report.md` после реализации.

## Компоновка и состояния

| Legacy элемент / действие | Общий / режимный | Основание в legacy | Требование к новой форме и проверка |
| --- | --- | --- | --- |
| Одна форма и одна коллекция документов | Общий | `Kesco.Lib.Win.Document/Dialogs/SendDocumentsFromArchiveDialog.cs:101–155`, одна private-конструкция с `SendType`; оба публичных конструктора передают в неё коллекцию | Один общий компонент/state; существующие входы Email/Disk ведут в него. Нельзя сохранить два самостоятельных тела формы. |
| Верхняя панель, дерево слева, вкладки справа | Общий | Там же `:160–263`: первое окно 800×600, верхний FlowLayoutPanel; vertical SplitContainer, оба minimum 75, divider 5; Panel1 — SelectImagesControl, Panel2 — TabControl | Общая композиция с деревом и редактором/режимной вкладкой; resize не создаёт пропадающие ярусы. Исходный splitter default 250 — `:465`. |
| Добавить документы; добавить файлы | Общий / Email | Там же `:107`, `:174–225`: AddDocuments всегда; AddFiles только Email; UseParametersToSave=false скрывает сохранение параметров | Штатный выбор с отдельной проверкой прав; добавление файлов не показывать в Disk без другого подтверждённого входа. |
| Редактирование | Общий | `SendDocumentsFromArchiveDialog.ru.resx`: `tabPageEditFiles.Text=Редактирование`; `:236`, `:591–610`: смена вкладки выбирает текущий документ, щелчок по вложению возвращает вкладку редактора | Фокус изображения отделён от включения в выпуск; переходы не теряют правки, параметры, порядок и имена. |
| Отправка / Выгрузка | Email / Disk | `:266–304`, ru resources: вкладка `Отправка` либо `Выгрузка`, остальные части формы общие | Режим задаётся исходной командой; дополнительный переключатель транспорта внутри формы не подтверждён. |
| Отправитель, адресаты, тема, вложения и форматированное тело | Email | `Controls/CreateEmailControl.cs:178–195`: row0 действие; From только при нескольких отправителях; To, Title, Attachments, HTML editor. `:238` LinkClicked запускает поиск контакта | Выбор адресата плюс ручной ввод; WYSIWYG, а не HTML-теги. Проверить типизированный адрес, найденный контакт, subject/body и реальные captured attachments. |
| Путь, причина, файлы | Disk | `Controls/CreateDownloadControl.cs:109–117`, `:149–195`: действие сверху; ссылка выбора пути плюс редактируемая строка; причина; коллекция файлов | Folder picker и ручной путь. Технические галочки NTFS/UNC и кнопки штатного cleanup в legacy не подтверждены. |
| Точные подписи | Режимный | ru resources: `От:`, `Кому...`, `Тема:`, `Вложения:`, `Отправить`; `Путь...`, `Причина:`, `Файлы:`, `Выгрузить`; общий заголовок `Отправка файлов` | Подписи и доступность соответствуют режиму; длинные строки не обрезают обязательные действия. |
| Включение / исключение | Общий | `Components/DocumentModelItemToSend.cs:152–175`: архив по ранее выбранному изображению и читаемости; local — читаемый файл. `Controls/SelectImagesControl.cs` AfterCheck/SetHaveToSendProperty | Tree selection не меняет Included. Возврат к изображению сохраняет ранее выбранный набор. |
| Порядок вложений | Общий | `Controls/AttachmentsCollectionControl.cs:171–183`, `:257–291`, `:338–363`: исходно сортировка по отображаемому имени, ручное перемещение выключает autoSort | Один и тот же захваченный порядок используется Email/Disk; не сортировать снова по архивным ID. |
| Связанные документы, отказанные документы | Общий | `SelectImagesControl.cs:507–587`, `:762–786`: отдельный выбор связанных, отдельная проверка прав, явный rejected список | Не добавлять связи рекурсивно; отказанные записи показывать, а не молча фильтровать. |

## Рабочая копия и активные команды редактора

`SendDocumentsFromArchiveDialog.cs:54–63` задаёт `ImageEditorControlSettings.All` без `CanDeletePages`, `CanAddExtraFiles`, `CanSetStamps`, `CanCrop`, `CanFlipPage`, `SavePageView`, `CanSelectPagesMultiple`. Значения перечисления проверены в `Kesco.Lib.Win.DocumentImageEditor/ImageEditorControlAbstract.cs:116–141`.

Остаются активными `ShowUndoRedo`, `CanScale`, `CanChangeFileName`, `UseViewTools`, `UseSaveTools`, `UseInfoTools`, `CanShiftPages`, `CanSetTiffAnnotations`, `ShowSaveStamps`, `CanSelectFragment`. Наличие флага выделения фрагмента не даёт основания добавлять отсутствующую команду crop/output fragment. Повороты и навигация предусмотрены ActionType/PageForward/PageBack/RotateL/RotateR. Существующие codec/fidelity ограничения сохраняются: активный элемент интерфейса обязан выполнять реальное действие либо заранее объяснять конкретную неподдерживаемую комбинацию.

`Controls/SendFromArchiveDialogImageEditor.cs:18–70` хранит модели в собственном кэше; изменение DocumentNameChosen обновляет CustomFileToSendName. Это рабочие копии отправки, а не изменение архивного оригинала или другого открытого редактора. Проверка должна поворачивать одну страницу, переключаться между изображениями, возвращаться и сравнивать реальные выходные bytes/геометрию.

`Dialogs/SendDocumentsFromArchiveDialog.cs:518–532` применяет выбранные параметры ко всем включённым `HaveToSend` изображениям через их отдельные модели. `States/ApplyChangesState.cs` и `Dialogs/ApplyChangesDialog.cs` в библиотеке редактора различают применение формата к документам и цвета/аннотаций/штампов к страницам/документам. Flags применения к страницам исходно true, к документам false. Поворот не является одним глобальным параметром всей пачки.

## Происхождение и выпуск

| Граница | Подтверждённый контракт |
| --- | --- |
| Archive / local | `Components/DocumentsCollection.cs`, `DocumentModelToSend.cs`, `DocumentModelItemToSend.cs`: настоящая архивная identity и зарегистрированный локальный файл — разные источники. Внутренняя private editing-копия не превращает архивное вложение в локальное для обхода аудита. |
| Права | Отдельные Email/Download права; private output edits не дают права изменить архив. Текущие MailWorkflow/DeliveryCoordinator/DiskOutputWorkflow и их fresh release guards сохраняются. |
| Имена | `DocumentModelItemToSend.cs:194–205`: auto name либо точное непустое custom name; non-main `_ImageIndex`; расширение берётся из выбранного/исходного формата. Не менять имя скрытым trim/rewrite. |
| Коллизии Disk | `CreateDownloadControl.cs:392–411`: исходно overwriteFiles=false и `_copy_N`. Существующая современная защита от гонок/ложного File.Exists success не откатывается. |
| Аудит | `CreateDownloadControl.cs:446–448`: LogDownload до выпуска архивного файла. Local не получает вымышленную архивную identity. Для Email сохраняется его собственный audit/intent/Unknown контракт. |
| Подготовка | Email и Disk получают одно и то же захваченное состояние изображения/параметров. Подготовка асинхронна, отменяема; artifact живёт до завершения потребителей и не освобождается при открытом transport. |

Исторические исследования используются как дополнение: `docs/features/document-output-planning/legacy-analysis.md`, `docs/features/document-output-disk/legacy-analysis.md`. Их ограничения не разрешают самостоятельно упростить композицию нового явного задания.

## Доступность реального legacy GUI на стенде

Compiled `Document.dll`, `DocumentImageEditorControl.dll` и `DocView.exe` присутствуют в `Kesco.App.Win.DocView/bin/Debug`. VM подтверждённо `PartOfDomain=false`, `WORKGROUP`.

22.10.2026 выполнена ограниченная попытка запуска настоящего legacy `DocView.exe` без аргументов. Перед запуском проверены настроенные серверы SQL: только localhost; работающий DocView отсутствовал. Использованы собственные временные каталог и процесс (PID 2308, start UTC ticks 639282556705757102). За 20 секунд процесс не завершился, но `Process.MainWindowHandle` остался нулевым. Вызов проверочного UI Automation с нулевым handle выдал `ArgumentException` самого стендового сценария. Это не доказательство ошибки продукта и не доказательство отсутствия принадлежащего процессу диалогового окна. Снимки форм Email/Disk не получены; визуальная parity с legacy не подтверждена. В finally остановлен только собственный процесс, общий GUI-стенд явно освобождён. Никакие команды отправки или сохранения не выполнялись.

Локальные сведения о владении процессом: `C:\docView_migration\artifacts\a64-current\legacy-reference\owned-context.json`. Сырой stdout остаётся вне Git: он может содержать строки подключения. Для повторной попытки следует перечислять только окна этого PID, а не считать `MainWindowHandle=0` окончательным диагнозом.

Email-конструктор `CreateEmailControl.SetupSenders` вызывает `DocumentEnvironment.AllAllowedMailBoxes`; реализация `DocumentEnvironment.cs:1217` делает LDAP DirectorySearcher.FindOne текущего домена. Загрузка геометрии формы использует `DocumentEnvironment.Layout`, который без инициализации явно выдаёт `layout not initialized` (`:832`). Это реальные внешние предпосылки старого UI, а не доказательство визуальной parity. Источник проблемного пользовательского TIFF и production-почта для проверки формы не нужны.

На момент этой карты визуальное сравнение с запущенной legacy-формой **ещё не выполнено**. Если безопасный изолированный запуск окажется доступен, его результат должен быть добавлен отдельно. Скриншоты новой WPF формы нельзя выдавать за снимки legacy. Проверки 150% с имитацией WM_DPICHANGED/масштаба должны быть помечены как simulated, пока настоящий DPI монитора не подтверждён.
