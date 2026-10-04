# B12 — подключение WPF-редактора

Acceptance correction: waiting for already accepted editor commands during leave
must observe the caller's close/navigation deadline. A cancelled wait does not
dispose their owner, discard the draft, or claim their effects were rolled back;
the commands remain owned/observed until completion. Restore the interactive
close state so a later explicit attempt can review the final draft.

Продолжение [основного задания](document-editing-assignment.md) после
[инвентаризации логики](document-editing-logic-inventory.md). Это задание visual
pass; его выполнение не означает завершение B12. Новые acceptance tests/GUI
пишутся после подключения всей перечисленной визуальной части.

## Источники и компоновка

Legacy `Kesco.Lib.Win.DocumentImageEditor/DocumentImageEditorControl.cs`,
`InitializeComponent:887–1194`: верхняя строка document/output format и
page colour/annotations/stamps/Apply; следующая строка undo/redo, thumbnails,
previous/page number/next, scale/zoom, rotate/flip, multiple selection/fragment.
Ниже — информация/прогресс, слева миниатюры со splitter, справа большая страница.
Контекстное меню страницы содержит marker/frame/text/note и операции выделения.
Сохранить эти группы и порядок примерно на80%; main window maximized/25% left
pane preference не менять. PrepareOutput обозначать подготовкой файла,
**не** сохранением в архив: подтверждённый commit/dirty checkpoint — B13.

Стили заметок: отдельные legacy EditText/Note/Marker/Frame dialogs, включая цвет,
opacity, font и толщину; отображение/группы — исходный annotation workflow.
Использовать portable detached dialog/interaction state, без 500ms timer.
Иконки — allowlisted PNG pack resources через новый WPF Image для каждого
элемента; не подключать resx/serialized resources или legacy UI assemblies.

## Последовательность реализации

1. **Lifetime и dirty prompt.** Один Core host на весь desktop runtime,
   созданный на Dispatcher context; окна получают borrowed view lease.
   IEditingDraftInteraction возвращает Cancel/Discard/Save только после закрытия
   реально показанного owned окна. Close/Esc/deadline = Cancel. До B13 Save
   недоступен, подготовка файла не разрешает закрытие dirty draft. Shutdown
   собирает решения до начала необратимого teardown; отказ оставляет приложение
   и ресурсы доступными. Дедупликация окон учитывает exact origin/revision.
2. **Основная поверхность.** Верхние группы команд, статус/error/busy, слева
   recycled pixel-scroll ListBox и splitter, справа ScrollViewer с одним Image
   и bounded interaction overlay. Bindings и Core commands; в handlers нет
   SQL, codecs, файловых запросов или бизнес-правил.
3. **Demand и геометрия.** Единственный EditorViewportLoadCoordinator получает
   caps из DisplayLayout и только реально видимые stable page IDs, до32, без
   eager offscreen loading. Frame/thumbnail references очищаются при утрате
   authority/revision/close. Не дублировать очередь readonly ThumbnailLane.
   Визуал переводит logical positions через independent XY DisplayLayout;
   portable selection/annotation models выполняют source inverse transform.
   Размеры/DPI меняются событиями; monitor metadata в Windows adapter, с явным
   владением DC, без GDI+ renderer и подстановки отсутствующей physical density.
4. **Ввод и команды.** Navigation/number/zoom, rotate/flip/order/delete/restore,
   crop/uncrop, selection, undo/redo. Pointer capture/escape/lost capture
   завершают или отменяют локальное действие; immutable captured intent не
   перенацеливается поздним menu/dialog на новую страницу/ревизию.
5. **Параметры/импорт.** Output settings и checked Apply dialog вызывают один
   captured ApplyOutputOptions. Capture page IDs/revision до открытия, OK меняет
   только local choices. File picker регистрирует opaque import token через
   runtime/provider boundary; источник читает owned Application/native workflow.
   Отмена/ошибка/timeout освобождают регистрацию и собственное окно.
