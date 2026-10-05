# DocView.Persistence.SqlServer

SqlDocumentFaxSaveFactsReader preserves original fax/view association and separate
sender-contact/folder-person default reads. Supplemental actor/direction checks
are read-only; no status, association, audit or file writes occur. DataAccess owns
connections, deadlines and error mapping. Native full save wiring/acceptance remains
pending. See [fax assignment](../../docs/features/document-save-fax-assignment.md).

SqlDocumentSavePreferencesStore calls the original sp_Настройки for each save dialog
and updates only the source two/three save-choice columns through vwНастройки.
Forced message choices omit the message preference assignment and parameter entirely.
Actor preflight is read-only; no client transaction, new column, SID/default/audit
assignment or retry is introduced. B13 runtime acceptance remains pending.
[Assignment](../../docs/features/document-save-defaults-assignment.md).
SqlDocumentCreationTypeReader projects the original one-type creation properties,
preserving NULL protection rather than guessing a default; no settings/writes occur.
SqlDocumentCreationSimilarReader calls original sp_ПохожиеДокументы with source
scalar descriptors/omissions and ID0 exclusion, preserving original CSV100 and
server number conversion. Rights flags filter hidden metadata before the provider
returns; oversized input/result is an explicit error, never a truncated success.
The persisted B11 editor shares the original builder/result mapper, passing its
actual exclusion ID. [Restoration](../../docs/features/document-similar-pattern-restoration.md).

B13 SqlArchiveImageProcedure builds the exact original DocImageInsert or reduced
DocImageFileUpdate descriptors; no SQL is executed by this builder. Optional fields
remain omitted, original wire types/default size inference and unqualified procedure
name remain unchanged. Observed positive IDs are not content completion evidence.
DataAccess supplies the separate original nonquery execution API; production/native
dispatch remains unavailable until master/CAS contracts and exact receipts are proven.
[Assignment](../../docs/features/document-save-dataaccess-assignment.md).

The [DIV contract audit](../../docs/audits/div-dataaccess-contracts.md) found outstanding
contract changes in earlier adapters described below. Their previous stand acceptance
does not establish conformity to the current original DataAccess-contract rule.

B11 SqlDocumentPropertyStore reads an exact-origin full snapshot and performs original
separate vwДокументы metadata then vwЛицаДокументов person commands through the
nontransactional executor. Read-only full-revision/rights/facts checks are not atomic
write authority. DocumentPersonSql preserves individual ordered inserts and original
signature-date guard; server audit/defaults/rights/replication stay server-owned.
Independent ten-second authorized receipts preserve actual normalization/raw dates
and survive late cancellation. Partial failures carry verified Metadata/Persons bits,
never fake rollback/replay or a whole-action history receipt. Catalog/query receipts
use a newly authorized pinned card; Work/Shared retain exact constraints. B13 required
finalization shares the same original persons builder. No schema changes.
[Restoration assignment](../../docs/features/document-properties-pattern-restoration.md).

SqlDocumentSignatureStore reuses sp_ПодписиДокумента's display/output contract,
including creator/editor pseudo-rows. Original conditional signature columns,
GETUTCDATE and @@IDENTITY remain server-owned. Financial removal and signature
deletion are separate original commands; independently verified financial prefixes
survive a later failure. Read-only revision checks are not atomic write authority.
[Restoration](../../docs/features/document-signature-pattern-restoration.md).
SqlSimilarDocumentReader calls original sp_ПохожиеДокументы after read-only origin
and person checks. CSV100/result4096 capacity fails explicitly; only authorized
metadata leaves the provider. Visual pagination never replaces the server matcher.
Current SQL regressions passed; current GUI foreground gate and production parity
remain separately open.

SqlDocumentRightsReader provides exact-origin authorized pages of the source rights
list, preserving Login/excluded-employee/work indicators. It grants no rights and
shares no recipient-directory filter. ROW_NUMBER paging targets SQL Server 2008 R2;
local SQL runtime/production compatibility remain separately unverified.

