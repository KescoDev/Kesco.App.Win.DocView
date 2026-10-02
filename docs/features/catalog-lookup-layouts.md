# B09.01.g — исходные окна выбора и задания на перенос

Проверенный исходник: docView_old `cda8bc4`; дата анализа 2026-10-02.
Этот документ детализирует B09.g, а не разрешает альтернативный дизайн.
Функциональные проверки и screenshot comparison имеют отдельные статусы.

## Тип документа: проверенный call path

`SearchOptionsDialog` открывает `Search/Dialogs/ТипДокументаSearchForm`.
Это редактор выбранных **типов документов**, не `TypesListSearchForm`:
последний вызывается из `PersonListNewSearchForm` и выбирает **темы лиц**.
`ТипДокументаSearchForm.bSelect_Click/FillForm` открывает
`Select/SelectTypeDialog(0,false,true)`. Родитель скрывается до закрытия
выбора; пустой список автоматически открывает выбор. Cancel дочернего окна
возвращает к списку. Cancel списка не изменяет исходный XML; OK публикует value.

Компоновка по neutral/ru resx и Designer (client pixels при исходном DPI):

| Окно | Состав |
|---|---|
| ТипДокументаSearchForm, 410×151 | Список без заголовков (8,8),312×97; справа «Выбрать» (328,8),75×23 и «Удалить» (328,40),75×23; снизу inherited BaseSearchForm footer 40, OK/Отмена справа |
| SelectTypeDialog, 538×471 | Верхний фильтр 40: label (8,10), textbox (64,8),184×20. Слева «Типы документов», справа 288-wide «Уточнения типа» и «Похожие типы», splitter 3; два checkbox strips 16. Synonyms group dock bottom 120. Footer dock bottom 48: OK (375,13),75×23, Отмена (460,13),75×23 |

`panelPreviosSelect.Visible=false` при runTypeID=0; panelInOut скрыта при
formNeeded=false. Поэтому видимый middle в этом поисковом workflow выше,
чем его designer-time 351: скрытая 32-high previous-selection панель не занимает
место. Не добавлять направлений создания формы в поисковый picker.

`SelectTypeDialog.AddRow` исключает неназванные/пустые типы. Главное directory
не зависит от наличия документов, текущей организации или даты каталога.
`DocTypeDALC.GetChildDocTypes` читает **непосредственных детей** Parent=@ID.
`GetSynonymDocTypes(...,synonimus=true)` читает других детей того же родителя,
**только если ТипДокумента родителя NULL**. Это не текстовая похожесть.
Single-click в related list выбирает возвращаемый ID, не перегружает его группы;
double-click переводит его в главный список и загружает его группы.
При загрузке детей checkbox «Включая уточнения типа» устанавливается по наличию
**любых** direct children, включая неназванные группы, которые AddRow не
показывает. Требуется отдельный bounded EXISTS read; количество видимых строк
не заменяет этот факт. Checkbox похожих типов сохраняет явный выбор пользователя.

Legacy фильтр DocTypeParser меняет punctuation, русско-латинские буквы и ищет
первое слово по prefix. Здесь действует уже установленная literal policy
DIV-011: сохранить input и параметризовать escaped substring, без переписывания
его в XML. Новых SQL функций/DDL не требуется.
Legacy NormalizeS заранее разворачивает похожие IDs; новый существующий B08
контракт хранит S/C и разрешает их при выполнении. Продолжить этот контракт,
не менять сохранённый XML только из-за открытия picker (DIV-018/019/039).
Descendant sentence берётся из StringResources.ru.resx: `(c уточнениями)`.
S-selection показывается одной строкой с явным пояснением расширения;
отличие представления/момента разрешения записано в DIV-039.
Legacy regex-удаление/замена ID исправляется отдельно в DIV-038.

## Задание реализации типов (в рамках текущей фазы B09)

1. Domain: закрытый enum All/Children/Similar и нейтральный immutable выбор
   имени/DocumentTypeSelection. Application: отдельный ITypeLookupReader;
   bounded page, direct-child existence, locate выбранного ID без full scan и разрешение одного bounded
   набора исходных names. CatalogBrowser проверяет IDs, размер и deadlines.
