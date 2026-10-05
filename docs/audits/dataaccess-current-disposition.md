# Agent A: текущие контракты DataAccess B00–B13

Финальный current verdict хранится отдельно от исторического Status в CSV:
31 Preserved, 5 Violation fixed (034/035/060/071/079), 5 Blocked
(063/080/121/122/123). Ниже Step01 фиксирует исходные находки; Step02 описывает
их исправления и реальные проверки. Не обнаружено оставшегося доказанного
нарушения в исследованных включённых путях; отключённые native boundaries и
production/SQL2008R2 runtime comparison этим утверждением не закрываются.

Исходная точка: `audit/codex-agent-a-remediation`,
`f0a80e943cff77c9149843b372ec2681784165d5`; код приложения относительно
`697eb9adb428ae5c7181f2f6bc8232f6cc042b7f` не изменён.
Legacy HEAD `cda8bc4eb27e7c72189ed40781b1d10cbebf1537`, DALC gitlink
`e04c55a34e04b207020138eadbacd9336fee0159`, Document gitlink
`cde65781b44a50b6abeef150baec2e23688e6cbd`. Legacy читается без правок.

Это независимый source audit текущего пути, а не production/SQL2008R2 PASS.
`Preserved` означает сохранение проверенного назначения/targets/границ и
серверных эффектов. Параметризация исходного динамического SQL, асинхронное
чтение, переносимые DTO, ограничение визуальных страниц и client projection
не объявляются заменой server procedure. Для RPC дополнительно проверяются
имена, порядок, SqlDbType, direction, size и omission. Открытые runtime gaps
перечислены явно. Исторический Status исходного CSV не заменяется этим verdict.

## Активная композиция и метод

`src/DocView.Presentation.Wpf/Program.cs` создаёт SqlCatalogStore,
SqlSharedFolderStore, SqlFoundSearchStore, SqlSavedQueryStore,
SqlDocumentPropertyStore, SqlElectronicFormCreationReader и
SqlNotificationSubscriptionStore. Это используемые реализации, а не мёртвые
restoration helpers. `SqlCatalogStore.ReadDocumentsAsync` вызывает
OriginalRowsAsync; ResolveAsync — ResolveOriginalAsync; FolderRule Save/Delete
вызывают OriginalCrud; Apply — original RPC. Signature Mutate, property Save,
link Add/Swap/Delete используют nontransactional executor.

Пути legacy ниже относительно DocView_old, DALC —
`Kesco.Lib.Win.Data/DALC/Documents/`; provider —
`src/DocView.Persistence.SqlServer/`. Read-only guard не доказывает atomic CAS.
Ни один read здесь не даёт разрешения писать default/audit поля.

Baseline: Release build — PASS, 0 errors/warnings, 31.13s;
existing Architecture/MVVM/MigrationPlan selection — 21 PASS, 0 SKIP, 1s.
Схема, проверки колонок и DDL не запускались. SQL-снимок использован только
как текст для определения существующих views/triggers, без исполнения.

## 21 NeedsContractEvidence