B10 in progress: SqlDocumentContentReader reads complete authorized metadata,
exact-page rotation, read-only copy roots and electronic form URL via DataAccess.
SqlArchiveCopyRequester is disabled by default; only explicitly enabled production
native capability calls the original Int InputOutput Wait=1 RPC without an outer
transaction; the server selects copy/queue. Read-only preflight/receipt are not
atomic with that call, and uncertain results never retry. [Restored contract](../../docs/features/archive-copy-pattern-restoration.md).
SqlWebSelectionValidator validates every submitted ID/captured document
context for both HTTP and embedded callbacks. No DDL/trigger changes; SQL2008R2
runtime and these new mappings/tests are unverified. [B10 progress](../../docs/features/document-content-progress.md).

B13 SqlDocumentCreationFactsReader supplies current creation-only type, any-person
and country facts without settings/document writes or invented persisted identity.
Original holding-current/person views remain distinct; bounded Int parameters replace
raw CSV, and original unordered TOP1 country meaning is preserved. ReadCommitted
observations do not grant native save capability. [Source contract](../../docs/features/document-creation-review-assignment.md).

SqlSharedFolderStore uses DataAccess for incoming shared-grant plus independent
document authorization, inherited MAX rights and post-trigger atomic membership
receipts. Actual SID owner grants preflight full captured revisions, including a
read-only owner guard before DELETE, then use original individual autocommit
commands in captured input order. This is not an atomic CAS. Same-value SetRights
still executes the server audit trigger; safe partial counts quarantine UI writes
until explicit reload. No XML batch, client audit assignment or outer grant transaction.
See [restored grant boundary](../../docs/features/shared-grants-pattern-restoration.md).
SharedFolderSqlStandTests covers original triggers/rollback-only fixtures; SQL2008R2
runtime is unverified. [Scope and constraints](../../docs/features/shared-folders.md).

SqlFolderRuleStore uses DataAccess for original separate thirteen-field view saves
and individual captured-ID deletes. Full-field/audit revision checks are read-only
preflight, not atomic CAS. Supplementary insert identity observation and independent
ten-second authorized receipts preserve real trigger state and verified delete
prefixes after failure; no write locks/outer transaction/client audit assignment.
[CRUD restoration](../../docs/features/folder-rule-crud-pattern-restoration.md).
Manual distribution uses read-only source-compatible preview and
its original RPC, omitted root source and server-owned scope/defaults, without
outer client transaction. Normal completion supplies no invented transition history.
[Restored boundary](../../docs/features/folder-rule-apply-pattern-restoration.md).
Existing DB objects remain unchanged; parameterized XML/base64 preserves
raw CRLF snapshots. FolderRuleSqlStandTests uses rollback-only DML. SQL2008R2
runtime remains unverified; [contract](../../docs/features/folder-rules.md).

ImageMetadataSearchSql groups ranges, formats and positive storage into one
authorized-image EXISTS. Negative storage remains document-wide. Values are
parameters; no files are decoded or metadata repaired by these searches.

ImageStorageSearchSql resolves positive descendants through existing storage L/R
coordinates in the found transaction; missing roots remain empty. Negative selection
uses document-wide NOT EXISTS plus image existence, preserving legacy semantics.
Tests exercise actual tree triggers with rollback-only catalog/image changes.

Incoming-fax search joins existing log/link tables to authorized image rows with
Direction=1 and no status filter (DIV-021). It requires neither missing vwlogFax
nor archived __ToDel__ views. IncomingFaxSearchSqlStandTests exercises actual rows,
authorization and the three atomic found modes with rollback, without DDL.

Content-presence searches use EXISTS/NOT EXISTS over authorized content views in the
same found-set transaction. They inspect neither files nor the main-image pointer.
DocumentContentSearchSqlStandTests covers form-only, image-only, both and damaged
documents, non-main images and unauthorized records with rollback-only DML.

