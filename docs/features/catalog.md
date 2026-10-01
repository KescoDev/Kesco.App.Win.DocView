# B09 — каталог, организация и справочники

Реализация по B09.01 a–h из [подробного задания](../migration-agent-plan.md).
Legacy: CatalogNode family, PropertiesCurrentPersonDialog (файл
PropertesCurrentPersonDialog.cs), SettingsGroupOrderDialog,
DocTreeSPDALC и sp_TreeSubNodes/sp_DocsList/sp_DocFullPath/sp_ПередатьАрхивнуюПапку.

Текущая фаза — **логика**, не tests/GUI acceptance. Реализованы Domain codec,
нейтральные read/settings/share/lookup ports, Application deadlines/logging,
SQL2008R2-compatible provider и simulator; подключена MVC/View composition.
Добавлены portable LookupController и отдельный picker View с detached draft,
original-value preservation, single/multiple choices и per-type S/C flags.
Factory подключён в Program/MainWindow и передаётся редактору B08.
Это ещё не означает визуальную приёмку всех pickers или закрытие B09.01/g. Сценарии
должны соблюдать mandatory [legacy композицию](../legacy-ui-composition.md).
Компиляция проходит, runtime SQL/новые tests/GUI ещё не подтверждены.
DIV-031–035 записаны до изменений. Production parity не заявляется.

ArchiveWorkspaceController объединяет Work, закреплённые DocumentNode и Archive
в одном дереве/DocGrid. WorkItemId остаётся отдельной nullable capability;
каталожные строки не получают фиктивного рабочего расположения. Переключение
контекста отменяет старые metadata/media/automatic marks. Preview и сообщения
получают DocumentReadContext; SQL повторно проверяет work membership, catalog
path/preferences либо доступный root/target с непосредственной связью.

Read-only загрузка закреплений читает существующее КодыДокументовСвязующих:
исходная ASCII-строка до 1000 символов сохраняется для CAS, недоступные IDs
не удаляются. Root показывает union непосредственных оснований/вытекающих,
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
Открыты: source MenuList popup для добавления DocumentNode, полная проверка
lookup layouts, InfoGrid группировка одинаковых sender/date, DocControl sections
B10, B08 Search/Found composition и runtime screenshot baseline. Полная
визуальная приёмка MainWindow не заявляется.

Существующий набор после изоляции DecoderProcessCollection: 902 PASS, 0 SKIP,
55 s. Это regression evidence ранее реализованных областей, не новая B09
проверка. Новые unit/service/SQL tests и simulator GUI следуют после всей логики.

CatalogPath — `|`, `|\L:id`, `|\T:id`, LT/TL сочетания. Подуровень типа
заменяет T-компонент. Unknown/duplicate/overlong segments отклоняются;
путь не превращается в root при ошибке. L:0 — отсутствие контрагента без
organization либо внутренние документы при выбранной organization.
CurrentOrganizationId/PersonId/ExecutingEmployeeId имеют разный смысл.

Read API не создаёт/не сбрасывает настройки. Explicit preferences workflow
проверяет доступную vwЛицаХолдингаСотрудника organization и CAS пяти своих
полей; остальные настройки не перезаписывает. NULL organization разрешается
только существующим серверным правилом ролей 11/12/21. Без доступной настройки
нужен явный выбор; данные не расширяются произвольным default ID.

Дерево, список, resolve path и share используют authorized views, одни даты
Filter2Date/UTC и L/R/прямое совпадение типа в зависимости от Sublevels.
Nested type children и следующая группировка возвращаются вместе в legacy
level/L/caption порядке, с дополнительным стабильным ключом. Страницы —
100 (предел API 200) плюс одна look-ahead row; между страницами нет snapshot.
Полный каталог больше TOP 1001 доступен постранично, не в одном UI buffer.

Передача папки — отдельный authorization workflow. Подтверждение содержит
path/preferences/recipient; одна write transaction повторно проверяет их,
получает текущий состав и выдаёт только ТипПрав=8 незащищённым документам
без имеющихся прав. Нет ownership/work transfer/будущей подписки и auto retry.
Unknown outcome требует refresh; отмена ответа не является доказательством rollback.

Локальный read-only исходный procedure benchmark внутри rollback:
organization=1, без связанных документов — 0 nodes/206 ms, 0 docs/66 ms.
Это не нагрузочный результат. Неограниченная materialization подтверждена
исходными SQL-процедурами; provider paging выбран для обязательного memory bound.
Stand без настроек/holding business project не подтверждает populated catalog:
для SQL semantic tests нужны допустимые rollback-only fixtures.

SimulatedCatalogStore — явный тестовый adapter, не SQL fallback. Имеет copy/publish
grants, CAS и injected time/precommit fault, не эмулирует SQL collation/trigger rights.
CatalogController владеет одной очередью с capacity=1, заменяет устаревший read,
сохраняет write ownership, ограничивает загруженные tree nodes и history.
Все ресурсы закрываются владельцем; UI layout/визуализация остаются в WPF.
