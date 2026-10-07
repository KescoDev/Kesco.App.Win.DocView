# B09 — каталог, организация и справочники

A-DEV-06: A-owned LookupWindow блокирует устаревший double-click при loading,
показывает loading/empty feedback, задаёт фокус и дожидается actual Closed после
однократного cleanup. [Результат и ограничения](../audits/agent-a-search-workflow-handoff.md).
Публичный LookupViewModel contract и B-reserved Views этим не изменены.

Current DIV-032 correction: [original full-path RPC assignment](catalog-resolve-pattern-restoration.md) supersedes historical unified resolve/date and no-settings-effect statements. Native source matching/effects stay server-owned; MVVM reconciles returned settings.

Current DIV-031 correction: [original metadata RPC assignment](catalog-read-pattern-restoration.md) supersedes the historical own SQL/full display selection below. Original procedures/settings effects retained; client visual pagination stays lazy.

Реализация по B09.01 a–h из [подробного задания](../migration-agent-plan.md).
Legacy: CatalogNode family, PropertiesCurrentPersonDialog (файл
PropertesCurrentPersonDialog.cs), SettingsGroupOrderDialog,
DocTreeSPDALC и sp_TreeSubNodes/sp_DocsList/sp_DocFullPath/sp_ПередатьАрхивнуюПапку.

Текущая фаза — **проверки и GUI-доработка** после реализации бизнес-контрактов
B09.01 a–h; этап не закрыт. Реализованы Domain codec,
нейтральные read/settings/share/lookup ports, Application deadlines/logging,
SQL2008R2-compatible provider и simulator; подключена MVC/View composition.
Добавлены portable LookupViewModel и отдельный picker View с detached draft,
original-value preservation, single/multiple choices и per-type S/C flags.
Factory подключён в Program/MainWindow и передаётся редактору B08.
Это ещё не означает визуальную приёмку всех pickers или закрытие B09.01/g. Сценарии
должны соблюдать mandatory [legacy композицию](../legacy-ui-composition.md).
Компиляция проходит; новые unit/service/controller и SQL-проверки выполнены.
Подробные результаты и открытые проверки — [catalog-validation.md](catalog-validation.md).
DIV-031–039 поддерживаются в едином register. Production parity не заявляется.
Типы теперь используют отдельные source-specific TypeSelectionWindow →
DocumentTypePickerWindow, без archive filters на directory. Layout/call paths,
отдельные порты и принятые отличия описаны в [catalog-lookup-layouts.md](catalog-lookup-layouts.md).
18 дополнительных type tests и supervised GUI прошли; matched legacy visual
acceptance и другие справочники ещё не закрыты.

ArchiveWorkspaceViewModel объединяет Work, закреплённые DocumentNode и Archive
в одном дереве/DocGrid. WorkItemId остаётся отдельной nullable capability;
каталожные строки не получают фиктивного рабочего расположения. Переключение
контекста отменяет старые metadata/media/automatic marks. Preview и сообщения
получают DocumentReadContext; SQL повторно проверяет work membership, catalog
path/preferences либо доступный root/target с непосредственной связью.

Read-only загрузка закреплений читает существующее КодыДокументовСвязующих:
исходная строка до 1000 символов сохраняется для CAS, недоступные IDs
не удаляются. Legacy whitespace/+ поддерживаются; повреждённые tokens дают
warning и блокируют запись списка, но не чтение корректных узлов (DIV-037).
Изменённый CSV — только canonical positive ASCII. Root показывает union непосредственных оснований/вытекающих,
два дочерних direction-узла читаются лениво и не рекурсируют по циклам.
Сохранение меняет только это поле с транзакционной проверкой новых IDs.

Resolve восстанавливает настоящий nested-type route и только одну страницу
каждого нужного родителя. F5/уведомление перечитывает настройки и сохраняет
ветку, offset и доступную карточку при неизменном контексте. Изменившиеся
настройки требуют корня; исчезнувший тип отделён от ошибки провайдера и
повреждённой иерархии. Используется ближайший известный доступный предок.
DocGrid «Перейти к папке…» лениво читает связанные лица выбранного документа,
не глобальный справочник; dismissal отменяет и дренирует detached controller.

