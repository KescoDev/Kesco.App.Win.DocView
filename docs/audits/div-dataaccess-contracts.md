# Аудит DIV и контрактов DocView ↔ SQL Server

Актуальная независимая disposition Agent A (branch audit/codex-agent-a-remediation):
[source audit и результаты исправлений](dataaccess-current-disposition.md).
Новые CSV-поля CurrentDisposition/CurrentEvidence/CurrentLimitations показывают
текущее состояние отдельно от historical Status/Finding. Preserved означает
статический/current focused contract review, не production или SQL2008R2 parity.

**Актуализация после уточнений пользователя 05.10.2026:** **паттерны доступа к БД
из DocView с точки зрения серверной СУБД не меняются**. Расхождения DIV допустимы
в этих границах; отдельно назван запрет клиентской записи в поля таблиц, в которые
legacy-клиент не писал. Это включает проверку назначения read/write operations
и server side effects, не только column list. Текст ниже и `Status` исходного CSV
фиксируют **первую, более широкую трактовку** правила. 17 `ConfirmedContractChange`
подтверждают различия contracts, но **не являются 17 доказанными нарушениями
нынешнего правила без сопоставления server-visible access patterns**.
21 `NeedsContractEvidence` также не означает автоматическую необходимость
восстановления любого старого .NET API/выборки. Последним поручением пользователь
возобновил исправление явных нарушений и продолжение миграции. Проверка сравнивает фактические read/write operations,
write targets и обязательные server effects; отсутствие DDL для этого недостаточно.

05.10.2026. Проверка по прямому поручению пользователя после введения запрета
изменять DataAccess-контракты решениями агента. Legacy baseline `cda8bc4`, modern
HEAD начала проверки `51f52bb`, плюс незакоммиченная B13-логика.

`SectionSha256` в CSV: SHA-256 от UTF-8 без BOM, окончания строк приведены к LF,
весь раздел от `## DIV-###` до следующего `## DIV-###` обрезан по краям Trim.
Вложенные заголовки/групповые проверки входят в раздел. При повторной проверке
05.10.2026 пересчитаны fingerprints всех123 записей по этому единому правилу:
прежний способ не был указан и не воспроизводился для двух полных разделов
(DIV-030/077). Finding, источники, классификация и решения не менялись.
Это не исправление SQL adapters.

**Результат: соответствие всей истории новому ограничению не подтверждается.**
Найдены 17 DIV с реализованными изменениями границ транзакций, подменой процедур
или изменением серверных эффектов. Ещё 21 SQL-связанный DIV требует отдельного
сопоставления wire-параметров/результатов и эффектов. Неизменность DDL и успешные
тесты стенда не являются доказательством неизменности DataAccess-контракта.

Проверены учёт и история всех DIV-001–123: 123 уникальных текущих ID, без пропусков;
в Git-истории есть 120 ID, отсутствующих в текущем реестре нет. DIV-121–123 на момент
аудита ещё не закоммичены. Персональная карточка каждого ID, категория и доказательства
находятся в [инвентаризации](div-dataaccess-contracts.csv). Это отчёт аудита, не второй
реестр решений: единственный реестр остаётся [legacy-divergences](../legacy-divergences.md).

## Граница и метод проверки

Контракт включает объект/процедуру и последовательность вызовов, имена, SQL-типы,
размеры, NULL/default и смысл входных/выходных параметров, return code, наборы и
структуру результатов, mapping, ошибки, autocommit/транзакции и внешние эффекты.
Асинхронный .NET API, иной внутренний DTO или фильтрация уже полученных разрешённых
данных в Application сами по себе не изменяют этот серверный контракт.

Проверка состоит из полного учёта текущих и исторических DIV, классификации по
границе ответственности и углублённого чтения SQL-зависимых исходников. Сопоставлены
legacy DALC/диалоги, современные DataAccess/provider-файлы, Git-история их появления
и предоставленный SQL-снимок. Сам baseline не изменялся. Не запускались DDL,
проверки полной схемы/колонок, production процедуры или mutations БД.

