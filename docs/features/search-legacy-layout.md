# B08.02 — исходная оболочка поиска и координация условий

Дополнение обязательного задания B08, baseline docView_old cda8bc4.
Анализ 2026-10-02 после завершённого B09 type-picker checkpoint 10d478a.
Эта работа имеет приоритет перед следующими lookup Views: их GUI должен
запускаться из правильной оболочки поиска. Реализация продолжается;
старые 902 B08 checks подтверждают ранее проверенные контракты, не эти пробелы.

Текущий implementation checkpoint 2026-10-02: metadata и atomic checkbox
policy реализованы; добавлены typed Found/saved-query read contexts, SQL reader
и симулятор с общим criterion engine без записи Found при чтении запроса.
Переносимый SearchResultsController и общий workspace различают Work/Catalog/
Search; lazy query names, paging, cards, сообщения/связи/people и SQL image
membership используют фактический read context. Сохранённый XML сравнивается
с подтверждённым snapshot; изменённый запрос требует повторного открытия.
Root-узлы подтверждены FolderTree.CreateFoundRoot/PrepareAndAddFoundNode:
это отдельные корни для текущего сотрудника и разрешённых замещений.
Симулятор даёт доступ только явно переданным owner stores; production grants
и SQL isolation этим не моделируются. Сборка подтверждена; новые SQL/GUI/tests
ещё не выполнялись, до завершения логики области. Source editor shell, tree
saved actions и завершение поиска в главном Found-grid ещё в работе.

Следующий implementation increment: groupIndex читается без нормализации;
явная смена категории меняет только этот root attribute. Новые MyOption/ВРаботе
получают текущего оператора только при активации, существующие value сохраняются.
Дочерний редактор привязан к точному XML/index; stale OK не переносится на другой
узел. Общий DocGrid получил single-row DeleteFromFound через прежнюю bounded
mutation queue с повторной проверкой typed membership и quarantine неопределённой
записи. Источник: MainFormDialog.On_DeleteFromFound/UpdateCommand_DeleteFromFound.

SourceSearchWindow реализует исходную оболочку, но **пока не включён в MainWindow**:
его owned-editor/save factories должны быть полностью готовы до переключения.
SearchIntervalEditorState/SearchIntervalWindow реализуют numeric/date radio modes
из FillForm/FillElement и resx: client 330×207 / 330×256, значения справа x=184,
нижняя inherited панель 40. HasEmpty подтверждён только для Дата и двух
SpreadOutWhen; Today сохраняется символически только в одиночных режимах.
WPF DatePicker заменяет legacy date editor; exact matched screenshots пока нет.
Build проходит, tests/GUI остаются в общей фазе проверки B08 после всей логики.

Также подготовлены source Views: SearchDocumentIdsWindow (256×136, entry/list/
Add/Delete), SearchTextWindow (250×119 и 306×183), SearchChoiceWindow (измеряемый
вертикальный TIFF/PDF либо transport flow) и SearchSaveAsWindow (224×237,
список имён/поле имени/Save/Cancel). Они возвращают detached patch либо подтверждённый
save receipt; редактор применяет patch только к прежнему XML session. View не
переопределяет SQL, режим интервала или bit flags. Save различает новое подтверждённое
сохранение и ранее открытый snapshot по SavedWriteVersion, не по тексту статуса.
Список имён ограничен страницей; следующие страницы доступны через контекстное меню.
Размеры и control replacements пока подтверждены исходниками, не runtime screenshots.
DIV-041 устраняет потерю десятизначных/невалидных imported ID tokens; DIV-042 вводит
явный title prefix, не меняя прежний contains при отсутствии нового position.

До включения SourceSearchWindow остаются source adapters для Number/TextList/
LinkedDocument, Employee/TwoEmployees/Person и специализированных справочников
Storage/PrintedForm/Accounting/FinancialType; TypeSelectionWindow уже существует.
Затем связать SaveAs/дерево saved actions, отдельный FindID, успешный поиск и
нулевой результат с общим Found-grid, обновить GUI сценарии и перейти к проверкам.

## Проверенные входы и внешний вид