| DIV | Legacy caller → SQL boundary | Active new path | Initial verdict / gap |
| --- | --- | --- | --- |
| 025 | Search/Links/ТипОснования, ТипВытекающего и отрицания.GetSQL → vwСвязиДокументов + vwДокументы + типы | SqlFoundSearchStore → DocumentLinkSearchSql/DocumentTypeSearchSql.Compile | Preserved: тот же authorized search/write target; union predicates не добавляют persistent writes. ExtendedSearch/DocumentTypeSearch tests; runtime collation gap |
| 026 | Search/Image/NoSign/НеАннулирован.GetSQL → ПодписиДокументов + vwДокументыДанные | SqlFoundSearchStore → SignatureSearchSql.NotAnnulled | Preserved: grouping не заменяет SQL target или signature mutation. ExtendedSignatureSearch tests; production truth table gap |
| 027 | Search/Image/NoSign/НеДСП.GetSQL → image-specific restriction | SignatureSearchSql.UnrestrictedImage | Preserved: коррелированное отрицание по actual image ID; только predicate, без записи подписей. ExtendedSignatureSearch tests |
| 029 | Saved-query dialog → QueryDALC.Save, NVarChar name/XML, Int employee/id | SqlSavedQueryStore.Preflight/WriteOriginalAsync | Preserved: encoding refusal до исходного vwЗапросы write; не вводит Unicode column или truncate. SavedQuerySqlStandTests; exact wire sizes dynamic SQL gap |
| 030 | Search/Document/Номер.GetSQL → НомерДокументаRL, RLReverse | DocumentTextSearchSql.Compile/Match | Preserved: позиция хранится в XML, raw string неизменна; прежние indexed fields/function. DocumentTextSearch tests |
| 035 | FolderTree.AddDocumentNode / DocumentNode.delItem_Click → UserSettings.Save → SettingsDALC.SetSettings, UPDATE vwНастройки | SqlCatalogStore.SavePinnedAsync → WriteAsync + UPDATE Настройки | **Violation**: base-table target вместо view и новая outer transaction. Нужны original view/autocommit, truthful uncertain result и wire test |
| 036 | MenuList → DocLinksDALC.GetHeaderBlock/GetMainLinksData/GetChildLinksData | SqlCatalogStore.ReadLinkTreeAsync | Preserved: те же vwСвязиДокументов/vwДокументы, field/type grouping только над разрешёнными leaves, без DML. CatalogLinkTree tests; production large tree gap |
| 039 | Search type option.GetSQL → ТипыДокументов Parent/L/R | DocumentTypeSearchSql.Compile | Preserved: explicit S/C selectors и temporary type union; нет catalog mutations. DocumentTypeSearch tests |
| 042 | Search/Document/Название → RL title + type fallback | DocumentTextSearchSql.Compile/Match | Preserved: escaped prefix параметризует исходную literal копию, normalization function та же. DocumentTextSearch tests |
| 044 | PrintDataDALC.GetDocPrintTypes / printed-form selector → vwПечатныеФормы | SqlCatalogStore.ReadPrintableTypesAsync/ReadPrintedFormsAsync | Preserved: literal filter и lazy rows над тем же read target, без print/data writes. PrintedFormSearch/CatalogLookup tests |
| 046 | Storage selector → DTree Хранилища Parent/L | SqlCatalogStore.ReadStorageChildrenAsync/ReadStorageRouteAsync | Preserved: actual storage key/Parent, bounded read-only route; malformed hierarchy не переписывается. ImageStorageSearch tests |
| 047 | EmployeeParser(EmpData,true) → Инвентаризация.dbo.Сотрудники, Состояние<5 | SqlCatalogStore.ReadSearchEmployeesAsync/ReadSearchEmployeeNamesAsync | Preserved: прежние RL/name permutations/state scope, escaped raw prefix; selected names без state filter. SourceSearchDirectory tests |
| 053 | workspace DocGrid sort над authorized Work/found/catalog result | DocumentOrderSql.For; SqlCatalogStore.OrderOriginalDocuments | Preserved: catalog retains original sp_DocsList TOP1001; noncatalog sort before page над тем же authorized view. WorkspaceSorting/CatalogReadPattern tests; production performance gap |
| 060 | SharedWorkFolderNode/WorkNode → SharedFolderDALC reads; WorkDocDALC.AddDocToWorkFolder/RemoveDocFromWorkFolder → vwДокументыВРаботе | SqlSharedFolderStore.ChangeMembershipsAsync → SharedFolderSql.MembershipWrite | **Violation**: writes ДокументыВРаботе bypass original writable view, combined outer transaction. Shared read MAX grants отдельный read-only projection; нужен original membership boundary |
| 066 | nested DocControl/subform document subscription, condition14 → legacy IP registration contract | SqlNotificationSubscriptionStore + owned nested subscription | Preserved **по явному DIV-006 пользователя**: existing table substitute вместо unavailable native registration; INSERT usage trigger, UPDATE trust-only, exact endpoint cleanup. NotificationSubscription tests; native sender unavailable |
| 070 | Properties/Similar + link check → DocumentDALC.GetSimilarDocs, DocLinksDALC.CheckDocLink | OriginalSimilarProcedure.ReadAsync; SqlDocumentLinkStore.OriginalCheckAsync | Preserved: original RPCs executed, denied payload client-filtered/discarded. SimilarDocumentPattern/DocumentLinkPattern tests |
| 071 | Properties/AddDBDoc country check → PersonDALC.CheckPersonsCountry, SELECT TOP1 territory | DocumentPropertySql.Selections → EXISTS foreign country | **Violation**: replacement of original scalar TOP1 contract with new server predicate. No writes, but original boundary not preserved; restore scalar selection before client confirmation |
| 079 | DocControl.CreateEForm child → DocTypeDALC.GetSlaveType, SELECT TOP1 service contract ID | SqlElectronicFormCreationReader.ReadContractsAsync/ReadContractAsync | **Violation**: all candidates + extra contract join/order вместо original scalar. Restore original selection; explicit query-parameter separation can remain client-side |
| 099 | DocControlImageEditor → DocSignatureDALC.GetStamps/GetStampsWithImages → fn_ШтампыНаИзображении(Int image) | SqlDocumentStampOverlayReader.ReadPageAsync/ReadAppearanceAsync | Preserved: original TVF, same signature/image identity/geometry, stable ID order, separate bounded artwork reads; no new rights or writes. DocumentStampSqlStand tests; native render/corpus gap |
| 100 | stamp placement → DocSignatureDALC.AddStamp/AddSign | SqlDocumentSignatureStore.AddStampAsync → Mutate → OriginalInsert | Preserved: original optional columns, UTC server time, @@IDENTITY; historical geometry in Application, no new SQL transaction. StampCommit/SignaturePattern tests |
| 122 | image deletion → DocImageDALC.DeleteImage / native archive delete; source sent-fax association check | ArchiveImageDeletionService + SqlArchiveImageDeleteProcedure gate | **Blocked**: additional read guard does not enable unavailable master/file boundary. Stand deletion is private metadata only; native end-to-end delete/effects evidence required |