Это **статический аудит**. Для client-only записей проверена принадлежность
решения UI/Application/imaging, а не повторены все GUI/fidelity-тесты. Реальное
исполнение на SQL Server 2008 R2, production master/native procedures и полный
production corpus здесь не проверены. Общая смена sync DALC на async ADO.NET/Dapper
явно ранее заказана пользователем; она не разрешает менять исходный SQL-контракт.

## Историческая широкая классификация изменений контрактов

| DIV | Установленное изменение | Код / исходный контракт | Исправление в рамках действующего запрета |
| --- | --- | --- | --- |
| 028 | Удаление конфликта, rename/save объединены в новую клиентскую транзакцию | `Search/SqlSavedQueryStore.cs`; legacy `QueryDALC.Save` и два самостоятельных действия диалога | Сохранить исходные команды и границы, truthful partial/unknown и review в Application; не выдавать agent atomicity за разрешение |
| 031 | `sp_TreeSubNodes/sp_DocsList` заменены собственным SQL; снят исходный TOP 1001 | `SqlCatalogStore/CatalogSql.cs`, `SqlCatalogStore.cs` | Отдельный исходный adapter; paging в клиенте над исходным результатом. Расширение серверной выборки требует отдельного указания |
| 032 | Собственный resolve/filter меняет семантику `sp_DocFullPath` и его settings-эффектов | `SqlCatalogStore.cs:ResolveAsync`, `CatalogSql.cs` | Восстановить исходный resolve-контракт; объяснять результат в UI, без скрытой новой серверной семантики |
| 033 | Собственная вставка grants/новая transaction вместо `sp_ПередатьАрхивнуюПапку` | `SqlCatalogStore.Writes.cs:ShareAsync` | Вызвать исходную процедуру с исходными параметрами/return count, сохранить её транзакционные и server-effect границы |
| 034 | Устранены insert/fallback и обновление активности `sp_Настройки` | `SqlCatalogStore.cs:ReadSessionAsync` | Восстановить первоначальный server operation; read-only UI-модель не разрешает удалять его эффекты |
| 057 | Исправленный predicate исполняется собственным SQL вместо серверного ручного применения | `FolderRuleSql.Apply.cs`; legacy `FolderRuleDALC.ApplyFolderRule` | Исходная процедура остаётся authority. Исправленный simulator/preview не является разрешением заменить реальный apply |
| 058 | Новые compare/locks/receipt/delete объединены в клиентскую write transaction | `SqlFolderRuleStore.cs`, `FolderRuleSql.cs` | Сохранить исходные DML/границы; нет требования автоматически переносить CAS в контракт сервера |
| 059 | Изменены employee scope, matching/root removal и transaction ручного применения | `SqlFolderRuleStore.Apply.cs`, `FolderRuleSql.Apply.cs` | Вернуть original `sp_ПрименитьПравилоПапкиДокументов` contract; опасный scope не исправлять подменой процедуры |
| 061 | Самостоятельные grant writes заменены одной пакетной transaction | `SqlSharedFolderStore.Grants.cs`; legacy `ShareWorkFolder` | Исходные индивидуальные операции, реальные receipts и честный partial result; owner guard в Application |
| 063 | Убран implicit replication при открытии; опциональный adapter добавляет outer transaction и всегда Wait=0 | `Content/SqlDocumentContentReader.cs`, `Archive/SqlArchiveCopyRequester.cs` | Сохранить исходный replication contract и его Wait/effects; native adapter сейчас disabled по умолчанию, это не доказывает корректность enabled path |
| 067 | Metadata и persons, ранее отдельные операции, объединены в serializable transaction | `DocumentProperties/SqlDocumentPropertyStore.cs`, `DocumentPropertySql.cs`; `DocumentDALC.SetDocProperties/SetDocPersons` | Раздельные исходные операции; partial/unknown result не превращать в якобы атомарный успех |
| 073 | Financial confirmation removal и signature delete объединены | `Signatures/SqlDocumentSignatureStore.cs:Remove`; legacy `TransactionDALC` и `DeleteSignItem` | Сохранить original financial/signature contracts и их границы; не обещать rollback уже committed financial rows |
| 074 | `sp_ПохожиеДокументы` с CSV `nvarchar(100)` и номером `varchar(50)` подменена query с XML и Unicode-нормализацией | `Search/SqlSimilarDocumentReader.cs`; `DocumentDALC.GetSimilarDocs` | Исходный SP/result set; client-side bounds/диагностика и authorized projection после original result. Не расширять wire-вход до XML |
| 075 | Preflight `sp_CheckDocsLink` подменён own graph algorithm; original `sp_MakeDocsLink` обёрнут в новую transaction | `DocumentLinks/SqlDocumentLinkStore.cs`, `DocumentLinkSql.cs` | Исходный preflight/return/result set, чтение output после закрытия reader; original mutation без новой общей transaction |
| 076 | История metadata/person replay использует изменённый контракт 067 | `Application/DocumentProperties`, `SqlDocumentPropertyStore.cs` | Whole-action история допустима, но запись должна использовать исходные server boundaries и учитывать partial outcome |
| 077 | Canonical signature receipt/guards требуют расширенной transaction вокруг исходной mutation | `SqlDocumentSignatureStore.cs`, `.Stamps.cs` | Scope/employee-for/геометрию хранить в Application; receipt/reconciliation не изменяют original write contract |
| 078 | Link history наследует изменённый write/preflight контракт 075 | `SqlDocumentLinkStore.cs` | История actual IDs остаётся Application-функцией; replay исполняет исходную операцию, не новый SQL-протокол |