MainFormDialog.On_Search → XmlSearchForm(0,EnabledFeatures.All).
On_FindID создаёт Option КодДокумента open=true и открывает тот же dialog;
это отдельный вход, не вкладка «ID». SearchOptionsDialog.lv_refresh открывает
редактор такого Option. On_Search вызывает docControl.TestImage до открытия;
контракт dirty-content guard относится к B10/B11, его нельзя забыть при wiring.

Client 560×446. Сверху category tab strip: resource height 72 уменьшается
TabHeightResize/OptionsDialog_Load до одних заголовков. Ниже checkbox ListView
доступных **типов условий**, default 232-high, splitter 3, затем описание
текущего запроса searchHTMLRepresentation. Внизу режимы «в найденных»/
«добавить к найденным» и 40-high command strip. Весь список результатов сюда
не помещать. Источник: SearchOptionsDialog.cs, resx/ru.resx и XmlSearchForm.cs.

GetGroups реально возвращает восемь IDs 0..7: Document/Image/EForm/Messages/
Transactions/ImageSings/Links/Buh; названия берутся из его ru resources.
Это не новые Group строки текущего SearchCriterionCatalog. GetOptionsInGroup
задаёт порядок и доступный состав каждой вкладки; сохранить explicit metadata
mapping, не перечислять произвольные assembly types в новом runtime.
`groupIndex` — корневой атрибут исходного XML, opening не меняет его самопоиском.

EnabledFeatures/MyInitializeComponent задают нижнюю видимость/позиции. При All
Save скрыт (SaveAs виден); новая запись показывает «Сохранить запрос»,
существующая — «Сохранить как ...». Search и Cancel первыми справа;
Clear отдельно слева. После подтверждённого поиска XmlSearchForm.StartClosed
закрывает dialog, а MainFormDialog.SearchDialog_DialogEvent выбирает FoundNode
и обновляет основной DocGrid. Нулевой результат вызывает отдельный Yes/No
workflow с исходным XML; прочитать NotFoundDialog_DialogEvent перед переносом.
Saved queries принадлежат дочерним FoundNode с их командами, не отдельной
придуманной вкладке в окне поиска. Source-specific editor dialogs — B09.

## Подтверждённый пробел координации

Полный compiled-source manifest: [search-condition-manifest.md](search-condition-manifest.md).

SearchOptionsDialog.lv_ItemCheck сверяет наличие Option по имени. Fixed
удерживает Checked. Включение проверяет NegativeOption и при конфликте
предупреждает, оставляя запрос прежним. Оно также создаёт GetSubOptionNames,
меняет Separate связанных GetExtOptions и добавляет GetSepOptions. Снятие
удаляет соответствующие зависимости и меняет Separate обратно.
SearchOption.cs строит эти отношения из OptionAttribute.MainOption и
SeparateOptionAttribute. Прочитать продолжение lv_ItemCheck и EditNode: ошибки
и Cancel редактора также участвуют в восстановлении checkbox/XML.

Текущий SearchCriteriaXmlEditor.Apply/Remove делает только patch/delete одного
узла и fixed-aware clear. FoundSearchController.CriteriaEditor проверяет поля
descriptor, но не содержит этих связей. Поэтому wire старого list toggle к
ApplyCriterionAsync напрямую не воспроизводит бизнес-контракт. Проверки
SQL-критериев и атомарного Found от этого не становятся непроверенными;
новая пользовательская координация имеет отдельное незакрытое покрытие.

## Последовательное задание реализации

1. Завершить source metadata manifest для восьми групп, порядка, реальных
   условий, negative pairs, MainOption/SeparateType и EditNode forms.
   Отделить generated/internal options. Уточнить каждую связь по исходнику,
   не угадывать по prefix имени. Если source ошибочен, выбрать DIV и записать
   его до исправления в общий legacy-divergences.md.
   Уточнение полного compiled-source анализа: GetOptionsInGroup показывает 76
   пунктов; 14 остальных из текущего каталога 90 — dependent/compatibility поля,
   а три составных Image.SpreadOut/Image.NotSpreadOut/Message.FromTo — отдельные
   checkbox entries, отсутствующие в прежнем каталоге. Image.Получено возвращается
   в категорию изображений по уже принятому DIV-021 (итого 77 checkbox entries).
   MainOption: storage → employee/date, distribution → who/when/how/where,
   FromTo → employees/date. SeparateType: явные 16 signature criteria → form/image.
   NegativeValueOption не имеет consumer в компилируемом source; хранить для
   аудита, не превращать в запрет целого условия. EditNodeWithFormComplete при
   Cancel не снимает уже установленный checkbox; BaseSearchForm пишет поля только
   на OK. DIV-040 защищает atomic/fixed/duplicate transitions.