### Read/query inputs, output and effect inventory

Search (025–027/030/039/042): legacy embeds validated IDs/text in dynamic SQL,
not an RPC parameter list. New IDs remain Int in predicates/XML temporary sets;
text is Unicode parameter data, normalized via existing fn_ReplaceRusLat, escaped
only on a search copy. Date parameters are DateTime. XML sets are client input,
not table columns. Final found target remains vwДокументыНайденные with only
КодДокумента INSERT; employee/default/dedup belongs to view/trigger. New atomic
found replacement is explicitly ordered by user (DIV-007), not agent authority.
No signature/link/catalog DML occurs while compiling these conditions.

Lookups (036/044/046/047/053/060 reads): old text queries have no stored procedure
output/return parameters. New bounded Int keys/offsets and string filter inputs
map the same existing targets to detached DTOs; no first-row truth claim is made
for full lists. Language/current scope are read-only; offsets do not write settings.
Read operations have no new encompassing transaction; view rights remain authority.
Lazy paging and stable sorting are client behavior, not permission grants.

Pins (035): old @IDs is VarChar without explicit Size, source varchar(1000) bound;
SetSettings also writes the other existing preference columns to vwНастройки.
New targeted pin write is allowed only in existing pin field; the current base
target/transaction are not justified by CAS. Trigger/default/activity behavior
must remain at the view boundary. Expected string and added IDs are advisory
preflight inputs, not new persisted fields.

Shared (060): original per-call @EmpID/@FolderID Int and literal validated IDs,
INSERT/DELETE vwДокументыВРаботе; each call completes independently. Work audit,
notifications and view refusal cannot be replaced by equivalent base-table state.
Grant edits (061) are a different boundary, already separate original autocommit.

Notifications (066): original condition14/document Int, endpoint IPv4/port,
reliability3. Explicit substitute writes IPАдрес/Порт/Надёжность/КодУсловия/
КодПараметра only; КодПараметра2 NULL/default, date/usage trigger-owned. Initial
session replace invokes usage once; renewal UPDATE must not increment it. Native
xp_SendIpMessage is neither installed nor claimed tested by this audit.

Country (071): legacy CheckPersonsCountry selects TOP1 КодТерритории from
Справочники.dbo.vwЛица(NOLOCK), validated ID list, territory <>188 for checkin;
for opposite mode territory =188. No row maps to0. No ORDER BY, output params,
transaction or writes. New EXISTS suppresses zero rows and changes scalar meaning.

Child form (079): GetSlaveType sole @DocID Int; TOP1 КодДокументаДоговораОказанияУслуг
from vwСвязиДокументов + vwДокументыДоговораОказанияУслуг + vwДокументы, no order;
zero/no row means unavailable. It is not a paged candidate RPC. URLs code14 is
a separate read; URI docid/contractid correction has no server DML.

Stamps (099/100): original TVF @КодИзображения Int, metadata includes actual
signature/stamp/image/document IDs and Page/X/Y/Zoom/Rotate; artwork ownership
transfers to caller. Signature AddSign mandatory Int document/employee/employeeFor,
TinyInt kind; optional Int image/stamp and five Int geometry parameters omitted
when absent. GETUTCDATE and @@IDENTITY retained. Audit/angle/default effects stay
in original triggers; preflight is not an atomic lease through INSERT.

## 17 historical ConfirmedContractChange: active recheck