Пути provider в таблице относительны `src/DocView.Persistence.SqlServer/`.
Источники legacy DALC относительны `C:\docView_migration\docView_old\Kesco.Lib.Win.Data\DALC\Documents`.
Замена stored procedure собственным похожим SELECT не считается сохранением
контракта только потому, что процедура на сервере осталась неизменной.

Первоначальный аудит эти реализации не переписывал и не отключал. Последующие
исправления перечисляются ниже; историческую таблицу нельзя читать как текущий
список17 доказанных нарушений уточнённого правила. Не выдавать отчёт за исправление кода.
Автоматическое снятие транзакций без адаптации partial/unknown outcomes опасно;
такой массовый rollback также не выполнялся. Исправления требуют отдельных
source-based заданий и повторной проверки зависимых Application/UI сценариев.

### Исправление явных нарушений после уточнения правила, 05.10.2026

DIV-127 adds a client shared-editor reservation before image deletion. It writes
no SQL fields/procedures/audit and does not enable the unavailable native boundary.
Standalone deletion retains private historical CAS evidence and canonical files.
This is source-based contract screening; whole B13 runtime/GUI acceptance is pending.

DIV-128 preserves only the captured included-page complement; no new server writes.
The original remainder path uses full DocImageInsert (positive old IDs, type0,
empty requisites, local date/time, original main flag; storage/printed omitted),
not reduced DocImageFileUpdate. Its pure descriptor builder executes no SQL.
Native remainder capability remains unavailable; no persons/links/fax writes are
added to that path. Current section fingerprints include128 entries; whole-stage
functional/GUI acceptance remains pending.

DIV-129 adds atomic validation of raw page-number/range input; valid duplicates
remain a union. This is a portable pre-preparation choice, with no SQL effects.
Current fingerprints include129 entries. Independently owned remainder copies
and reentrant MVVM command drain add no native write route or source checkpoint.

DIV-130 adds owner-free client coordination for a distinct remainder second save.
Prepared-remainder sources are accepted only by the private simulator replacement
path and explicitly rejected by the native RPC builder. No native schema/columns/
audit/person writes are introduced; the original full native remainder stays gated.
Current fingerprints include130 entries; new B13 execution/GUI tests are pending.

B13 source correction: SqlDocumentSaveFinalizationStore now confirms reduced
DocImageFileUpdate replacement without SetDocPersons DML; full AddDBDoc insert
omits that batch when personCount is zero, exactly as source. Unknown native
CopyImage is rejected before finalization effects. Stand observation follows
the same no-person-write distinction. Native file capability remains unavailable;
compilation/existing regressions do not establish SQL/runtime B13 acceptance.