2. Application/Domain: явная immutable policy выбора условия; один чистый
   transition создаёт кандидат XML с dependency/Separate changes либо
   возвращает conflict без изменений. Fixed/unknown/root attributes сохранять.
   XML parsing/serialization остаётся в Infrastructure за портом; queue,
   cancellation и publication revision — существующий MVC controller.
   Не менять сырой импортированный запрос при одном открытии редактора.
3. Found context: проследить FoundNode.LoadDocs и saved-node execution,
   различие оператор/владелец найденных при замещении. Ввести нейтральный
   read scope и порт list/details/current-membership без fake WorkItemId.
   SQL всегда повторно проверяет authorized documents + настоящий Found scope;
   messages/images/links используют тот же typed scope. Не выдавать root как
   unrestricted catalog и не менять схему. Simulator задаёт те же факты.
   Call-path подтверждён: DocGrid.loader_FoundDocs → DocumentDALC.GetFoundDocs;
   loader_QueryDocs → GetSQL → GetQueryDocs. Последний только читает документы,
   не заменяя persisted Found. vwДокументыНайденные/Список ограничены реальным SID;
   root чужого сотрудника не расширяет права и возвращает пусто. vwЗапросы использует
   fn_ТекущийСотрудник и допускает авторизованное чтение запросов замещаемых лиц.
   Владелец узла определяет read marks; текущий оператор — динамические условия.
   Организация ограничивает только бухгалтерские отметки, не весь поиск. Чтение
   saved scope повторно проверяет доступ и точный исходный XML snapshot. Порядок
   главного Found-grid: дата документа DESC + ID для устойчивых страниц. Прежний
   служебный IFoundSearchStore.ReadAsync не заменяет этот source-specific read API.
   NotFoundDialog_DialogEvent при Yes повторно открывает тот же XML; No оставляет
   пустые «Найденные». Начало нового поиска не должно уничтожать предыдущий XML.
4. Shared ArchiveWorkspace/MainWindow: источник Found в основном дереве,
   saved-query children lazy, DocGrid paging/selection/cancel, реальный viewer
   context, refresh/notification и remove-membership. Work mutations получают
   настоящие placement capabilities. Координатор больше не трактует всякий
   не-Catalog контекст как Work; не добавлять ещё один независимый results grid.
5. WPF C#: SourceSearchOptionsWindow по описанным размерам/порядку,
   category tabs и virtualized checkbox list, summary hyperlinks к реальным
   owned editor dialogs. Native HTML control заменить WPF visual sections
   без переноса COM/IE или SQL. Saved actions — исходный tree/dialog flow.
   Все завершения асинхронные, task ownership явно; pending load/child close
   не должны вечно держать открытым parent. Связать Search/FindID отдельно.
6. После всей логики: tests metadata/policies, conflicts/dependencies/Separate,
   fixed and duplicate names, editor Cancel, latest revision; SQL membership/
   rights/deleted result/saved-node execution; no-found and all three modes.
   Переписать два прежних B08 GUI сценария и type-picker entry на source
   композицию с независимым supervisor. Checkpoints category list/summary/
   bottom buttons/ID child/Found main grid; actual owner shutdown и unexpected
   state timeout. Не запускать heavy imaging suite одновременно с GUI timing.
7. Обновить ledger/validation/DIV, local commit и следующая готовая область.
   Functional PASS и source-geometry assertions не заменяют matched legacy
   screenshots. Пока отсутствует runtime baseline, оставить visual acceptance
   открытой и продолжать независимые задания, не изобретать подтверждение.

## Внешний baseline

### Дополнение задания: вложенный поиск связанного документа

