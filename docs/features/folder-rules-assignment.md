# B05.03 — правила рабочих папок: уточнение задания агента

Current original CRUD restoration: [source-based assignment](folder-rule-crud-pattern-restoration.md).
It supersedes historical atomic CAS/delete claims; source field writes and individual
command boundaries are mandatory. Read-only preflight is not atomic authority.

Статус 02.10.2026: завершён статический анализ цепочек, authorized views и
автоматических DB callers; новая реализация и локальная приёмка завершены.
Контракт, доказательства и ограничения: [Folder rules](folder-rules.md). Выполнять вместе с
[общим заданием B05](../migration-agent-plan.md#10-b05--доступ-замещения-общие-папки-и-правила),
не переносить штамповые правила или добавлять несуществующие колонки.
B05.04 общих папок остаётся отдельным сценарием после этих правил.

## Фактические источники и цепочки

Baseline legacy — `cda8bc4eb27e7c72189ed40781b1d10cbebf1537`.

1. WorkFolderNode.filterItem_Click открывает PropertiesFolderRuleViewDialog(ID,
   name). View.GetFolderRules использует DALC/Documents/FolderRuleDALC и узкий
   объект Rule. Editor PropertiesFolderRuleSearchDialog использует полноценный
   Business/Documents/FolderRule, гидратируя запись по ID. Поэтому нельзя считать
   старый Rule с десятью полями полным контрактом хранения.
2. Editor.SaveRuleButton_Click проверяет доступность папки, дубликат условий,
   непустое правило, непустое/уникальное имя; затем FolderRule.SaveRule. Это
   сохранение, не применение. Exists/NameExists не исключают собственный ID;
   SaveRule ловит ошибку SQL и не возвращает надёжный receipt. Новая реализация
   должна явно показывать conflict/failure, не закрываться как успешная при ошибке.
3. View.ApplyRuleButton_Click выбирает первый выбранный rule. ApplyDialog выбирает
   ровно одну исходную Work-папку и IncludeSubfolders; root ID=0 передаётся как SQL
   NULL. Запрет назначения папки правила проверяется по тексту FolderName в форме,
   а по ID — в процедуре. После OK View вызывает ApplyFolderRule и RefreshDocs.
4. `Dialogs/RulesListDialog` работает со StampRule/StampChecksData. Это **другой
   subsystem**, не источник B05 folder rules.
5. DB export — `DbSchemas/01-Документы.schema.sql`: table ПравилаПапкиДокументов,
   view vwПравилаПапкиДокументов, trigger tПравилаПапкиДокументов_InsUpd и
   sp_ПрименитьПравилоПапкиДокументов. Читать объекты по имени, не по хрупкому offset
   строки (экспорт имеет mixed line endings). Ничего в этих объектах не менять.

## Полный контракт хранения

| Поле | Семантика |
| --- | --- |
| КодПравилаПапкиДокументов | Identity правила, immutable после создания |
| КодПапкиДокументов | Папка назначения; NOT NULL, FK |
| Режим | NOT NULL; 1 — отправляю, 2 — получаю сообщение; default 2 |
| РежимПоискаТипов | NOT NULL; flags 0 exact / 1 subtypes / 2 synonyms / 3 both; default 3 |
| КодСотрудникаОтправителя / Получателя | Nullable directional message conditions |
| КодСотрудникаПодписавшего / НеПодписавшего | Nullable signer / negative signer; процедура использует substitute-author identity и исключает type 101 |
| КодТипаДокумента | Nullable type anchor |
| КодЛица / КодОтсутствующегоЛица | Nullable person / negative person |
| КодДокумента / КодДокументаНеСвязаного | Nullable positive / negative relation anchor |
| Сообщение | Nullable varchar(300), Cyrillic_General_CI_AS |
| Описание | NOT NULL varchar(300), same collation; имя правила |
| Изменил / Изменено | Trigger-owned audit, NOT NULL; GETUTCDATE timestamp |

В таблице нет XML, Enabled, arbitrary action или IncludeSubfolders. Enabled option
в модели сохраняется как присутствие соответствующего typed значения; XML — API
legacy модели, не отдельная колонка. IncludeSubfolders — параметр **применения**,
не сохранённого правила. Не создавать такие колонки или имитировать их storage.
NotMessageText создан в allOptions/XML, но отсутствует в UI enumeration и DB
save/load. Он не включён в новый редактор и не обещан как persisted criterion.

## Matching и эффекты процедуры

- View разрешает правила только папок из vwПапкиДокументов. Trigger удаляет
  INSERT/UPDATE неавторизованной папки (кроме специального SQLService) и обновляет
  audit. INSERT affected-row count сам по себе не доказывает, что правило осталось.
- Scope NULL без subfolders — root; с subfolders — root плюс доступные папки,
  исключая destination. Scope folder с subfolders использует его L/R subtree,
  destination исключается. Scope=destination без subfolders возвращает no-op.
- Candidate берётся из vwДокументыВРаботе в scope. Mode требует message sender/
  recipient, равного владельцу **рабочей строки**, а не произвольному current user.
  Дополнительные message условия используются отдельными EXISTS; их нельзя
  незаметно сжать в одно сообщение по аналогии с B08 From→To.
- Type expansion включает anchor, строгие L/R descendants и sibling synonyms
  только под unnamed parent. Graph closure использует UNIQUE IGNORE_DUP_KEY и
  @@ROWCOUNT; цикл не следует объявлять бесконечным только из-за закомментированного
  NOT IN. Новый frontier traversal может быть эффективнее при той же семантике.
- Positive relation включает сам anchor и обе транзитивные стороны. Negative
  predicate повреждён: решение для нового ручного выполнения — DIV-057.
- Message LIKE применяет Inventory.fn_ReplaceKeySymbols к параметру. Перед новым
  literal contains mapping сопоставить конкретные замены с ранее утверждённым B08
  правилом экранирования; исходную строку сохранить, решение записать в DIV.
- Matching добавляется в destination только при отсутствии membership. Root
  membership удаляется, если исходный scope NULL; при non-root scope исходная
  папка сохраняется. Это не универсальный move и не end-work. Архив не удаляется.
- В процедуре нет явной общей transaction. По уточнению пользователя05.10.2026
  provider сохраняет именно original call boundary без новой outer transaction;
  [обязательное source-based задание исправления](folder-rule-apply-pattern-restoration.md)
  заменяет историческое требование собственного atomic matcher/receipt ниже.

## Порядок реализации

1. До Domain/SQL кода завершить сверку authorized folder views, всех option
   семантик, автоматических DB callers и изоляции owner/substitute/shared. Найденные
   исправления self-duplicate edit, swallowed SQL failure, caption-vs-ID scope и
   literal text зарегистрировать в едином DIV до применения. DIV-057 уже записан.
2. Domain: immutable snapshot/draft typed nullable criteria, mode/type flags,
   folder identity и full-field optimistic revision; bounded text с проверкой
   сохранения в исходном varchar без потери/усечения. Root — null. Никаких WPF/SQL.
3. Application: отдельные read/CRUD/preview-apply/apply ports. Preview read-only,
   captured rule revision + authorized source scope. Save не выполняет apply.
   Apply возвращает actual membership changes; no-op не создаёт history change.
   Повторная проверка revision/rights в write transaction, unknown outcome без retry.
4. SQL provider: параметризованные allowlisted statements; existing views для
   прав; NULL-safe equality и conflict checks без собственного ID. После trigger
   повторно прочитать receipt. Не менять DDL/procedure, не использовать MERGE/JSON
   SQL или другие features вне SQL2008R2. PostgreSQL получает тот же нейтральный порт.
5. Simulator: разные авторизованные employees/scopes, retained memberships,
   matching facts и graph cycles; fault hook до commit, immutable publication.
6. Core MVC: bounded queue, detached editor/apply snapshots, observed cancel/drain.
   WPF C# list/editor/scope chooser по компоновке трёх исходных форм; virtualization,
   ограниченный preview, отдельный modern lookup HTTP/browser seam без production URL.
7. После **всей логики** — tests/SQL rollback fixtures/supervised GUI; исправить
   failures, local commit и B05.04. Не писать тесты вместо отсутствующих workflow.

## Приёмка и оставшаяся неопределённость

CRUD: create/edit/no-op/own-ID exclusion, duplicate conditions/name, invalid flags,
varchar round-trip, missing/revoked folder, trigger-removed row, stale revision.
Apply: mode sender/receiver independently, subtype/synonym flags, NULL scope,
subtree/destination exclusion, cycle/negative relation, root removal, non-root copy,
no match/duplicate membership, cancellation/timeout/second-write failure/unknown commit.
SQL fixtures не выключают triggers или rights; всё DML откатывается.
GUI: создать → изменить → preview scope → применить → refresh → удалить; отмена
сохраняет draft/list; owner close во время apply; unexpected state всегда bounded.

## Завершённый предварительный аудит

fn_ТекущийСотрудник возвращает SID-сотрудника, optional common employee и один
уровень текущих замещений. Это не own-only view. WorkAuthorizationSql уже содержит
проверку уникального SID и locked write guard этой модели; применять её и к правилам.
CRUD доступен authorized владельцу папки/замещающему; создание папки остаётся own-only.
Legacy NULL scope может захватить root всех видимых employees и удалить их
размещения. Native путь снова следует original procedure; preview предупреждает
о scope, но не подменяет его own employee DML. Corrected simulator scope остаётся
отдельным. Исторический DIV-059 ниже пересмотрен в едином регистре05.10.2026.

Полный поиск CREATE objects в трёх schema exports выявил два automatic callers:
sp_ДоставкаСообщений (received rules) и sp_ОтправкаСообщения (sent rules).
Они читают физическую таблицу правил под server delivery contract; ручную процедуру
не вызывают. Received routing проверяет текст, sent routing текст не проверяет.
Новый SQL клиент сохраняет правила в той же таблице, поэтому эти существующие
server callers продолжают действовать; DDL/их алгоритмы не меняются в B05.03.
Их точное production выполнение и внешняя доставка остаются B06/B20 validation.
Simulator должен явно различать ручной matcher и эти два automatic режима.

GetFolderRuleOptions предлагает девять критериев каждого mode; NotMessageText
есть в allOptions/XML, но отсутствует в UI enumeration и DB save/load. Не добавлять
его в редактор/storage. Mode switch отключает противоположный participant.
fn_ReplaceKeySymbols заменяет tab/LF/CR/NBSP на пробел и экранирует [, _, %;
это уже буквальный contains, а не wildcard UI. Сохранить raw текст и применять
эквивалентную копию при matching. Не создавать вымышленный DIV для уже literal LIKE.

Статически подтверждены эти источники; production права, конкурентная legacy
запись, SQL2008R2 runtime и automatic delivery execution ещё не проверены.