- DIV-073/077: signature original dynamic INSERT/GETUTCDATE/@@IDENTITY и ID-only
  DELETE восстановлены; ordinary/form path не пишет дополнительные image/stamp/
  geometry NULL fields. Financial DELETE vwТранзакции → separate signature DELETE
  больше не обёрнуты в client transaction. Full read-only preflight/independent
  receipts не объявляются atomic CAS; verified partial count/unknown outcome
  quarantines history. Stamp preflight не держит новые locks через INSERT.
  [Задание](../features/document-signature-pattern-restoration.md),115 focused PASS/
  0SKIP9s, real rollback-only SQL с original triggers, preserved basis rows,
  portable partial warning. Current GUI acceptance фиксируется отдельно; прочие
  audit findings/production/SQL2008R2 этим не объявляются закрытыми.
- DIV-061: original individual AddShare/SCOPE_IDENTITY, SetRights/RemoveShare
  восстановлены, byte Rights/Int IDs и input order сохранены; XML batch/client
  transaction удалены. Same-value rights UPDATE сохраняет mandatory trigger audit.
  Read-only owner/revision checks не выдаются за atomic CAS. Independently verified
  prefix/possible effects доходят до MVVM quarantine без ложного rollback/retry.
  [Задание](../features/shared-grants-pattern-restoration.md),47 focused tests PASS/
  0SKIP8s с реальными rollback-only SQL effects, включая смену владельца после
  первого receipt. Два finite GUI runs failed/exit1: popup not exposed, затем
  Windows refused owned-window foreground; input не отправлялся. GUI acceptance
  pending, никаких production/visual parity claims; независимая миграция продолжается.
- DIV-067/076: native metadata+persons client transaction удалена; original
  vwДокументы UPDATE six fields → separate original ordered vwЛицаДокументов
  DELETE/individual INSERT, safe independently verified partial mask. B13 persons
  finalization использует тот же original view builder: physical-table target
  исправлен. Read-only full baseline/rights guards не выдаются за atomic authority;
  history/quarantine не выдумывает rollback. [Задание](../features/document-properties-pattern-restoration.md),
  82 focused regressions PASS/0SKIP8s, SQL effects rollback-only. Native properties
  GUI PASS76.3s/actual exit0, owned documents125/126 Restored=true. Production/
  SQL2008R2 parity и остальные исторические findings этим не объявляются устранёнными.
- DIV-075/078: restored native graph RPC/return observation и general creation,
  original autocommit view deletion/order; own Graph и outer serializable/range
  locks удалены. Native desktop не создаёт field links вне active original route.
  Current preflight/actual-ID history не объявляются atomic authorization.
  [Задание](../features/document-link-pattern-restoration.md),48 focused tests PASS/
  0SKIP13s, rollback-only SQL; supervised **native SQL** GUI PASS98.4s/actual exit0,
  parent Restored=true125/126. Historical CSV Status не переписывается как общий
  contract PASS; source regression и production/SQL2008R2 parity различаются.
- DIV-028: native original Save/Rename/Delete разъединены; name/employee/XML
  writes только при Save, Rename пишет только name. Original conflict-delete
  order/@@IDENTITY сохранены, no client outer/ambient transaction. Confirmed
  partial steps и source identity доходят до MVVM quarantine/explicit refresh.
  [Задание](../features/saved-query-pattern-restoration.md),65 focused tests PASS/
  0 SKIP46s, rollback-only SQL. Existing saved-tree simulator GUI PASS/exit0,
  unexpected dialogs0; native SQL fault cases не выдаются за GUI proof.
- Дополнение DIV-124: source/schema подтверждают bit/bool mismatch начальной
  protection. New type reader исправляет client default, не вводит новых server
  operations/column writes. Дополнительная строка CSV не меняет историческую
  классификацию первых123 DIV; runtime/GUI acceptance B13 остаётся pending.
- Дополнение DIV-125: owned sequential optional UI continuations; Application
  не пишет SQL, backend/full completion проверяется до native side effects.
  [Задание](../features/document-save-followups-assignment.md); ports/whole-stage
  acceptance pending. ClientOnlyScreened не означает production contract PASS.