WPF MainWindow теперь использует источник 309/8/right, tree/InfoGrid/DocGrid,
все три placements сообщений и исходный порядок меню. Выбор архива и editors
grouping/document date построены по Designer/resx соответствующих legacy форм.
Owner close ждёт фактического закрытия lookup/organization/share после их задач.
MenuList popup подключён под исходной Links toolbar button: 296×200, два
direction roots, lazy field/type groups, direct relation leaves и нижняя
«Показать в каталоге». Кнопка доступна только после маленького authorized
presence read. Pin/CAS выполняется после actual close, затем выбирается root.
Type grouping threshold/sort передаются immutable snapshot; пользовательское
хранение этих display settings — B02.02. Leaf opening — именованный B10 port,
не замена на work dialog. Field groups требуют доступных targets (DIV-036).
DocDisplay standard/full formatting перенесён в Presentation.Core; SQL не
форматирует названия leaf. Root caption включает текущую organization caption.
Notification reconciliation сохраняет message page и неизменённый image view;
при изменении изображения refresh сохраняет page/zoom/rotation под typed context.
Ошибочный lookup token теперь виден в detached draft и не исчезает при другой
правке; Apply требует явного удаления/замены. Caption с `;` не заменяется пробелом.

Открыты: завершение и расширение stage GUI, полная проверка
lookup layouts, InfoGrid colors относительно времени изображения, DocControl sections
B10, B08 Search/Found composition и runtime screenshot baseline. Полная
визуальная приёмка MainWindow не заявляется.

До B09 набор после изоляции DecoderProcessCollection: 902 PASS, 0 SKIP, 55 s.
Новая проверочная фаза добавила 82 B09 test и два regression tests координации
уведомлений. Общий набор и GUI проверяются после исправлений; mandatory visual
acceptance учитывается отдельно от функционального результата.

CatalogPath — `|`, `|\L:id`, `|\T:id`, LT/TL сочетания. Подуровень типа
заменяет T-компонент. Unknown/duplicate/overlong segments отклоняются;
путь не превращается в root при ошибке. L:0 — отсутствие контрагента без
organization либо внутренние документы при выбранной organization.
CurrentOrganizationId/PersonId/ExecutingEmployeeId имеют разный смысл.

Первый session Load сохраняет исходные initialization/fallback/activity эффекты
sp_Настройки; дальнейший Reload читает без них. Provider не вставляет SID/defaults
самостоятельно. Explicit preferences workflow проверяет доступную
vwЛицаХолдингаСотрудника organization и CAS пяти своих полей; остальные настройки
не перезаписывает. NULL organization разрешается только существующим серверным
правилом ролей 11/12/21. [Исправление DIV-034](catalog-settings-pattern-restoration.md).

Дерево и список используют исходные sp_TreeSubNodes/sp_DocsList; порядок дерева
сохраняется, а lazy visual pages ограничены исходным результатом. Список сохраняет
TOP1001 без расширения серверной выборки; UI сообщает о достижении границы.
Resolve вызывает исходную sp_DocFullPath: она проверяет Сохранено, тогда как
список проверяет ДатаДокумента. Noncatalog hint может сбросить фильтр документа;
клиент принимает только независимо подтверждённый исходный эффект и перестраивает
lazy navigation. Нет собственного SQL matcher, новой записи настройки или
атомарности read preflight с RPC. Между отдельными чтениями нет snapshot.

Передача папки — отдельный authorization workflow. Подтверждение содержит
path/preferences/recipient; read-only preflight проверяет известные изменения,
затем original sp_ПередатьАрхивнуюПапку сама получает состав и выдаёт ТипПрав=8
незащищённым документам без имеющихся прав. Новая client transaction/own grant
INSERT удалены. Preflight не гарантирует атомарный CAS до commit. Нет ownership/
work transfer/будущей подписки и auto retry. Actual return count наблюдается лишь
после успешного RPC; unknown outcome требует refresh, отмена ответа не доказывает
rollback. [Исправление DIV-033](catalog-share-pattern-restoration.md).

Локальный read-only исходный procedure benchmark внутри rollback:
organization=1, без связанных документов — 0 nodes/206 ms, 0 docs/66 ms.
Это не нагрузочный результат. Неограниченная materialization подтверждена
исходными SQL-процедурами; provider paging выбран для обязательного memory bound.
Stand без настроек/holding business project не подтверждает populated catalog:
для SQL semantic tests нужны допустимые rollback-only fixtures.

SimulatedCatalogStore — явный тестовый adapter, не SQL fallback. Имеет copy/publish
grants, CAS и injected time/precommit fault, не эмулирует SQL collation/trigger rights.
CatalogViewModel владеет одной очередью с capacity=1, заменяет устаревший read,
сохраняет write ownership, ограничивает загруженные tree nodes и history.
Все ресурсы закрываются владельцем; UI layout/визуализация остаются в WPF.