6. **Заметки TIF/PDF.** Marker/frame/text/note creation, selected edit/move/resize/
   delete, visibility/group filter, font/color/opacity/thickness, whole-action
   undo. Detached EditorAnnotationDialogViewModel отменяется без изменения graph;
   OK передаёт captured intent в owning command. Payload/text не логировать.
7. **Штампы и интеграция.** Existing portable chooser/placement/workflow,
   pointer preview и initial commit/history B11 controls; source/permissions
   повторно проверяет Application. Не обходить stamped/signed preparation
   guards. File/UDP hints запускают owned revalidation, не grant permissions.
   Main preview и separate windows используют тот же host и transition/signing
   guard; close сначала разрешает draft и drains visual tasks.

## Владение и конечность

Окно/inline pane owns its Core VM; surface owns coordinator, subscriptions, local
interaction models и child requests; lease/artifact/session resources принадлежат host/registry.
Child windows — modeless Show + observed Closed task, не скрытые sync waits.
Cancellation закрывает реально открытое окно и await его drain. Все child
requests имеют конечный deadline и допускают explicit Cancel; никакое раскрытое
меню не считается успешным завершением workflow. Async event boundary catches
safe errors; нет detached background tasks или UI-blocking cleanup.

Общая очередь и frame guard сохраняются при busy/navigation/revision changes;
пиксельная копия WPF владеет своим bounded frozen BitmapSource и очищает её
вместе с borrowed frame identity. Полноразмерный повторный page cache default OFF.

## После полного visual pass

### Встраивание и переходы — уточнение перед реализацией

Проверен `MainFormDialog.cs:3801–3906`: выход из текущей строки вызывает
PromptToSaveCurrentImage, Cancel восстанавливает строку; Folder.BeforeSelect
отменяет переход. Новый workspace выполняет общий asynchronous guard **до**
изменения selection/context/preview. Восстановление selection идёт из прежней
portable projection, без legacy reselect timer и RunSynchronously.

Guard охватывает явные document/folder/variant transitions, clear selection,
page/sort/back/go-to, ручной refresh, принятие сохранённого поиска и изменение
настроек каталога. Контекст меняющие work/folder/send действия проходят тот же
вход до мутации. Одновременно допускается одно решение; дополнительные нажатия
во время review не создают очередь старых переходов. Cancel/timeout/ошибка
сохраняют прежний контекст. После await проверяются generation и исходная область.
Notifications/revocation не запрашивают разрешение показывать старые pixels:
readonly surface очищается немедленно, общий editing owner удерживает черновик
с явным конфликтом и актуальной проверкой прав.

Основная панель сохраняет variant strip; явная команда Edit размещает тот же
DocumentEditorSurface внутри неё. Переносимый pane ViewModel владеет входом,
выходом и borrowed editor lease через общий Host. Runtime создаёт/отслеживает
source observer и включает embedded owner в notification/shutdown accounting.
Порядок выхода: review → drain визуальных операций/диалогов → освобождение
observer/VM/lease → публикация readonly panel. Ошибка cleanup не разрешает
незаметно заменить документ. Отдельные окна используют тот же host/историю.
Подтверждённый archive Save остаётся B13; PrepareOutput не снимает dirty state.

Acceptance после всей visual phase: dirty Cancel сохраняет документ/строку/
папку/variant и изменённые pixels; Discard разрешает ровно captured переход;
повторные нажатия/notification во время review не перенаправляют старый ответ;
open cancellation/close/shutdown дожидаются всех своих ресурсов. Проверить
сценарии из Work/Catalog/Found/Shared, selection across pages и separate views.

Написать B12 domain/service/provider/native/independent-reader/SQL/cancellation/
race/performance и finite supervised GUI acceptance по основным assignments.
GUI: открыть/навигация/zoom/scroll, crop/undo/redo, import/order/delete/restore,
PDF и TIF note styles/move/resize/filter, output Apply, prepare/discard/cancel,
external stale/source conflict, close во время worker, shared views/shutdown.
Checkpoints screenshots transient; сравнить с legacy composition. Каждый сценарий
имеет общий supervisor deadline и реальное завершение; неожиданный dialog/menu
даёт failure с owned cleanup. Build и существующие architecture regressions
не доказывают acceptance новой логики. B12 остаётся InProgress до этих проверок.