DocBlock в этом редакторе не получает PersonIDs: кнопка и Enter всегда открывают
SearchOptions с единственным СтрокаПоиска из введённого текста либо пустым Options.
Не переносить сюда оптимизацию другого caller с поиском по PersonIDs/maxResult21.
DocBlock height32; текст x0,y6, ширина clientWidth−80; Select справа72,y5.
SelectDocUniversal.Load динамически сдвигает Изменить/Открыть вслед за шириной
summary; исходный resx x520 не является окончательной позицией. Grid имеет
колонки ID, тип, дата, номер, описание; начальная CurrentCell=null. Изменить
возвращает Retry с тем же XML. В linked-condition curDocID=0, needSend=false:
прав отправки/исключения текущего документа здесь не добавлять.

DocBlock.SelectDialog вызывает SearchOptionsDialog(xml) → GetSQL/GetDocCount →
SelectDocUniversalDialog(GetFoundDocsIDQuery(sql,true),0,xml,true).
Это **read-only поиск**, не запись в основные «Найденные». Добавить typed
AdHocQueryDocumentContext с reviewed criteria и actual operator; SQL/simulator
повторно проверяют тот же scope в list/card/media/people/links. Никаких fake
WorkItemId или вызовов IFoundSearchStore.Execute в этом потоке.
Общий source editor получает отдельный review-only результат, сохраняя явные
DIV-008 confirmations, Today snapshot и invalidation при изменении XML.
Вложенный SearchOptionsDialog(xml) скрывает оба Found mode checkbox, а panel
становится height0; высота самого окна не уменьшается. SaveAs остаётся видимым.

Уточнение runtime layout для **обоих** source search окон: MyInitializeComponent
переставляет footer после Designer. При Search/Cancel/SaveAs visible панель имеет
width302, right-docked; Search x8, Cancel x91, SaveAs x174 (120 wide). Clear x8
слева. AddToFound при видимости находится x176 (width160), а не resx x152.
Предыдущая staged раскладка по Designer исправляется до Main wiring.

LinkedDokumentSearchForm client292×151: DocBlock DockTop, basis/descendant флажки
x8,y32/72, их direct/all панели x104,y32/72; footer40. Пустой/nonpositive docID
или отсутствие обоих направлений не принимается. Название исходного документа
читается через authorized scope, Cancel сохраняет прежний XML.
SelectDocUniversal client600×549: top query summary+Изменить (runtime height по
числу строк), grid panel184, splitter1; ниже persons/links left296 со splitter1,
viewer right301 после splitter3; footer48, OK430,13, Cancel515,13.
Header summary visible в используемом constructor. При смене запроса сохранять
reviewed XML, при нулевом результате предлагать возврат к тому же запросу.
Проверять разрешение/состав результата ещё раз перед OK; контексты отмены/latest
общие для detail/preview, side effects работы/прочтения не добавлять.
Нижний linkList — тот же Controls.MenuList: переиспользовать portable
DocumentLinkPopupController, не создавать отдельную семантику связей. Его lifetime
может быть связан с отменой текущей строки. Отдельный picker surface controller
в Core владеет people page, link controller и своим PreviewViewModel; View только
отображает данные. При смене строки сначала убрать старую карточку/pixels/links,
отменить и дождаться прежних чтений; хранить ограниченные страницы и группы.
DIV-049 фиксирует однозначный выбор одного документа вместо потери multiselect.
DIV-050 уточняет проверку всего текущего запроса перед OK вместо только fixed.
Tests/SQL/GUI после всей логики: Found неизменен, права/отзыв, direct criteria,
warning confirmation, zero/retry, unchanged editor cancel, child shutdown.

Staged SearchLinkedDocumentWindow воспроизводит parent composition; detached
draft и async caption controller реализованы. SearchDocumentPickerController
читает страницы/карточку и повторно проверяет OK; SourceSearchWindow поддерживает
review-only completion. Пока не завершены сама SelectDocUniversal View и wiring,
этот workflow не считается доступным из Main или визуально проверенным.

Дополнительный анализ SelectDocUniversal.linkList_TreeMouseUp: source смешивает
ID preview и ID выбора. Применить DIV-051, сохраняя раздельные selected-result и
preview-target. Перед показом target проверять исходный result scope и актуальную
авторизованную связь; общий независимый поиск target по ID не заменяет этот
контракт. Отдельное «Открыть в новом окне» относится к B10 и передаётся capability,
не подменяется окном работы. Это требуется до объявления chooser завершённым.