2. SQL provider: отдельный файл, original Parent/NULL-group predicates,
   localized nonempty name, deterministic Caption/ID order, ROW_NUMBER paging,
   зарегистрированный оператор, только чтение через DataAccess, SQL2008R2 syntax.
   Simulator: те же отношения из explicit type facts, без organization/document
   filter. Не переиспользовать ICatalogReader.ReadChildren для directory.
3. Portable MVC controller: отдельные bounded latest directory/related load slots,
   пара Children/Similar публикуется согласованно; stale/failed completion не
   выбирает старую строку. Detached result; disposal отменяет и дренирует reads.
   В исходном выбранном списке имена разрешать bounded chunks; missing IDs
   сохранять явно. Добавление/удаление сравнивает целые IDs/flags (DIV-018/038).
4. WPF: отдельные TypeSelectionWindow и DocumentTypePickerWindow в C#, без XAML;
   композиция выше, виртуализованные списки, paging affordance только при
   продолжении. Сохранить последовательность hide/child/return и default
   visibility. Owner закрывает дочерние окна и ждёт actual close/drain.
5. После логики: tests отношений, detached cancel/no-op, ID1/11, duplicate flags,
   removed/invalid original values, latest read/cancellation/timeout, SQL mapping.
   GUI под независимым supervisor: открыть через B08 type criterion, пустой
   список → picker, выбрать parent/child, проверить auto flag, cancel/OK,
   duplicate/delete, вернуться в criterion; закрыть owner при открытом child.
   Снять список/трёхсекционный picker и проверить расположение controls.

## Другие справочники: границы следующего анализа

EmployeeListSearchForm/PersonListSearchForm наследуют TemplateListSearchForm;
одноимённый SelectEmployeeDialog не является универсальным picker для всех
сценариев. Перед заменой generic LookupWindow прочитать каждый фактический
call path, inherited layout, language overrides и runtime visibility.
Stamp/Storage/PrintedForm/Accounting/FinancialType/территории/формы/темы/проекты
требуют самостоятельной source map. Не подставлять SelectPrintingFormDialog,
если он относится к B16 печати, вместо редактора условий печатной формы.

CatalogNode.shareItem_Click вызывает **Web.UserDialog**, затем MessageForm YesNo;
это не SelectEmployeeDialog. UserDialog содержит browser с внешним URL.
HTML composition/reference пока недоступен и не сверён: исследовать URL/contract
и доступный baseline; не утверждать визуальную приёмку generic employee picker.
Недоступность legacy runtime baseline не разрешает считать visual parity PASS.

## Статус

### Уточнённое задание: контрагенты (B08.02)

PersonListNewSearchForm client282×336, PersonBlock8,8 264×280, ИЛИ208,104,
И208,128; footer40. **Все семь advanced GroupBox имеют Visible=False в neutral
resx**, ru не меняет это. Не рисовать эти панели из одних только их координат.
Имеющиеся advanced Person* XML-ограничения должны сохраняться; при них source
ChangeStateControl отключает PersonBlock/AND/OR. Нельзя превращать скрытые поля
в новую визуальную форму или стирать их при OK. В самом PersonBlock controls
anchored: input0,2 width=blockWidth-88; list0,26 width=blockWidth-88,
height=blockHeight-30; справа кнопки width80 на y0/31/64 (Поиск/Найти все/Удалить).
Выбранные лица поддерживают multiselect удаления, контекстное копирование имени.
Ctrl+C копирует единственную выбранную строку; double-click открывает её PersonURL
через отдельный adapter, не строить URL в View и не открывать production при тестах.

Call path: PersonBlock.ParseQuery работает **только с недавно использованными
лицами**, PersonsUsedDALC.GetPersons → vwЛицаИспользуемые JOIN Справочники.dbo.vwЛица.
Fold из Replacer; каждое слово должно начинаться после пробела, первое также
допускается в начале КличкаRL. Поиск в полном каталоге — отдельный PersonDialog
с внешним URL; не подменять recent suggestions общим ILookupReader.Person.
Один найденный выбирается, 2–10 показываются в dropdown, >10/нет результата
открывают внешний selector; «Найти все» всегда вызывает его.