- Дополнение DIV-126: explicit Yes-only merge conflict choice replaces legacy
  Cancel-through behavior. Portable rules/state do not execute SQL or change
  fields/targets/transactions; complete master/transfer inventory remains gated.
  [Задание](../features/document-archive-mutations-assignment.md); whole B13
  functional/GUI acceptance pending. Historical123-entry audit counts above
  remain historical; current registry/fingerprints include126 entries.
- DIV-074: existing B11 matcher заменён original sp_ПохожиеДокументы, actual
  exclusion ID и original scalar types/omissions. B13 creation использует общий
  builder/mapper с source0. Capacity refusal сохраняет CSV100 и bounded original
  result, без XML extension/partial success.41 focused tests PASS/0SKIP5s,
  including actual RPC and portable retained draft. [Задание](../features/document-similar-pattern-restoration.md).
  Current GUI foreground gate и production/SQL2008R2 parity остаются pending.
- DIV-034: возвращён initial sp_Настройки без новой transaction; procedure снова
  владеет defaults/SID/fallback/activity. Subsequent reload read-only. Удалён
  самостоятельный INSERT SID нового клиента. [Задание](../features/catalog-settings-pattern-restoration.md).
  Focused SQL/property/architecture regression:49 PASS/0 SKIP; все SQL effects rollback.
- DIV-033: own grant INSERT заменяется original sp_ПередатьАрхивнуюПапку,
  exact VarChar/Int descriptors, no outer client transaction, actual RETURN count.
  Preflight не обещает атомарности с RPC. [Задание](../features/catalog-share-pattern-restoration.md).
  Original procedure stand regression с protected/idempotent/unchanged Work и
  существующие catalog/architecture проверки:22 PASS/0 SKIP,20s. Все SQL effects rollback.
- DIV-057/059: manual own matcher/membership DML заменены original RPC без outer
  transaction, original scope/source omission/defaults; native preview follows
  original predicate и известный negative defect. Exact history не выдумывается.
  [Задание](../features/folder-rule-apply-pattern-restoration.md).
- DIV-063: enabled RPC restored Int InputOutput Wait=1/no outer transaction,
  actual membership/queue reconciliation. Native capability остаётся disabled;
  implicit original opening replication не заявлена восстановленной.
  [Задание](../features/archive-copy-pattern-restoration.md).
- Исправления057/059/063 проверены41 focused tests PASS/0 SKIP,9s; native manual
  procedure — synthetic SQL rollback, copy RPC — boundary fake без master EXEC.
  Exact typed parameters/omissions, uncertain responses, original broad root scope,
  acknowledgement without guessed history проверены отдельно. Это не native GUI parity.
- Проверка новых column writes должна читать активный call path: актуальный
  Business/Documents/FolderRule.SaveRule действительно пишет все13 полей нового
  save-rule mapping, включая MessageText/TypeExpansion/NotSigner/NotPerson/
  UnrelatedDoc. Старый DALC.SaveRule с8 полями не является достаточным основанием
  объявить остальные5 новыми запрещёнными writes. Это source evidence, не runtime parity.

## Ранее явные указания пользователя

26 записей отнесены к `ExplicitInstruction`: DIV-001–024, 052, 056. Основание
проверено по тексту реестра и доступной истории разговора. Это классификация
полномочий, **не** автоматическое признание всех SQL-параметров/эффектов корректными.

В частности, DIV-002 пользователь отдельно потребовал переделать на whole-action
undo/redo; DIV-003 отдельно принят; DIV-006 отдельно разрешил existing-table SQL
subscription adapter; DIV-007 явно заказан «делай в одной транзакции».
Последний запрет адресован самостоятельным решениям **агента** и не используется
для молчаливой отмены этих прямых пользовательских указаний. Новых исключений
этот аудит не создаёт. Условие DIV-005 «слой БД не меняется» ограничено явно
разрешённым затем DIV-006, не любым будущим notification write.

Учтены заменённые решения: DIV-002 (старые ограничения undo отменены), DIV-008
(whole-request rejection не принят), DIV-013/014/015 (обработка integrity и AND
уточнена), DIV-017 (даты без догадок), DIV-056 (рисунки сохранены, ресурсный механизм
заменён). Старую запись/тестовый отчёт нельзя использовать как новое разрешение.