Checkpoint после f89483a: SourceSearchEditorFactory теперь покрывает все 18
семейств; внешние callbacks не подключены по решению пользователя. Нижняя surface
в Core владеет отменяемыми people/link/preview чтениями и ограниченными страницами.
Следующее: закончить SelectDocUniversal View/preview-target scope и coordinator
вложенного search→zero/retry→pick, затем Main entry/FindID/saved-tree действия.
Сборка проверена; новые unit/SQL/GUI ещё не запускались, B08 остаётся InProgress.

Уточнение перед wiring: SearchOptionsDialog.EditNode выставляет open="false"
до открытия child. Однократный open нужно потреблять в detached draft, включая
Cancel child, чтобы повторный поиск не открывал его снова. Source Window получает
awaitable completion и summary snapshot до disposal. Main Search хранит последний
draft; FindID создаёт отдельный Options/КодДокумента/open=true. После подтверждённого
search выбирать свой Found root; при count=0 — Yes/No возврат к тому же draft.
SaveAs выбирает найденный по ID saved node через отдельное bounded locate чтение,
без сканирования всех страниц имен. Rename/delete/editor — команды saved-node
context menu, доступные только владельцу и с повторной provider проверкой.
FoundNode.editItem_Click для saved ID открывает SearchOptions с Clear|Save:
без Search/SaveAs и Found modes; footer width174, Cancel x8, Save x91.
Rename использует EnterStringDialog client282×95: label8,11/264×16,
text8,32/264×20, OK120,64 и Cancel200,64 по75×23. Сохранение выполняет
существующий optimistic/atomic saved-query use case; конфликт требует явного
подтверждения. При uncertain write дать явное обновление, не блокировать форму
навсегда и не повторять mutation автоматически. Delete — source confirmation,
только snapshot ID/XML, после успеха обновить свой root; Found не менять.

Следующий Core/provider checkpoint реализует SearchLinkedPreviewContext:
один immutable origin AdHoc, source ID, target ID и направление. SQL проверяет
исходный predicate на source и текущую directed связь в том же чтении, target
всегда проходит authorized document view. Simulator отдельно проверяет source
membership и direct relation facts. Surface разделяет selected anchor и preview
target, отменяет предыдущие metadata/decode и умеет вернуть просмотр к anchor.
Это реализация контракта DIV-051; сама View/coordinator и runtime acceptance
по-прежнему впереди. В GUI сценарии обязательно удалить связь/отозвать источник
между выбором и загрузкой target, убедиться в отсутствии устаревших pixels/ID.

### Дополнение задания: два одиночных справочника

БухгалтерииSearchForm: client 290×176, single-selection list 8,8 размером
270×120; ТипыФиноперацийSearchForm: 370×176, list 8,8 размером 358×120.
Сохранить footer 40, без добавления второй панели выбранного или строки поиска.
Загружать страницы по 100, листать через контекстное меню/PgUp/PgDn;
при замене страницы сохранять detached selection, не выбирать первую строку.
Устранить восстановление выбора по DIV-043. Закрытие отменяет и дожидается
чтения; ошибка справочника не уничтожает исходное значение.

БухгалтерииSearchForm → DocumentEnvironment.IC → BuhDALC.Get1CName обращается
к отдельному accounting connection: dbo.vwБазы1s, ТипКонфигурации=0, КодЛица,
Бухгалтерия. Прежний modern fallback по БухПараметрам документов с искусственными
подписями не является этим справочником. Удалить его; добавить необязательный
отдельный executor только при явной конфигурации подключения. Без него показывать
недоступность справочника, сохранять исходный XML; simulator использует явные
fixture names. Не угадывать сервер/имя базы, не подключаться к production автоматически.
Connection configuration/execution/errors остаются в DataAccess, SQL — в provider,
controller и View используют существующий ILookupReader. Схема не меняется.
Уточнение после разрешения пользователя: создана отдельная локальная симулятивная
БД бухгалтерии; [контракт и подготовка](../accounting-simulator.md). Схемы трёх
импортированных баз не меняются. SQL provider теперь читает настоящий контракт
справочника через отдельный executor; fallback по проводкам удалён.
Проверить bounded paging, cancellation/close, сохранение неизвестного кода,
восстановление выбора и отсутствие подмены справочника в общей фазе тестов.