AddPersonToList после явного выбора обновляет recent history независимо от
последующего Cancel редактора. PersonsUsedDALC.UsePerson INSERT vwЛицаИспользуемые;
исходный tЛицаИспользуемые_InsteadOfIns вычисляет сотрудника по SID, проверяет
vwКодыЛиц, обновляет UTC timestamp и удерживает максимум200 последних лиц.
Перенести через отдельные read/recent-write ports, без DDL и без копирования
trigger-rule в Presentation. Записывать по одному лицу внутри owned transaction;
несколько выборов сериализованы. Ошибка history не удаляет уже выбранное лицо,
но показывается и не вызывает автоматический повтор при неизвестном commit.
Симулятор задаёт recent membership явно и моделирует его обновление отдельно
от поиска документов. Проверки после всей логики: recent-only matching, raw XML
и скрытые attrs, неизвестные IDs, names только viewport, context copy,
повторный выбор/Cancel и side effects, write cancellation/unknown result.

### Уточнённое задание: employee criteria (B08.02)

EmployeeListSearchForm наследует TemplateListSearchForm, client482×184;
EmployeeBlock8,8,height24, растягивается по ширине; нижняя list-panel100 над footer40.
Button блока0,0 72×23; input80,2, оставшаяся ширина. TemplateList удаляет одну
выбранную позицию и добавляет И/ИЛИ к последующим строкам, default OR.
Inline parser — EmployeeParser(EmpData,true): Состояние<5 (включая уволенных),
1–3 части имени, 4/5/2 комбинации русских RL и латинских полей; **не** фильтр
текущих получателей сообщений. Несколько выражений разделены `,`/`;`.
Восстановление имён выбранных кодов использует GetEmployee без active-only фильтра.

TwoEmployeesListsSearchForm346×288: две независимые list-panel (y0/120), footer40;
upper block8,8, нижний8,128; lists8,48 242×69 и8,168 248×69;
Delete274,48/168 64×24. Нет И/ИЛИ; сохраняет value и value2 отдельно (DIV-024).
Проверка конструктора уточнила: оба блока явно получают EmployeeParser(EmpData,true),
как обычный employee list (базовый Parser заменяется после InitializeComponent).
Первый Label="От". Кнопки обоих вариантов открывают Web.UserDialog:
внешняя HTML composition/точные remote filters остаются непроверенными.

Сначала порт ISearchEmployeeReader: bounded inline candidates и batch names только
видимых выбранных IDs; SQL-provider с source historical filter, simulator с
явными русскими/RL/латинскими полями и состоянием. Не переиспользовать active-only
MailingListService и не менять его контракт. Domain EmployeeSearch добавить opt-in
literal-punctuation parsing только для нового B08 input (DIV-047), default прежний.
Detached draft сохраняет исходные CSV/mode и обе стороны, разрешает имена лишь
для viewport; lookup failure не удаляет отсутствующие IDs. External chooser
должен подключаться отдельно, без незаметного перехода на другую форму/production URL.
Tests/GUI — после всей логики: уволенный в history, недоступное имя, stale resolution,
literal punctuation, cancel, две независимые стороны, bounded candidate reads.
Inline orchestration по DIV-048: latest bounded подсказки, Enter — явное
атомарное добавление однозначного ввода, выбор popup — отдельное действие.
До восьми кандидатов на expression, максимум32 выражения и общий deadline30s.
External chooser callback отдельный; parent закрывает и дожидается дочернего окна.

### Уточнённое задание: хранилище (B08/B09.g)

Фактический call path: ХранилищеSearchForm → **SelectArchiveDialog(ArchiveID,true)**
(не ArchiveChooseDialog). Parent client346×143: название16,16 208×20,
Выбрать232,16 75×23; subnodes16,48 136×24; footer40. Data.Search.Image.Хранилище
конструктор всегда устанавливает usesubnodes=true, это производная видимость
для обоих storage conditions, не повод переписывать XML при Read.
Child client292×273: DTree0,0 292×232; OK120,243 75×23, Cancel205,243 75×23.
FixedDialog; выбор родительского узла разрешён; double-click принимает выбранный.
DTree Parent IS NULL roots, код0 исключён, таблица dbo.Хранилища(Parent,L,R).

