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