| DIV | Current verdict | Source / active evidence and remaining test gap |
| --- | --- | --- |
| 028 | Preserved | QueryDALC.Save/Rename/Delete → SqlSavedQueryStore.WriteOriginalAsync/DeleteOriginalAsync; conflict delete before Save, after Rename; nontransactional DML, no extra write fields. SavedQuerySqlStandTests |
| 031 | Preserved | DocTreeSPDALC.GetTreeSubNodes @Path VarChar → OriginalRowsAsync(sp_TreeSubNodes); DocumentDALC.GetDocsList → sp_DocsList @Path VarChar, original1001 cap, client paging. CatalogReadPatternSqlStandTests |
| 032 | Preserved | DocumentDALC.GetDocPath → OriginalFullPathAsync(sp_DocFullPath): @Path VarChar; @Kod Int; @FullPath VarChar InputOutput size2000 NULL; @ValidKod TinyInt InputOutput NULL, same order. Output read after execution; own server settings/date effects, no outer transaction. CatalogResolvePatternSqlStandTests |
| 033 | Preserved | DocumentDALC.ShareFolder → SqlCatalogStore.ShareAsync(sp_ПередатьАрхивнуюПапку), @Path VarChar then @КодСотрудника Int; actual Int RETURN count, no transaction. CatalogSqlStandTests (share) |
| 034 | **Violation (partial restoration)** | Initial sp_Настройки restored and once-per-store owned gate active; later SavePreferencesAsync still UPDATE dbo.Настройки under WriteAsync, unlike SettingsDALC.SetSettings→vwНастройки autocommit. Correct initial load does not close update-target defect |
| 057 | Preserved | FolderRuleDALC.ApplyFolderRule → SqlFolderRuleStore.ApplyAsync original sp_ПрименитьПравилоПапкиДокументов; preview not mutation. FolderRuleTests/FolderRuleSqlStandTests (apply) |
| 058 | Preserved | Business/Documents/FolderRule.SaveRule (active 13-field mapping, not obsolete8-field DALC helper) → SqlFolderRuleStore.OriginalCrud. Original writable view, independent original ID-only deletes; read receipt separate, no transaction/retry. FolderRuleCrudPatternSqlStandTests |
| 059 | Preserved | same Apply RPC: @КодПравилаПапкиДокументов Int; @КодПапкиПрименения Int omitted at root; @ПрименятьВоВложенных Bit; no invented transition receipt or outer transaction. Server scope/source omission retained |
| 061 | Preserved | ShareWorkFolder → FolderDALC Add/SetRights/Remove → SqlSharedFolderStore.Grants: individual original table writes in input order, same-value rights still UPDATE, SCOPE_IDENTITY original; partial prefix survives. SharedGrantPatternSqlStandTests |
| 063 | **Blocked** | SqlArchiveCopyRequester enabled RPC descriptors restored: Int image/archiveTo, Int Wait InputOutput1, no outer transaction, original output read. Default composition disables native capability; original implicit-open replication remains absent. Master/native service and source open integration required; ArchiveCopyWorkflow tests are fake boundary evidence only |
| 067 | Preserved | DocumentDALC.SetDocProperties then SetDocPersons → SqlDocumentPropertyStore + DocumentPersonSql, separate vwДокументы/vwЛицаДокументов commands; no client audit/date writes. Original persons batch/ordered inserts; partial mask/quarantine. DocumentPropertyPatternSqlStandTests |
| 073 | Preserved | SignDocumentPanel.RemoveControl_Click → TransactionDALC financial DELETE vwТранзакции, then DocSignatureDALC.DeleteSignItem → separate Signature.RemoveFinancial/Remove, actual financial prefix; no outer transaction. SignaturePattern tests |
| 074 | Preserved | DocumentDALC.GetSimilarDocs → OriginalSimilarProcedure: @КодТипаДокумента Int; @НомерДокумента NVarChar; @КодыЛиц NVarChar; optional @УсловиеПохожести TinyInt omitted default; @ДатаДокумента DateTime/DBNull; @КодДокумента Int, same order/no explicit legacy Size. Original result private, denied rows filtered client-side. SimilarDocumentPatternSqlStandTests |
| 075 | Preserved | DocLinksDALC.CheckDocLink→sp_CheckDocsLink + AddDocLink→sp_MakeDocsLink original typed RPC/output/return; mutation no transaction, delete/order through vwСвязиДокументовПорядок. OriginalCheckAsync discards denied result payload after outputs. DocumentLinkPatternTests |
| 076 | Preserved | property history reuses corrected067 provider; whole user action remains Application history, not one SQL transaction. Fault/partial receipt quarantines history |
| 077 | Preserved | signature history reuses OriginalInsert/ID-only delete; nullable optional columns omitted, GETUTCDATE/@@IDENTITY retained; geometry owned by Application, separate financial effects. SignaturePattern/StampCommit tests |
| 078 | Preserved | link replay reuses075 original preflight/write; target IDs checked, separate autocommit order changes, partial effects not rolled back by claim. DocumentLinkPattern tests |