Добавить IStorageLookupReader: bounded children, route со sibling-page offsets
для восстановления выбора, точный name/HasChildren. SQL2008R2-compatible
read-only provider; отдельные явные parent facts simulator (не выводить структуру
из кодов или документов). Cycle/orphan/depth guards обязательны. Core owns
latest queued reads, lazy children, detached selection, close/cancellation;
загружаемые списки и selected code не являются write-capability.
DIV-046 разрешает восстановить выбор и не терять 10-digit/невалидный импорт.
При ошибке/удалении исходный draft сохраняется, нет первого узла по умолчанию.
Tests/GUI после всей логики B08: >100 siblings, restored path, lazy expansion,
cancel/stale read, cycle, vanished ID, descendants flag before child expansion.

### Уточнённое задание: печатные формы поиска (B08/B09.g)

Call path подтверждён целиком: ТипПечатнойФормыSearchForm.SelectPrintFormDialog
действительно открывает SelectPrintingFormDialog. Это тот же source chooser,
но здесь он возвращает названия условий поиска, не инициирует печать B16.
Родитель client 402×166: список 8,8 305×108; Выбрать 322,8, Удалить 322,37,
ИЛИ 322,66, И 322,90; footer40. Пустой список автоматически открывает chooser.
Chooser client407×442: верх48 (Фильтр x63,y6,w128 и два checkbox y28),
splitter194/4/209, две группы типов/форм высотой360, footer34. Список форм
multiselect, OK включён только при выборе. Ввод фильтра снимает ограничение типа
и обновляет список форм; выбор типа показывает его формы независимо от фильтра.

GetDocPrintTypes использует EXISTS vwПечатныеФормы; PrintDataDALC.GetPrintForms
читает именно view (КодПечатнойФормы,КодТипаДокумента,ПечатнаяФорма), не сырую
таблицу с альтернативной локализацией. Общий список устраняет повторные названия;
выбор типа ограничивает view. Добавить отдельный IPrintedFormLookupReader,
bounded pages/валидацию/deadline в CatalogBrowser, provider и simulator с явными
form/type facts. Не придумывать связь по совпадению кодов. Core owns latest reads,
фильтр/type scope, multiselection и detached exact-name draft. WPF только отображает.
Никакого сканирования всех страниц при открытии, таймеров или синхронного ожидания.
Страничные действия в контекстных меню сохраняют исходную визуальную композицию.
DIV-044/045 фиксируют исправления фильтра/удаления до реализации.
Проверки после всей логики: scope/reset, duplicate names, paging, cancellation,
raw-name preservation, Cancel, автоматически открытый child и shutdown supervisor.

План типов записан до дополнительной реализации. Реализованы ITypeLookupReader,
read-only SQL/simulator adapters, portable DocumentTypePickerController и два
source-specific WPF окна. Fixed SelectTypeDialog сохраняет client 538×471 и
отсутствие Minimize/Maximize; sizable selected-list сохраняет resize border,
скрывая эти кнопки. Background/11-pixel Microsoft Sans Serif и ru captions
следуют source Form defaults/resources; WPF control rendering остаётся заменой.
Selected names разрешаются только для реализованных viewport containers.
19 новых тестов (включая два rollback SQL) прошли; полный suite 1005 PASS,
0 SKIP, 52 s. Supervised GUI проходит пять checks — три раздела,
child/default flag, detached cancel, exact duplicate removal, S-choice и owned
shutdown скрытого parent/child. Accessibility row names привязаны к видимому
тексту, а быстрый double-click ожидает завершения выбранного read.
Подробные evidence/ограничения: [catalog-validation.md](catalog-validation.md).
Matched legacy screenshots, native input/DPI и внешняя HTML picker composition
ещё не подтверждены. До их проверки B09 остаётся InProgress.