## SQL-связанные записи без окончательного заключения

21 запись имеет статус `NeedsContractEvidence`: 025–027, 029–030, 035–036, 039,
042, 044, 046–047, 053, 060, 066, 070–071, 079, 099–100, 122.
Причины указаны по ID в CSV. Для predicates, lookup/paging, guarded single-row
writes и client projection следует отделить допустимую client-функцию от
изменения исходного wire/result/side-effect контракта; отсутствие DDL здесь
ничего не решает. Не присваивать этим записям PASS без такого сопоставления.

DIV-080, 121, 123 — `PendingNativeBoundary`: receipt/recovery/cancel в Application
не изменяют SQL сейчас, но concrete B13 native calls ещё не подключены. DIV-122
дополнительный guard не разрешает обход исходного delete/master contract.
Остальные 56 записей — `ClientOnlyScreened`: по заявленному решению и границе
реализации это UI, draft/history, metadata файлов, codec/rendering и portable
imaging, без нового SQL server operation. Это не повторная fidelity/parity приёмка.

## Дальнейшая работа и контроль

1. Использовать эту инвентаризацию при подготовке source-based исправлений B05,
   B08–B11; ссылки и outstanding contract review добавлены в реестр миграции.
   Предыдущие `StandVerified` означают фактическую проверку тогдашнего поведения,
   не подтверждение соответствия новому ограничению. Production parity по-прежнему 0.
2. В B13 сохранить один вызов original file procedure через nontransactional
   DataAccess, исходные output IDs и server effects. Не переиспользовать 067/075
   как якобы допустимый transactional native finalizer. Сначала исходные contracts,
   затем truthful receipts/reconciliation; simulator не является SQL contract.
3. Исправления отдельно проверить параметрами/размерами/NULL, всеми результатами и
   return/output codes, последовательностью команд и исходными границами effects.
   Успех simulator/unit tests не доказывает preservation server contract.
4. Не включать build schema/column checks. Этот аудит не заменяется DDL-сверкой;
   это сопоставление контрактов операций и client call paths.

Полный список ошибок/решений остаётся в legacy-divergences. Этот файл не разрешает
новый контракт, не обозначает рекомендованные fixes как реализованные и не
превращает пользовательское поручение «проверить» в массовую смену SQL поведения.

Final focused format/verify and full Release passed (0 warnings/errors,3.29s);81 selected current Similar/property/signature/link/architecture regressions PASS/0SKIP9s. Plan consistency passed21areas/42scenarios; not a parity claim.


DIV-031 current correction: original sp_TreeSubNodes/sp_DocsList restored with sole original VarChar path/noSize/noCodesOnly, source TOP1001 and client lazy visual pages. [Assignment](../features/catalog-read-pattern-restoration.md).61 selected tests PASS/0SKIP13s, including original runtime/large rollback fixture and native DataAccess parser, no partial/stale response/retry. GUI remains pending from Windows foreground refusal; DIV-032 resolve and production/SQL2008R2 gates remain open.

DIV-032 current correction: original sp_DocFullPath restored, including source SavedAt matching, raw partial-person/noncatalog hints and server-owned date-filter reset. Independent finite receipt and portable MVVM preserve verified effects after late cancellation; unknown outcomes require refresh, never retry or fake rollback. [Assignment](../features/catalog-resolve-pattern-restoration.md).87 selected tests PASS/0SKIP16s, including actual original SQL, rollback-only effects, lost response/receipt failure/concurrent settings, source outputs and TL person hints. Current GUI foreground gate and production/SQL2008R2 acceptance remain pending.
Current original CRUD restoration:73 selected tests PASS/0SKIP20s, including real SQL thirteen-field writes/nullable/raw text/source-order deletes, stale/full selection, actual rights revocation, lost responses/receipt failures/invalid identity/verified prefixes/late cancellation and portable quarantine; original triggers active, external rollback only. Focused format/verify and full Release0warnings/errors4.29s passed, plan21areas/42scenarios consistent. Current GUI foreground gate and production/SQL2008R2 acceptance pending. Whole B13 logic/test phase remains unfinished.
