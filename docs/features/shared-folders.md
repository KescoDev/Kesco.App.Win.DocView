# B05.04 — общие рабочие папки

A-DEV-06: SharedFolderMembershipWindow использует однократный observed shutdown
с completion после actual Closed; independent command cleanup выполняется также
после ошибки предыдущего drain. Существующие права, подтверждения, reconciliation
и server-visible writes сохранены. [Handoff и сохранённый F06 reopen failure](../audits/agent-a-search-workflow-handoff.md).

Native grants уточняются по [original individual command assignment](shared-grants-pattern-restoration.md)
05.10.2026. Исторические claims whole-grant atomicity/no-op ниже superseded:
отдельные original операции, mandatory SetRights audit, truthful partial/quarantine.

Реализация следует [детальному заданию](shared-folders-assignment.md) и
[DIV-060/061](../legacy-divergences.md). Источники: WorkFolderNode,
SharedWorkFolderNode, ShareWorkFolder, PropertiesSharedWorkFolderDialog,
SharedFolderDALC, отключённые DocGrid shared loaders и исходные SQL views/triggers.
Это восстановление отключённого workflow с исправлением owner/recipient scope,
а не заявление полной runtime parity с legacy.

## Границы полномочий

Общие папки — отдельный корень основного дерева и отдельный SharedDocumentContext.
Чужой владелец не становится рабочим сотрудником замещения. ReadOnly разрешает
чтение; FullAccess дополнительно разрешает add/remove расположений только
выбранной общей папки. Нет end-work владельца, root mutations, прочтения его
сообщений, folder CRUD/rules или implicit прав редактирования/печати документа.

SQL повторно проверяет SID текущего оператора, shared grant через исходную
fn_ТекущийСотрудник и независимую видимость vwДокументы. Физические memberships
чужого owner читаются только через этот отдельный guarded provider, поскольку
обычный vwДокументыВРаботе не включает shared owner. Основной work guard сохранён.
Несколько ancestor grants объединяются по MAX прав. Неотображаемый parent
проецируется как корень UI; дерево БД не переписывается. Неизвестное значение прав
не выдаёт доступ. Медиа, сообщения, лица и links повторно проверяют тот же scope.

Прямые grants управляются только actual SID владельца non-root папки, включая
DELETE, для которого исходный trigger не содержит отдельной проверки. Add по
умолчанию ReadOnly; существующее право не понижается повторным Add. Checkbox
сразу записывает права выбранного набора; Remove требует подтверждения; Close
сохраняет уже подтверждённые операции. Recipient properties показывают owner и
effective access, без списка всех получателей. Срока shared grant в схеме нет;
замещение и common recipient учитывает существующая серверная функция.

## Запись и история

Grant edits используют исходные отдельные autocommit-команды с предварительным
чтением и независимыми receipts; уже подтверждённый prefix не откатывается
при поздней ошибке. Same-value rights UPDATE сохраняет original audit effect.
Membership использует исходный vwДокументыВРаботе и независимые команды в порядке
ввода, без base-table bypass/outer transaction. FullAccess не разрешает обойти
исходный view: если owner membership не виден ему для DELETE, операция запрещена
до отправки; такой shared removal capability сейчас недоступен. Native view
refusal/unknown response не превращается в успешный receipt. Архив и файлы сохраняются.
DDL, views, процедуры и triggers импортированных БД не менялись.

WorkHistory хранит SharedFolderKey и целое фактическое действие. Undo/redo заново
проверяет grant и не удаляет preexisting memberships. Подтверждённая запись
сохраняется при поздней отмене; неизвестный исход не повторяется автоматически.
Контроллер блокирует дальнейшие записи до явной успешной сверки. Ошибка refresh
после commit не отменяет уже записанную историю.

## Слои и асинхронная работа

- Domain: SharedFolderKey, immutable snapshots, typed access и read context.
- Application: SharedFolderService и независимые shared/grant ports; validation,
  safe receipts, cancellation/deadline 30 секунд, структурированные безопасные логи.