Properties exact scalar mapping: DocID/TypeID Int, Name/Number/Descr NVarChar;
Date DateTime parameter omitted for NULL legacy branch, Protected TinyInt. Persons
write only КодДокумента/КодЛица, derived roles/audit remain server-owned. Signature
ID output is supplementary numeric mapping of same @@IDENTITY, not new identity
scope. Typed RPC executors close readers before accessing output/return values.
These source conclusions still require SQL2008R2 runtime/production comparison.

## Pending native boundaries and conditions to close

| DIV | Verdict | Condition to close |
| --- | --- | --- |
| 080 | Blocked | actual nontransactional DocImageInsert/Update/Copy master/file adapter with original output IDs and file/replication effects, lost-response evidence. Private journal is not server receipt |
| 121 | Blocked | same real adapter plus current source/signature/source-owner checks; cancelled review produces zero native dispatch, never invented rollback |
| 123 | Blocked | original document merge/delete master procedure source and native effects; read review alone is insufficient, no guessed executor |
| 122 | Blocked | actual sent-fax association + image delete contract/current main/signature checks and native file/master effects; stand metadata CAS does not close it |

## Step 01 conclusion

21/21 evidence rows and17/17 historical active paths reviewed; three additional
pending native boundaries documented. Five initial rows require remediation:
035,060,071,079 and historical034. 063 remains explicitly blocked, not restored
production parity. All other Preserved verdicts are source conclusions with test
gaps above, not a blanket live contract PASS. No behavior code changed in Step01.
Agent B's three reserved roots: zero changes.

## Step02 — текущая remediation disposition

034/035: **Violation fixed, source + focused SQL verified**. Preferences/pins
пишутся в vwНастройки через ExecuteNonAtomicAsync без write locks/transaction.
SID фильтруется самим view (такой колонки в выдаче нет); captured condition
проверяется также самим UPDATE. Pins используют ANSI VarChar исходного CSV.
Missing/lost/cancelled response после admission даёт uncertain exception,
0 автоматических повторов. Initial sp_Настройки сохранён.

Catalog focused set с DOCVIEW_TEST_SQL=1: **34 PASS/0 SKIP/0 FAIL,30s**.
Предшествующий запуск25 FAIL/9 PASS выявил ошибочный WHERE SID на view в первой
правке; она исправлена, все34 повторены. Начальный opt-out8 PASS/23 SKIP не был
SQL evidence. Тестовый rollback принадлежит stand fixture, production executor
не получил outer transaction. Production/SQL2008R2/GUI parity не повышается.

060: **Violation fixed; native shared removal partially unavailable**.
ChangeMembershipsAsync теперь использует оригинальный vwДокументыВРаботе через
независимые команды, original scalar Int inputs, без base-table mutation/transaction.
Удалён прежний unused combined membership SQL. Before-dispatch visibility guard
возвращает unavailable, если исходный view не видит owner membership для DELETE;
FullAccess не расширяет fn_ТекущийСотрудник. В доступном add path первый effect
сохраняется после потери второго ответа; exception переносит confirmed prefix.

071/079: **Violation fixed, source + boundary verified**. Country возвращён к
original unordered TOP1 scalar (<>188/=188; no-row0). Child form использует
original GetSlaveType TOP1, @DocID Int и отдельное чтение URL14; отсутствие
контракта не открывает редактор. Native all-candidates browsing удалён;
URI разделение остаётся client-side. Simulator choices не являются доказательством
native query semantics.

Shared/property/scalar focused selection: **41 PASS/0 SKIP/0 FAIL,5s**, SQL fixtures
rollback-only. Initial outdated expectation for whole shared removal and old
second-statement fault injection failed; tests теперь проверяют original view
refusal и retained first effect при second original add fault. Existing
Application/EForm/shared regressions:50 PASS/0 SKIP/0 FAIL,4s. Внешний web editor,
native shared removal без owner/substitute scope и SQL2008R2 остаются открытыми.