PrintedFormSearchSql uses authorized image rows and vwПечатныеФормы's operator-language
names. Each name is an exact parameter; negative AND/OR quantifies individual absences
(DIV-020). Empty input retains the positive printed-form-ID rule. Shared simulator/SQL
tests cover names, grouping, authorization and all found-set modes on rollback fixtures.

DocumentTypeSearchSql expands S by the legacy parent/unnamed-group relationship,
then C by inclusive L/R ranges. Distinct results stay server-side within the found
transaction; a bounded XML parameter avoids scalar parameter limits. DIV-018/019
unions flags and keeps missing types as empty matches. DocumentTypeSearchSqlStandTests
uses original type-tree triggers inside rollback fixtures; no schema changes.

DescriptionSearchSql compiles literal substring lists on authorized document
descriptions, reusing SQL escaping without title/number normalization. A grouped
AND/OR expression participates in the existing atomic found-set transaction.
DescriptionSearchSqlStandTests exercises rollback fixtures, set modes and rights.

FreeSearchSql interprets ordered free-search tokens against authorized titles and
the existing type catalog before date/number matching. Candidate sets remain in
SQL2008R2 table variables inside the found-set transaction; DataAccess remains the
only execution boundary. It reuses literal escaping/normalization without altering
original strings. FreeSearchSqlStandTests compares shared simulator examples on
rollback-only metadata, including numeric ID grouping and inaccessible documents.