## Промежуточная реализация визуала

`DocumentEditorSurface` содержит две исходные toolbar groups и контекстные меню
страницы/миниатюр, pixel-scroll recycling lane, splitter, scrollable current page, status,
crop/move/resize и observed finite style/Apply requests. Core сохраняет offscreen
selection по indexed metadata; WPF не создаёт decode очередь поверх coordinator.
Scroll restoration coalesced через Dispatcher после layout, без timer и повторных
восстановлений на каждое событие загрузки.

Вместо WinForms FontDialog/ColorDialog — WPF family/point input, style flags,
палитра и RGB hex input полного диапазона. Invalid local input блокирует OK,
сохраняя прежний valid draft; unchanged font/alpha/thickness не округляются.
Границы writer font/fidelity остаются прежними и проверяются до native output.
`EditingDraftInteraction` закрывает реальное окно по host cancellation, а не
возвращает default Discard. Save disabled до B13.

Desktop entry подключён из main inline и separate readonly surface к одному
lazy host; adapter открывает independent application-owned editor
window exact origin/revision. Закрытие readonly child не уничтожает
его независимо открытый draft. Main shutdown review precedes workspace/transport
teardown; Cancel сохраняет приложение, accepted shutdown закрывает admission.
File/UDP hints и дополнительные подписки проходят через existing root queue и
revalidate active owners. [DIV-117](../legacy-divergences.md#div-117--подпись-учитывает-открытые-общие-черновики)
связывает readonly signing с active shared drafts.

**Обновление подключения:** main inline pane и workspace/variant guards,
conservative monitor metadata, full-document groups и stamp chooser/placement
подключены. Import picker и captured context menus также подключены; актуальные
GUI/cancellation/native результаты находятся в acceptance ledger. Physical mode не получает
guessed density. Наличие адаптеров не доказывает visual/runtime parity.

Проверка промежуточного среза: focused format/verify; whole solution Release —
0 warnings/errors (8.84s); 4 existing ArchitectureTests PASS (21ms). Это проверка
сборки и прежних границ, не новые функциональные/GUI/native/performance доказательства.

Desktop/host срез: whole solution Release 0 warnings/errors (7.00s), focused
format/verify; existing 4 ArchitectureTests PASS (20ms). Реальные shutdown/
shared-owner/signing/source-hint scenarios остаются final B12 acceptance.

## Import picker и menu adapter

Перед file picker захватить stable Before page ID один раз; null означает
append. `IEditingImportRegistration` владеет только unused opaque token;
registration через runtime/provider не читает файл. После подтверждения
ImportCommand с empty source-index array импортирует все страницы selected file
через existing isolated preparation, rechecks и graph transaction. Cancel не
регистрирует файл; command failure/timeout disposes registration, source не удаляет.

Стандартный WPF OpenFileDialog — явный OS user interaction, не sync-over-async
бизнес-запрос. Cancellation adapter наблюдает только DocView UI-thread/process
EVENT_OBJECT_SHOW и owned `#32770` window chain, посылает WM_CLOSE при deadline/
cancel, освобождает hook/GC root/queued cancellation при возврате. Native shell
может перестать обслуживать сообщения; runtime cancellation не объявляется
hard kill guarantee. Final GUI supervisor обязателен и независим от UI pump,
включая unexpected native child/menu. Никаких foreground/global window guesses.
[WinEvent ownership](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setwineventhook),
[owned popup lookup](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getwindow).

Context menu использует существующие commands и локальные finite dialog requests.
Menu Open захватывает fragment intent до click; скрытый/удалённый/current-change
target не перенацеливается. Selection/notes/order/restore отображаются вместе с
соответствующими source toolbar groups. Empty/no-op не создаёт history action.

Промежуточная проверка этого подключения: focused format/verify, whole Release
0 warnings/errors (4.72s), existing 4 ArchitectureTests PASS (21ms). Native file
dialog cancellation/validation child/menu/source change и import cleanup ещё
нуждаются в final stage tests/finite supervised GUI; это не claim hard deadline
для зависшего shell, native fidelity или подтверждённой визуальной полноты.

## Group visibility adapter

Legacy `IImageEditorControl.cs:257–279` задаёт HideAll/current user/group/all;
`DocumentImageEditorControl.cs:502–507` собирает непустые labels всего документа.
Current user — authenticated Russian short name из existing author reader,
не выбранный substitution/owner и не разрешение изменения чужой заметки.
View filter отдельно от Keep/Burn/Remove и history/dirty. Dialog owns detached
mode/checked labels; Cancel ничего не меняет, stale page/revision не retargets.

Visual adapter lazily читает current author и полный document-wide group catalog
через serialized owner request и отдельный metadata-only worker mode. Pixels,
text и DIB не декодируются; unique labels/characters/time ограничены, полного
hash на каждый page нет. Нельзя выдать partial labels за полный список:
SelectedGroups требует complete result; Retry явно повторяет неудавшееся чтение.
Выполнение ещё не подтверждено новым native/GUI acceptance. Final acceptance
проверит offscreen groups/imports/removed marks/null/empty/ordinal matching,
author read failure/cancel, source changes и отсутствие влияния на output.

### Полный каталог: уточнённое задание до реализации

`Models/ImageModel.cs:1127–1142` обходит `pagesAll`, а `DeletePage:1258`
исключает страницу только из `pagesChosen`. Поэтому каталог включает и
восстанавливаемые страницы. На уже hydrated страницах использовать актуальные
неудалённые marks, включая локальные создания/изменения; исходные labels этих
страниц повторно не добавлять. На остальных — читать только исходные OiGroup
или PDF /T. Пустые значения исключить, сравнение ordinal, без trim/case folding.

Application сериализует captured-revision read с обычными действиями владельца,
проверяет доступ до/после чтения и не меняет graph/history/dirty. Чтение
также строго проверяет исходные labels hydrated страниц, но не добавляет их
повторно: unknown encoding не может скрыться за opaque ранее загруженной заметкой.
Native indices validation-only отделены от collect в одном bounded request.
Один запрос на artifact, максимум16 artifacts; TIFF IFD chain обойти один раз, PDF открыть
один раз, offscreen pixels/text/DIB не декодировать. Private IPC: bounded request
с упорядоченными native indices; Start/Group/Ready, полная framing-проверка и
фактический zero exit. Максимум4096 уникальных labels,4096 chars/label,8MiB
суммарно; native и весь owner read имеют конечный двухминутный deadline.
Ошибка/unknown encoding/неоднозначный label не выдаётся за пустой полный каталог.
SelectedGroups недоступен до полного результата; All/Hidden остаются явными
режимами, CurrentGroup требует authenticated author. View owns cancellation,
реальное закрытие joins read, captured page/revision проверяются после closure.
Новые batch/group/race/GUI tests — после всей логики/визуала B12.

Реализация: `DocumentEditingSession.Groups`,
`ProcessEditingArtifactProvider.Groups`, `EditingWorkerTransport.Groups`,
`AnnotationGroupProtocol/Decoder/Host`, `EditorAnnotationGroupsViewModel/Window`.
Group catalog не включается в broadcasts, captions не логируются. Core
повторно проверяет immediate publication после projection и actual dialog closure.
Metadata-only read сохраняет revision/history/dirty; это не save/permission receipt.

Промежуточная проверка group adapter: focused format/verify, существующие4
ArchitectureTests PASS (24ms), итоговая whole Release build0 warnings/errors
(4.32s) после исправления XML param docs. Эти проверки подтверждают сборку/границы,
а не полноту нового поведения; полный B12 corpus/GUI ещё не выполнялся.

## Уточнение визуала по запросу пользователя 04.10.2026

После успешного busy-close GUI выполнено прямое сравнение InitializeComponent
(1070–1194) и снимка исходного DocumentImageEditorControl из локальной legacy DLL.
Снимок пустой компоненты All/NoCache, 1200×750, получен в отдельном конечном
reference-процессе; файлы/БД не открывались. Артефакт вне Git:
`%TEMP%/docview-legacy-editor-layout/legacy-layout.png`, hash DLL в assembly.json.
Это runtime-reference компоновки, не сравнение отрисованного документа.

Восстановлены две компактные верхние группы в исходном порядке, icon-only
undo/redo, thumbnails, previous/number/next, scale/zoom, rotate/flip и fragment;
150-DIP splitter lane и обе области AliceBlue. Оригинальные рисунки редактора
подключены как WPF PNG resources; 17×17 fragment сохранён без масштабирования.
Длинные captions остаются в tooltips/Automation.Name, а не расширяют кнопки.
После уточнения пользователя нижняя панель дополнительных действий и её
переключатель полностью удалены. Прямые исходные references:
`BuildPagePanelContextMenu:2143` — обрезка/создание и изменение заметок;
`BuildThumbnailContextMenu:2084` — удаление, порядок и импорт страниц.
Эти команды доступны через фактические контекстные меню страницы/миниатюр.
Снизу остаётся только короткая информация без tooltip; временная подготовка файла
доступна из контекстного меню страницы. Она не выдаётся за архивный Save (B13)
или исходное переименование. Одна Apply-кнопка открывает диалог с выбором
заранее захваченных selected/all targets; отдельной Go-кнопки нет.
Сценарий проверяет реальные UIA bounds, оригинальные иконки, компактную ширину
кнопок, отсутствие нижней панели, фактические контекстные меню, CRUD заметок и завершение окон/worker.
Скриншоты inline/standalone сохраняются только в TEMP. Масштабирование большого DPI
и сравнение загруженного документа с legacy остаются отдельной проверкой.

Строка состояния занимает одну строку без tooltip и конкатенации инструкций.
Режимы и проценты объединены в editable scale ComboBox; page ComboBox принимает
Enter/выбор. Ошибки и ограничения сохраняются как краткое состояние. Обрезка,
действия страниц и заметок доступны в контекстных меню.
## Повторная сверка полного состава (по уточнению пользователя)

Перед дальнейшими правками полностью прочитаны InitializeComponent:887–1194,
SetToolTip/SetupInfoLabelSafeThread:1396, ApplyChangedSaveParameters:3546,
PanelSelectionMultiple.InitializeComponent и SelectMultipleHandler.
Снимок baseline пустого контрола остаётся reference расположения, не DB parity.

- На format/color combobox и нижней labelInfo в legacy нет tooltip. Не переносить
  туда новые инструкции. Нижняя строка — имя/краткое состояние/прогресс без tooltip.
- Верхнее document-действие — переименование, условно canChangeFileName, а не
  подготовка/Save. Пока B13 не предоставляет переименование, кнопка отсутствует;
  временная подготовка доступна явно из контекстного меню, не маскируется под Save.
- Одна Apply-кнопка; выбор уже поддерживаемых selected/all targets внутри диалога.
  Оба immutable набора захватываются до открытия, без recapture после ожидания.
- Editable page ComboBox между previous/next; Enter/выбор подтверждают навигацию,
  отдельного Go нет. Editable scale ComboBox объединяет режим и проценты.
- После flip — поле диапазонов множественного выбора с небольшой кнопкой/меню,
  затем toggle фрагмента. Парсинг/формат диапазонов принадлежит переносимому Core,
  bounded metadata only; выбранные страницы не меняют history/dirty.
- Страницы/заметки остаются в реальных context menus, две верхние строки и слева
  150 DIP miniatures; внизу только короткая информационная строка.
- GUI должен работать через эти элементы, а не сохранённые скрытые кнопки.

Окончательный полный GUI — 21 PASS (~295 s), focused session/host/Core — 46 PASS,
Release — 0 warnings/errors. Подробные результаты/границы в
[acceptance ledger](document-editor-acceptance.md). Реальные окна и workers
закрылись, source hashes не изменились; это не production archive save или
полная loaded-document pixel parity.