- SQL provider: SharedFolderSql/SqlSharedFolderStore через отдельную сборку
  DataAccess; параметризованные SQL2008R2-compatible statements, authority/locking.
- Simulation: SimulatedSharedFolderStore, отдельный incoming owner, inherited
  grants, revocation, независимое скрытие документа и ошибки до публикации snapshot.
- Presentation.Core: SharedFoldersViewModel отменяет устаревшие navigation/card
  reads; SharedFolderCommandsViewModel владеет bounded queue capacity 1.
  ArchiveWorkspaceViewModel объединяет только визуальные проекции контекстов.
- WPF: SharedFolderAccessWindow и SharedFolderMembershipWindow, C# visual tree,
  owned modeless children, виртуализированный grid, наблюдаемое закрытие/дренирование.

Navigation читается лениво при открытии shared root, максимум 10000 узлов;
документы — страницами 100 (порт максимум 200), карточка только выбранного
документа. Write ограничен 100 документами или 100 grant edits. Новых таймеров
нет; refresh/reconciliation использует существующие событийные входы B07.
Переносимые ViewModels не зависят от WPF и могут обслуживать другой UI framework.

## Визуал и проверка

Сохраняются общий левый tree/DocGrid и правый viewer, employee/right columns,
Add/Remove/full checkbox в owner окне и отдельные recipient properties.
WinForms controls заменены WPF DataGrid/CheckBox и owned modeless windows.
Shared membership editor — отдельный ограниченный вход; legacy MoveDocDialog
не является доказательством права на смешанную own/foreign batch операцию.
Такая объединённая операция здесь не заявляется реализованной. Current visual
target — приблизительное сходство по source composition, без измеренного процента.

Проверки: SharedFolderTests (11), SharedFolderCoordinationTests (6),
SharedFolderSqlStandTests (7). SQL fixtures работают в rollback-only транзакциях
с исходными triggers и проверяют actual owner, ReadOnly/FullAccess, независимые
document права, наследование, no-op/CAS, отказ чужого DELETE и rollback после
первой grant/membership записи. Savepoint fault injection проверяет atomic SQL
statements, не имитирует потерянный ответ COMMIT реального сетевого соединения.

Test-DocViewSharedFolders.ps1 проверяет lazy pages, denied команды, properties,
scoped add/remove и history, immediate grants, сохранение FullAccess после reload,
а также закрытие Main вместе с grant/picker children и фактический выход PID.
Toggle regression проверяет серверную строку, не только состояние флажка.
Весь сценарий supervised: overall 300 секунд, step 35 секунд, ограниченные
UIA/diagnostic calls и cleanup только принадлежащих ему процессов.
Снимки/result/state хранятся в TEMP, не Git. Native mouse/keyboard parity этим
семантическим UI Automation сценарием не утверждается.

Сборка Release: 0 warnings/errors; финальный SQL-enabled прогон 1136 PASS,
0 skips (1m25s). Первый прогон: 1135 PASS, 1 failure прежнего decoder-cancellation
теста; отдельно он прошёл, затем весь прогон прошёл. Причина единичного сбоя
не установлена; timeout не повышался. Shared GUI: 11 PASS, rule GUI regression:
10 PASS, actual owned exit в обоих. Снимки recipient properties и owner grants
визуально просмотрены. Первый checkbox checkpoint обнаружил UIA Toggle без Click:
View теперь обрабатывает state events, а regression проверяет row и reload.
Сводка — [migration-progress.csv](../migration-progress.csv).

## Открытые границы проверки

SQL выполнялся на стенде 2022; совместимость синтаксиса не доказывает запуск на
2008 R2. Production grants/UDP, реальные common/substitution recipient expiry,
concurrent legacy writes, полный permission corpus и matched legacy screenshots
остаются B19/B20. Симулятор не воспроизводит всю production document-rights модель;
удаление собственной папки вне его shared store не является SQL atomicity proof.
Имена/карточки внешнего Web lookup остаются deferred; HTTP/browser seam — B10.
Automatic routing B05.03, собственный Work и замещения не расширялись shared правами.
