# B05.04 — подробное задание общих рабочих папок

Статус 02.10.2026: локальная реализация и стендовая проверка завершены.
24 feature tests, SQL с исходными triggers, 11 supervised shared GUI checks,
10 regression rule GUI checks; общий прогон 1136 PASS, 0 skips.
Контракты и открытые production границы: [Shared folders](shared-folders.md).
Выполнять после B05.03 по [общему заданию](../migration-agent-plan.md#10-b05--полный-доступ-правила-и-общие-папки).
Baseline cda8bc4; восстановление отключённой функции и исправления — DIV-060/061
в [едином регистре](../legacy-divergences.md). Это решения Codex по делегированию,
а не новое индивидуальное согласование пользователя.

## Исходники и полный путь

- WorkFolderNode.On_MouseUp/shareItem_Click: только собственная non-root папка
  открывает ShareWorkFolder. FillList читает прямые grants; Add создаёт ReadOnly,
  checkbox меняет выбранные права, Remove подтверждается. Запись происходит сразу,
  OK закрывает окно, это не общий Save/Cancel draft.
- SharedWorkFolderNode.LoadSubNodes/Populate: root «Общие папки», наследуемые узлы,
  ReadOnly/FullAccess icon/style; PropertiesSharedWorkFolderDialog показывает
  владельца и список. SharedFolderDALC.GetFolders/GetFullAccessFolders фильтрует
  owner по текущему employee, поэтому входящий чужой grant может теряться.
  Rights(id, employee) путает owner с recipient: нельзя переносить этот запрос.
- DocGrid.LoadSharedWorkFolderDocs/LoadFullAccessFolderDocs и оба worker тела
  отключены. Закомментированный GetWorkFolderDocs использует current employee,
  хотя work trigger ставит owner по папке. В Main общий root сейчас не подключён;
  MoveDocDialog подключает FullAccess root для расположений. Удаление/добавление
  передаёт WorkNode.Emp=current: это не доказательство права на owner root.
- SharedWorkFolderStyle запрещает IsDBDocsFullAccess, FullAccessFolderStyle
  наследует общий DB стиль. Серверная document authorization независима.
  SharedWorkFolderNode.rename/move пытается UPDATE derived shared view; recipient
  не получает отдельного дерева и личного названия. Ни новый virtual hierarchy,
  ни собственные rename колонки добавлять нельзя.

## Снимок SQL и выводы

ПапкиДокументовОбщийДоступ: ID, FolderID, recipient КодСотрудника, Права tinyint
(0 read / 1 change), Изменил, Изменено. Unique (FolderID, recipient), audit trigger.
Нет срока, recipient-specific caption/parent, отдельного shared membership.
vwПапкиДокументовОбщийДоступ берёт grants для fn_ТекущийСотрудник и распространяет
L/R subtree владельца. Несколько shared ancestors могут повторить child и дать
разные права: effective access = MAX для одного (owner, folder).

vwПапкиДокументов — own/common/substitute; vwДокументыВРаботе тоже ограничивает
employee этим набором. Для shared owner требуется отдельный guarded read физической
ДокументыВРаботе, совместно с shared view и vwДокументы/vwКодыДокументов. Нельзя
заменить стандартный work guard или выдавать весь owner workspace. Parent вне
visible shared subtree становится presentation root; DB Parent не переписывается.

Grant trigger InsUpd требует folder в vwПапкиДокументов и записывает реального
оператора; Delete trigger grants в снимке отсутствует. Поэтому каждый write,
включая DELETE, обязан сам проверить actual SID owner, folder и captured revision
под блокировкой. Shared access не добавляет строк ПраваДокументы и не разрешает
export/print/sign/edit contents без отдельных полномочий этих функций.
Work trigger после INSERT ставит employee владельца папки и аудит actor; receipt
надо перечитать. Изменение shared membership не читает сообщения owner.

## Матрица

| Контекст | Видимые shared документы | Membership одной доступной папки | Grant CRUD | Folder CRUD/rules/owner end-work |
| --- | --- | --- | --- | --- |
| Owner actual SID | по обычным work/document правам | обычный Work | да, non-root | существующая owner политика |
| Recipient ReadOnly | shared subtree И отдельные document права | нет | нет | нет |
| Recipient FullAccess | то же | add/remove только данной full папки | нет | нет |
| Common/substitute recipient | grants через текущую SQL функцию | то же effective access | нет для чужого owner | существующая substitution политика, отдельно |
| Нет/отозван grant, outsider, forged owner | нет | нет | нет | нет |

Истёкшее замещение перестаёт приносить recipient grants. Shared grant собственного
employee сроков не имеет. Не добавлять выдуманное expiry поле. Rename/move/delete
глобальной чужой папки запрещены; root другого owner нельзя использовать для
end-work или hidden membership reads. Документы без document rights остаются
невидимыми даже при FullAccess. Recipient свойства показывают owner/effective
права, а не неавторизованный список всех сотрудников.

## Обязательная последовательность реализации

1. Domain: отдельный SharedFolderKey/Snapshot/read context, access enum 0/1,
   прямой grant с full audit CAS; bounded navigation <=10000, pages <=200 и write
   <=100 документов. Не представлять shared owner как ArchiveEmployee замещения.
2. Application: ports shared navigation/list/card, owner grants и shared membership;
   deadline/cancel/receipt validation, safe log, no retry unknown write. История
   хранит shared origin и переигрывает только через shared guard.
3. SQL: отдельный provider через DataAccess, параметризованные SQL2008R2 statements,
   view authority + MAX inheritance, current SID/common/substitution locking;
   write блокирует grants и folder hierarchy, повторно проверяет FullAccess/document
   права, сохраняет owner/actor и post-trigger actual transitions. CRUD grants
   атомарный captured-set CAS, no-op не обновляет audit, удаление не удаляет архив.
   Schema/triggers/procedures неизменны.
4. Simulator: отдельные incoming RO/full, nested/overlap grants, явный revoke,
   direct owner grants, fault до публикации, immutable snapshot. Не утверждать
   эмуляцию всей production document-rights модели.
5. MVC: отдельный shared navigation/read owner в общем Main workspace; shared root
   и folders имеют свои automation identity. Existing Work capabilities не
   распространяются. Очереди bounded/event-driven, stale reads отклоняются,
   owner close отменяет/дренирует children. Одно окно owner grant management с
   immediate confirmed writes; FullAccess membership editor отдельным workflow.
6. WPF C# visual: общий root в левой navigation, документы в существующем DocGrid,
   общий viewer/messages через typed shared read context; отсутствие foreign
   read-mark actions. Owner окно: список employees/rights, Add/Remove и full checkbox;
   recipient properties: owner/effective access. Сохранять ~80% source composition,
   virtualization и lazy metadata/media. Lookup web URL остаётся deferred; локальный
   typed lookup с ID validation, browser/HTTP seam B10 не обходится.
7. После всей логики: unit/service/provider contracts, rollback-only SQL fixtures
   с исходными triggers, supervised GUI с finite overall/step deadlines. Проверить
   RO/full/outsider, inheritance/overlap, missing parents, revoked stale context,
   mixed grant CAS/rollback, owner-only CRUD, no-op and complete undo/redo, media
   access guard, shared/own/substitution isolation и actual owned shutdown.

Готовность: корректная матрица через каждый вход, без расширения document прав
или изменения БД. Production/SQL2008R2/concurrent legacy/real common employee
ограничения отдельно; затем B10 по оставшимся detailed assignments.