SqlFoundSearchStore реализует ID-поиск B08: XML-параметр списка кодов, проверка
vwДокументы, существующие views/trigger найденных. Каждая операция выполняется
одним WriteAsync DataAccess; блокировка строки текущего сотрудника сериализует
новые клиенты даже при пустом наборе. Страницы не запускают поиск повторно.
SQL Server 2008 R2 runtime и конкуренция со старыми клиентами пока не проверены.
FoundSearchSqlStandTests проверяют три режима, SID/видимость и реальный rollback.
SearchCriteriaAsync компилирует только закрытые типизированные предикаты ID/дат,
все значения остаются параметрами. Несколько условий объединяются AND; ID-list
AND с разными кодами даёт пустое множество, как legacy. Дата использует >= / <
по границам дней или IS NULL. Проверены SQL-границы, видимость и поиск без условий
после явного подтверждения в controller; общая транзакция не менялась.
Условие ВРаботе использует EXISTS только по авторизованной vwДокументыВРаботе;
null сотрудник разрешается в уже установленного текущего оператора, явный ID —
параметр. Проверены отсутствие замещения, его выдача/отзыв, чужой недоступный
документ и сохранение владельца найденных независимо от сотрудника в критерии.
DistributionSearchSql добавляет общий предикат четырёх журналов и его NOT EXISTS.
DIV-010 ограничивает факс успешными исходящими факсами, исключая email. Сотрудники
передаются XML-параметром; все должны совпасть в одном изображении/транспорте.
Назначение сохраняется буквально по DIV-011: LIKE-параметр экранирует ~/%/_/[,
без нормализации пунктуации или пробелов. При превышении лимита LIKE используется
буквальный CHARINDEX; исходник не обрезается. DistributionSearchSqlStandTests проверяет SQL
на синтетических журналах и отдельно реальный факсовый view с rollback.
DocumentTextSearchSql использует существующие RL-поля и fn_ReplaceRusLat для одной
копии входа (DIV-012), затем экранирует LIKE. Пустое собственное название допускает
legacy fallback к двум названиям типа. Поиск конца номера читает RLReverse.
OR-группы заключены в скобки внутри общего AND, не обходят видимость/другие условия.
DocumentTextSearchSqlStandTests проверяет настоящие триггеры, функцию и rollback.

SQL Server реализация IArchiveReader для дерева, рабочих документов и карточки.
Зависит от Application и DataAccess; WPF подключает её только в composition root.
SqlArchiveReader содержит mapping/перевод ошибок, ArchiveSql — параметризованные
запросы. Прямые подключения и вызовы Dapper здесь запрещены.

Сохраняет авторизацию legacy views и fn_ТекущийСотрудник, null ID корневой папки,
смещение времени сообщения и бухгалтерские отметки без фильтра по лицу.
ROW_NUMBER обеспечивает ограниченную загрузку. Несколько чтений не образуют
транзакцию. SqlFolderWriter реализует IFolderWriter: повторная проверка текущего
SID/собственника, блокировка строки и переименование через legacy view в транзакции
DataAccess, с сохранением штатных триггеров. Проверки: FolderSqlStandTests.
Тот же провайдер реализует IFolderCreator: создание под существующим собственным
родителем или в корне, с блокировкой глобального L/R до commit и проверкой
полученного из INSTEAD OF-триггера ID. Схему/триггеры не меняет. Параллельные записи,
вложенность, права, аудит и отмену блокировки проверяет FolderCreateSqlStandTests.
Подробности и ограничения: [создание папок](../../docs/features/folder-create.md).
IFolderDeleter удаляет собственное поддерево одним SQL batch в одной транзакции:
снимок ID под глобальной L/R-блокировкой, затем рабочие записи и папки от детей к
родителю через authorized views. Существующие каскады удаляют правила/общий доступ;
архивные документы и изображения сохраняются. FolderDeleteSqlStandTests проверяет
права, каскады, итоговый L/R и rollback ошибки/отмены/timeout после DELETE.
Контракт и ограничения: [удаление папок](../../docs/features/folder-delete.md).
IFolderMover выполняет Parent или Parent/L UPDATE через ту же view под глобальной
блокировкой. Источник/назначение и цикл проверяются внутри транзакции; триггер
отвечает за сдвиги L/R, аудит и UDP. Положение проверяется перед commit.
FolderMoveSqlStandTests проверяет порядок, потомков, связанные записи, конкуренцию
и rollback. [Контракт переноса](../../docs/features/folder-move.md) фиксирует также
особое поведение повторного переноса в корень.
Синтаксис рассчитан на SQL Server 2008 R2,
но фактический запуск подтверждён только на SQL Server 2022.

Контракт и ограничения: [сценарий](../../docs/features/workspace-browser.md).
Проверки: PersistenceTests и SqlStandTests в DocView.Tests.

SqlStandImageCatalog реализует IDocumentImageCatalog: основное изображение,
авторизованные views и повторная проверка папки, сохранённый поворот страницы,
до 16 копий архива с сервером текущей машины. Только read-only SELECT.
Production discovery/репликация не реализованы; локальный каталог стенда не
маскирует их симулятором. SQL/mapping также проверяется SqlStandTests.

SqlDocumentWorkStore реализует IDocumentWorkStore через authorized views и
DataAccess. Читает документ независимо от наличия work membership. Add повторно
проверяет SID, актуальное замещение, документ и папку выбранного сотрудника, защищает check/insert диапазонной
блокировкой и сохраняет штатный аудит/триггеры. Дубликат не вызывает UPDATE.
DocumentWorkSqlStandTests проверяет root/folder, недоступные назначения,
конкурентные вставки и rollback; [контракт B04.01](../../docs/features/document-work.md).

SqlWorkBatchStore передаёт ID/дельту как XML-параметры (SQL 2008 R2), проверяет всю
группу до DML, блокирует memberships через UPDLOCK/HOLDLOCK и пишет атомарно.
End-work удаляет все принадлежности выбранного сотрудника; по согласию вызывает штатные
sp_СообщенияMinMaxПоДокументуПоСотруднику/sp_СообщенияПрочитать. WorkBatchSqlStandTests
проверяет конкурентные вставки, rollback и точный охват сообщений. См.
[пакетный сценарий](../../docs/features/work-batch.md); DDL/UDP registration не меняются.

B05.02: WorkAuthorizationSql отделяет права рабочих операций от own-only folder
CRUD. Запись фиксирует SID/common mapping и диапазон назначений через HOLDLOCK,
затем проверяет fn_ТекущийСотрудник; время оценивается при начале операции.
SubstitutionSqlStandTests исполняет реальные provider batches в rollback-only
транзакции и отдельно проверяет отмену записи при незакоммиченном назначении
через production DataAccess. См. [контракт замещений](../../docs/features/substitutions.md).

SqlMessageReader (B06.01) проверяет captured folder/document через authorized views,
вызывает существующую sp_Сообщения и передаёт клиенту только страницу с look-ahead.
Приоритет own/substituted/outgoing/observer и язык сохраняет процедура; null/empty
различаются sentinel-строкой. ROW_NUMBER совместим с SQL 2008 R2 по синтаксису.
SqlArchiveReader одним дополнительным вызовом sp_ПапкиДокументовНепрочитано читает
все счётчики; это не транзакционный snapshot вместе с папками. Процедуры сохраняют
legacy NOLOCK и полную серверную материализацию — важные ограничения.
MessageSqlStandTests проверяет реальные процедуры в rollback-only транзакции.

SqlMessageReadStore (B06.03) читает текущих сотрудников и существующую настройку
ВремяОтметкиПрочтения (по умолчанию 5000 мс). Не вызывает создающую настройки
sp_Настройки: полный startup/settings workflow относится к B19. Каждая отметка
или replay выполняется через DataAccess.WriteAsync с повторной проверкой grant,
видимости и диапазона сообщений. Используются штатные min/max/read procedures;
первоначальный unread пишет только max, replay — полный сохранённый диапазон.
MessageReadSqlStandTests проверяет процедуры, child/чужую изоляцию и отзыв доступа
в rollback-only транзакции с активными триггерами; DDL не добавлен.

SqlMailingListStore читает authorized list views и постраничный справочник.
Каждая запись повторно проверяет реального владельца (legacy Edit capability),
блокирует заголовок и меняет только нужный набор. XML-параметры не подставляют
в SQL имена/ID; исполнение и транзакции — DataAccess. Сохранённые неактивные
участники не удаляются из списка фильтром справочника. MailingListSqlStandTests
проверяет sharing/substitution, CRUD, каскады, ошибки после DML, отмену/timeout
и одновременное сохранение состава/общего доступа. DDL не меняется.

B04.03 revision (DIV-002): SqlWorkBatchStore captures before/after membership pairs
inside its transaction, after access/range locks and original triggers. Replay uses
exact document/folder targets in the same bounded XML write path, all or nothing.
No schema/version columns are added. WorkHistorySqlStandTests verifies complete
actions, preexisting memberships, message timestamps and rollback after DML.

SqlMessageSendStore performs subscriber/options reads and atomic message/queue
preparation. DIV-003 checks every recipient with HOLDLOCK; existing inactive
recipients retain legacy eligibility. SqlMessageDispatcher invokes the original
outgoing procedure outside that transaction. SqlStandMessageDispatcher is enabled
only by --stand-message-delivery and guards the synthetic dataset/no UDP/unrelated
queue; it substitutes the missing master launcher with existing delivery SQL and
changes no schema. Tests cover real triggers/delivery and rollback/partial outcomes.

## Notification registration (B07.01)

SqlNotificationSubscriptionStore is the DIV-006 client adapter for existing
РегистрацияРассылки. Context discovery fails closed without a unique SID operator
or visible master.dbo.xp_SendIpMessage capability. The session checks capability
before registration. Ensure revalidates employee/document access and owns the
endpoint range lock inside a DataAccess transaction. New sessions replace stale
rows; renewal sets trust=3 and recreates only missing/mismatched rows. Condition 14
INSERT retains the existing document-usage trigger; routine UPDATE does not recount.
Remove targets the exact endpoint/condition/parameter while the session still owns
its exclusive socket. No schema/server changes. NotificationSubscriptionSqlStandTests
verifies original triggers, authorization, scoped cleanup and actual rollback.

SqlFoundSearchStore diagnoses DIV-013 missing document content after legacy found-set
operations and during bounded page reads. DataAccess owns the write transaction;
the receipt includes the damaged-row count without rejecting or filtering the set.
Physical EXISTS checks are scoped to IDs from authorized found views, never arbitrary
input IDs, and return neither form contents nor file paths. Main-image assignment is
not a content-existence test. FoundContentIntegrityTests covers form-only, image-only,
missing main pointer, inaccessible IDs and unchanged set algebra on rollback fixtures.
DIV-014 separately diagnoses document-level type-1 signatures without a physical
electronic form. Its count may overlap the missing-content count; it is not a new
completion status. Tests preserve original triggers and cover ordinary/image signatures,
authorization, form restoration and repeated page reads. No automatic data repair.

DocumentCompletionSearchSql compiles completed/incomplete predicates inside the same
found-set transaction. Authorized form/image views retain legacy visibility; type-1
document completion and type-2 image annulment are distinct. DIV-015 applies employee
AND to the full per-author rule using a bounded XML parameter/table variable; it does
not change signature authors to represented employees. Incomplete is not the complement
on damaged data. DocumentCompletionSqlStandTests covers real triggers, grouping,
large employee lists, authorized results and DIV-013/014 diagnostics without schema changes.

MessageSearchSql correlates all message-group conditions on one authorized view
row and fixes the duplicate recipient check (DIV-024). Image metadata includes
recorded actors/dates on the same image as storage/ranges/format. FormAndFinancialSearchSql
preserves Money1, declared payment Date2, contract-family curator, posting type-zero
and independent transaction predicates. DocumentLinkSearchSql uses existing link
views/transitive functions and reuses the type union for DIV-025. All compile into
SqlFoundSearchStore's single existing write transaction; DataAccess still owns SQL
execution/errors. New predicate runtime/production parity tests remain pending B08.

SignatureSearchSql keeps general signature, completion, annulment, stamp and restriction
predicates separate. Author/stamp sets use one XML parameter with relational division,
including nullable represented authors. DIV-026 fixes negative-annulment grouping;
DIV-027 avoids NOT IN NULL poisoning for individual unrestricted images. Raw signature
metadata is queried only under an authorized candidate document, with form/image views
where legacy requires them. It writes no signatures and owns no connections.

PersonSearchSql retains simple link-list AND/OR and advanced same-person matching
through authorized person/card/link views. Theme/project descendants use existing
nested-set catalogs. IDs use bounded XML parameters, original XML/display names
never become SQL. Cross-database identifiers remain exclusively in this provider.

SqlSavedQueryStore reads current-operator names/XML through existing vwЗапросы.
Original Save writes name/employee/XML after a separate conflict deletion; Rename
writes only name before deleting its conflict. Each independent command uses the
autocommit DataAccess boundary, with no new outer/ambient transaction or retry.
Individual captured-row predicates/encoding checks remain; partial effects are
retained for explicit read reconciliation, without a multi-command atomicity claim.
[Restoration assignment](../../docs/features/saved-query-pattern-restoration.md).
SQL2008R2 runtime and production parity remain unverified.

SqlCatalogStore implements B09 tree/display through original sp_TreeSubNodes and
sp_DocsList with sole original VarChar path. Display retains source TOP1001;
client sort and lazy visual pages never extend that set. Original tree order and
optional accounting fields are mapped without a replacement matcher. Read-only
before/after guards are not atomic; original fallback settings effects may remain
after a lost/oversized response. Initial settings load uses original sp_Настройки.
[Read restoration](../../docs/features/catalog-read-pattern-restoration.md). Share calls the original
sp_ПередатьАрхивнуюПапку with its server-owned grants and RETURN count, without
a client transaction. DataAccess owns execution; source-based rollback stand tests
cover settings/share, while SQL2008R2 runtime remains unverified.

SqlCatalogStore.Pins updates only the existing varchar(1000) pinned-document field
with exact original-string CAS and transactional authorization for added IDs.
Route restoration and document resolution call original sp_DocFullPath with source
scalar/output descriptors and no client transaction. Original SavedAt matching and
noncatalog-hint date-filter reset stay server-owned. Independent finite settings
receipts survive late cancellation; uncertain responses never retry. MVVM adopts
only the verified original reset before rebuilding lazy navigation.
[Resolve restoration](../../docs/features/catalog-resolve-pattern-restoration.md).
Locate seeks within the bounded original child
result without creating all UI nodes. SqlCatalogStore.People reads
only a captured document's counterparties, rechecking Work/Catalog/DocumentNode
access. Images and messages use the same typed read contexts; no fabricated
WorkFolderKey or schema modification is introduced. SQL2008R2 runtime remains unverified.

SqlCatalogStore.LinkTree preserves field/type/direct-leaf grouping with server
paging and a small authorized presence query. DocumentReadSql shares fixed
source-scope predicates; no user value becomes an identifier. Leaf naming fields
remain unformatted for Presentation.Core. DIV-036 suppresses empty hidden-target
groups; DIV-037 diagnoses malformed pin CSV and refuses silent repair writes.

SqlCatalogStore.TypeLookups implements ITypeLookupReader with source immediate
Parent/NULL synonym-group rules and localized named lists. ROW_NUMBER pages,
single-query locate, at-most-100 selected names and any-child EXISTS avoid full
directory materialization. Read-only calls require a registered principal and
never initialize settings. Two rollback SQL tests include original predicate
comparison; SQL2008R2 runtime and production collation/corpus remain unverified.

SqlSearchResultsReader implements the source FoundNode/GetQueryDocs read-only
contract. SearchResultsSql reuses reviewed typed predicates, authorized views and
an exact saved-XML comparison for cards/media/messages/links. Owner controls read
marks; operator resolves dynamic criteria; organization affects accounting marks
only. Direct saved-query reads never call the found-set mutation. New runtime SQL
validation is pending the reopened B08 testing phase; no schema changes are made.

AdHocQueryDocumentContext extends this contract for nested DocBlock selection.
The supplied owner must match the unique actual SID operator, and every authorized
document read evaluates the reviewed predicate without touching persisted Found.
No saved-query identity is required for this transient read scope. Metadata-only
acceptance rechecks membership; runtime SQL tests remain in the B08 testing phase.

SearchLinkedPreviewContext permits one preview target outside the original query
only through a current authorized direct relation from a still-matching source.
SearchResultsSql nests the original source predicate with its own alias scope,
then checks direction and target ID; values remain parameters. The same scope
flows through metadata and image reads without changing the chosen result.

Accounting lookup uses a separately supplied IDatabaseExecutor for BuhDALC's
vwБазы1s contract. Missing configuration is an unavailable directory, not a list
invented from document posting history. docs/accounting-simulator.md describes
the explicitly authorized separate fixture database; it changes no imported schema.

PrintedForms uses the source localized vwПечатныеФормы and exact form/type links.
Storages reads direct Parent children and bounded recursive routes, ordered by L/ID;
it does not reproduce DTree.FullLoad. Both use the existing DataAccess boundary and
2008 R2-compatible SQL. Runtime SQL/GUI validation for these new reads is pending.

SearchEmployees follows EmployeeParser name permutations against Russian RL and
English columns, with escaped prefix parameters and historical state <5. It does
not borrow the stricter message-recipient filter. Selected names use integer XML
batches; new B08 SQL runtime verification remains pending.

SearchPersons joins SID-scoped vwЛицаИспользуемые to authorized vwЛица for
source word-prefix hints. Each explicit choice inserts one row through the
original recent-use view/trigger in an owned transaction. The existing trigger
retains UTC timestamps and its 200-person cap; no schema object is created or changed.

B11 metadata/person/signature writes preserve original separate autocommit boundaries,
with full read-only preflights and independent authorized receipts. No atomic CAS is
claimed. Ordinary signature INSERT omits image/stamp/geometry columns unless present
in the original route; server GETUTCDATE and original @@IDENTITY are retained and the
actual row verified. Financial deletion precedes a separate signature DELETE; safe
verified prefixes survive failure and quarantine history without invented rollback.
[Signature source correction](../../docs/features/document-signature-pattern-restoration.md).
Native link operations now preserve
original sp_CheckDocsLink/sp_MakeDocsLink and autocommit view order/delete boundaries,
with no custom graph/outer transaction/range locks. Graph return is read after
the entire RPC, without hidden path metadata. Full endpoint/selected-row preflight
is read-only and not atomic authority. Normal creates return actual positive IDs,
and uncertain responses never produce fake history receipts. Native field creation
is refused: the original desktop supplies NULL; field writes belong to web forms.
ScopedSql namespaces provider-owned variables for independent root/target contexts,
preserving quoted strings/XML attributes. Read-only linked-search previews cannot write;
shared membership/grants retain their owning provider rules. No DDL/build schema checks or write retries.
SqlDocumentPropertyPersonsReader reads authorized person names and original card
interval validity (From inclusive, To exclusive) without whole-directory loading.
SqlElectronicFormCreationReader uses named form-present types and the original
service-contract/auto-payment basis join, paged deterministically. URLs code 14
is only a configured handoff, never a database save. Hidden contracts remain absent.
SQL2008R2 syntax is targeted; B11 rollback-only local runtime tests now cover the
original property/signature/link operations and their actual receipts, whole-action
history and hidden Similar filtering. Empty XML sets map to explicit empty roots;
missing image/form revisions never receive that fallback. Synthetic document 125
has lasting persons 1/2, respecting the original last-person trigger; GUI fixture
cleanup restores captured endpoint metadata and removes only owned mutations.
See [B11 validation](../../docs/features/document-properties-validation.md) and
the five `Document*SqlStandTests`/`SimilarDocumentsSqlStandTests` files. Production
server/accounting integration and SQL2008R2 runtime acceptance remain open.

SqlDocumentStampCatalogReader implements B12 chooser metadata through the existing
fn_ПраваНаУстановкуШтампов, with exact-origin/image/write guards and a 4097-row
overflow sentinel. It preserves disabled choices/required approvals and transfers
only bitmap length. Server TVF LOB materialization remains legacy behavior. No DDL,
stamp mutation or durable permission is implied. New stamp runtime/tests/UI are pending.

Selected appearance reads use the same scope/ACL guard and SQL CASE/DATALENGTH
to transfer at most 8 MiB for one definition. Unavailable/missing/oversized data
does not become a placeholder. Private bytes never enter diagnostics; native
decode and final unchanged-definition checks belong to later stamp workflow steps.

SqlDocumentStampOverlayReader uses fn_ШтампыНаИзображении for existing layers,
with exact-origin/image read guards independent of CanAdd/write permissions. Page
metadata retains signature identity/geometry, encoded length and separate stored
page rotation. The selected appearance query is bounded by signature ID and 8 MiB.
Application cross-checks signature revisions; the TVF's existing NOLOCK is not
presented as transactional consistency. SQL2008R2 syntax, no schema changes.

SqlDocumentSignatureStore.Stamps implements the dedicated IDocumentStampPlacementStore
route. Read-only page/artwork preflight compares exact bounded bytes/length and
localized caption, checks current stamp ACL/page range/DSP uniqueness, then the
original dynamic INSERT returns its identity for independent actual-row verification.
There is no client transaction or lock spanning preflight/insert/receipt.
Ordinary AddAsync denies stamp kinds so they cannot bypass the new guards. No hash
truncation, DDL or file-save fiction. Native ordinary/stamp/history/fault regressions
are recorded in the source correction document; production parity remains unverified.
Application must still reserve a clean source or consume a real dirty-save receipt.

SqlDocumentSaveFinalizationStore preserves original ordered SetDocPersons writes
(only document/person IDs), unqualified sp_MakeDocsLink with its three original
inputs, and CheckFax's two-column INSERT. Server defaults/triggers own audit,
rights, replication, graph/cardinality and autodate. Full-revision preflight is
read-only and not atomic write authority; no outer transaction/retry/file RPC.
Late cancellation does not discard an independently verified normal response;
NOLOCK preflight observations alone never authorize completion. B13 native wiring
and SQL/fault/GUI acceptance are pending, separately from simulator evidence.