Новые staged Views: НомерSearchForm (484×143), TextListSearchForm/TemplateList
(298×192), два single-list справочника. Detached states сохраняют исходный номер,
CSV описаний и неизвестные коды; отмена не применяет patch. Пока фабрика всех
редакторов не готова, MainWindow остаётся на прежнем search entry; ни source shell,
ни эти Views не заявляются как завершённые GUI-сценарии.

Следующий checkpoint добавляет staged SearchPrintedFormsWindow/PrintedFormPickerWindow
и SearchStorageWindow/StoragePickerWindow, portable controllers/drafts и специальные
read-only provider contracts. Подробные source call paths/размеры/acceptance:
[catalog-lookup-layouts.md](catalog-lookup-layouts.md). Структура хранилищ и связи
form/type заданы явными simulator facts. Сборка проходит; новые tests/SQL/GUI
ещё не запускались, фабрика всех source editors и новый Main entry не завершены.

Добавлены оба staged employee list Views с historical inline directory,
точным сохранением CSV и lazy viewport names. Для Web.UserDialog выделен
отдельный отменяемый callback, без автоматического подключения к production или
выдачи generic picker за source baseline. DIV-047/048 записаны до реализации.
Оставшиеся редакторы: PersonListNewSearchForm и LinkedDokumentSearchForm;
далее общая factory/Main wiring, saved-query tree actions и этап проверки.

Staged PersonListNewSearchForm теперь перенесён как SearchPersonsWindow с реально
видимыми source controls; скрытые advanced groups не добавлены на экран, их XML
сохраняется. Добавлены recent-only suggestions и отдельная сериализованная запись
истории по существующему trigger contract, viewport names, копирование имени и
отдельные callbacks внешнего chooser/card. Реальные URL/HTML baseline запрошены,
никакие production страницы автоматически не открывались. Остался LinkedDokument
с read-only document selection, затем общий wiring и тестовая фаза.

EmployeeBlock и CatalogNode share используют Web.UserDialog. EmployeeSearchString
берётся через URLsData/URLsDALC.URLsCode.SearchEmployeeURL, не из встроенного
Designer. Для HTML visual baseline запрошен доступный URL/стенд; до ответа
продолжать local-source задачи. Это не авторизация нового browser dependency
и не утверждение визуального совпадения generic picker.

**Решение пользователя 2026-10-02:** внешние Web.UserDialog и PersonDialog пока
отложены. Их integration/HTML baseline acceptance остаётся открытой; локальные
редакторы, historical/recent hints и внутренние chooser продолжаются. До настройки
адаптера внешняя кнопка сообщает о недоступности; не подменять её generic окном.

## Текущий checkpoint подключения (2026-10-02)

Реализована локальная последовательность B08: SourceSearchWorkflow и все 18
editor families подключены из Main; F3/general и FindID разделены. Результаты
поступают в основной Found grid, сохранение выбирает saved node по bounded locate.
Saved-node edit/rename/delete используют исходные режимы/формы и общий optimistic
write controller. SearchDocumentPickerWindow подключён к read-only nested search,
с one-page grid, lower people/links/preview, zero/retry и проверкой перед OK.
open=true потребляется один раз; ошибка чтения/unknown outcome имеет явный путь
обновления. Прежняя FoundSearchWindow остаётся в исходниках как неиспользуемый
прототип, не является GUI entry.

Локальная логика подключена; начальная общая фаза tests/SQL/simulator GUI
пройдена: 48 новых тестов, полный набор 1053 PASS, source-search 8 checks,
source-editors 15 checks и type-picker 5 checks. Конкретные результаты и ещё
открытые сценарии находятся в [search-validation.md](search-validation.md).
Внешние web windows
отложены пользователем. Separate-document opening и полная DocControl toolbar/
thumbnail/editing поверхность относятся к B10: capability выделена, остаётся
недоступной до реализации. Source parent composition перенесена; matched legacy
screenshots и полнота вложенного DocControl visual baseline остаются открытыми.
Не закрывать mandatory visual acceptance этими implementation checkpoints.
