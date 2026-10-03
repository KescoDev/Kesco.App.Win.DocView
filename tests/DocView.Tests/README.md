# DocView.Tests

DocumentFullPageCacheTests covers the internal startup flag, validated reuse,
disabled/unknown-evidence modes, fresh authorization/revision, independent thumbnails,
bounded LRU, cancellation and generation retirement. ProcessRendererTests additionally
probes real PDF handles and rejects changed/removed/different archive copies.
The supervised native-content GUI repeats page selection through thumbnails and
checks observed cache policy; no UI setting is added. See
[Full-page cache](../../docs/features/document-page-cache.md) for current evidence.

FoundSearchTests/FoundSearchSqlStandTests/FoundSearchViewModelTests cover DIV-007
atomic found-set replacement, intersection/addition, authorization, rollback,
deadline/cancellation, paging and uncertain-write recovery. SQL tests preserve the
synthetic stand; no DDL. Test-DocViewSourceSearch.ps1 checks the current source-shaped
search entry, shared main results, read-only nested choice and owned shutdown.

SourceSearchLocalWorkflowTests cover nested confirmation/access/selection races and
bounded saved-node location. SourceSearchEditorDraftTests retain literal/unknown
imported values and explicit editor rules. SourceSearchDirectoryTests cover recent
person side effects, historical employees, printed-form scopes and lazy storage
routes. SourceSearchSqlStandTests use original views with rollback fixture DML and
read the separately marked DocView_Accounting_Sim directory. No schema checks run.

ArchitectureTests guard compiled framework-neutral layer dependencies.
ArchiveInteractionTests cover pre-compose reading/captured navigation and post-send
advance decisions outside WPF. SchemaGuardTests now also cover the lightweight
table-column composition gate. Full DDL/fingerprint comparison and its tests were
removed when the user completely disabled that feature.

FolderRenameTests covers normalization, captured targets, duplicate submissions,
timeouts/cancellation and preserving preview state. FolderSqlStandTests uses only
the guarded synthetic empty folder, restores its name, and verifies authorization
and transaction rollback without changing schema. SchemaGuardTests exercises
column composition with in-memory metadata and offline table definitions; no test ALTER/CREATE is sent to SQL.

xUnit-тесты .NET 10 без запуска WPF. ArchiveTests проверяет идентичность/дерево,
страницы симулятора, выбор/очистку карточки, отмену, deadline, закрытие и
конкурентные завершения. PersistenceTests проверяет параметры/границы запросов
и перевод ошибок через fake IDatabaseExecutor. LoggingTests проверяет
структурированные scope и завершение записи при DisposeAsync.

```powershell
dotnet test '.\tests\DocView.Tests\DocView.Tests.csproj'
```

SqlStandTests включаются только через `DOCVIEW_TEST_SQL=1`, иначе явно skipped.
Они используют Windows login на localhost / Документы и существующий импорт
схем. Выполняются SELECT и короткие WAITFOR, без DDL/DML. Проверяются компиляция
views, страницы и карточка SQL fixture, изоляция чужих сотрудников/документов, mapping Unicode/null,
отмена/возврат соединения, command timeout и безопасная ошибка некорректного SQL.
Тест заполненного архива требует набора DOCVIEW-TEST-v1 из
tools/Initialize-DocViewStand.ps1; после замены стенда реальной БД его fixture
необходимо пересмотреть. До заполнения отдельно проверено поведение пустой БД.

```powershell
$env:DOCVIEW_TEST_SQL = '1'
dotnet test '.\tests\DocView.Tests\DocView.Tests.csproj'
Remove-Item Env:\DOCVIEW_TEST_SQL
```

Это не проверка production-базы или SQL Server 2008 R2.
Настоящие query cancellation/timeout используют ограниченное время стенда;
порядок конкурентных application-запросов задаётся TaskCompletionSource.
GUI-тесты запускаются отдельно: tools/Test-DocViewArchive.ps1 (симулятор),
затем тот же скрипт с -SqlStand. Скриншоты и журналы остаются вне Git.

ImagingTests проверяет PDF/TIFF на синтетическом корпусе, ориентацию, BGRA,
частичные tiles/strips, G4, отказы при аннотациях и порче файла. Запускается на
Windows x64 с native PDFium; один класс сериализует его глобальное состояние.
ProcessRendererTests запускает настоящий decoder и отдельный зависающий stub,
в отдельной непараллельной collection: холодный старт apphost не конкурирует с
остальными native/SQL fixtures. Лимиты 8 секунд/20 секунд не увеличены; внутреннее
перекрытие active/queued запросов по-прежнему проверяется самим тестом.
проверяет active/queued cancellation, deadline, restart и disposal; файлы создаются
в собственных временных каталогах и удаляются. PreviewTests не требует кодеков.
SQL-проверка изображения требует tools/Initialize-DocViewImages.ps1. Отдельный
GUI-сценарий: tools/Test-DocViewPreview.ps1. Нативные тесты не доказывают полную
совместимость со всеми production PDF/TIFF или старым viewer.

Native-size TIFF tests compare every pixel of small noisy LZW pages with a
full-raster reference and verify alpha compositing on white. PreviewTests checks
direct page boundaries/invalid input and that new Frame notifications observe
the matching PageIndex. The 116.7 MB corpus stays out of regular unit tests;
WorkerMeasurement and Test-DocViewPreview.ps1 -Stress provide the opt-in load test.

FolderRenameTests / FolderCreateTests проверяют правила, права интерфейса,
MVC-контроллер, неизменность цели, повторные команды, отмену, deadline, потерянный
ответ commit и обновление дерева. FolderSqlStandTests / FolderCreateSqlStandTests
в том же opt-in режиме выполняют DML только на проверенном синтетическом стенде:
переименование/восстановление, создание/удаление своих пустых тестовых папок,
конкуренция, аудит, вложенность, права и откат ошибки/отмены/тайм-аута. Коллекция
SQL stand сериализует эти сценарии с чтением исходного набора. DDL отсутствует.
GUI проверяется Test-DocViewFolderRename.ps1 и Test-DocViewFolderCreate.ps1;
скриншоты сохраняются вне Git.

FolderDeleteTests проверяет явное подтверждение, запрет root/чужого владельца,
повторную команду, deadline/отмену, неверный результат, потерянный ответ и выбор
после удаления. FolderDeleteSqlStandTests создаёт собственное маркированное
поддерево с рабочими записями/общим доступом/правилом, проверяет удаление через
view/триггеры, сохранность исходного дерева и количества архивных записей, затем
реальный rollback ошибки/отмены/timeout после DELETE до commit. Guard и SQL stand
collection общие с созданием папок; cleanup касается только записей своего запуска.
Схема не меняется. tools/Test-DocViewFolderDelete.ps1 отдельно проверяет семь
сценариев окна на симуляторе, включая «Нет»/«Отмена» без записи и сохранность архива.

FolderMoveTests покрывает Into/Before, запреты корня/себя/потомков/чужого владельца,
captured source, commit/отмену/timeout, ошибочный ответ, отсутствие автоповтора,
выбор узла и сохранность документов симулятора. FolderMoveSqlStandTests выполняет
переносы в обе стороны, before-ancestor, root append, сравнивает зависимые записи,
проверяет целостность всего L/R, встречные конкурирующие переносы и создание,
rollback после выполненного UPDATE. Только маркированные тестовые папки и DML;
исходный набор восстанавливается, DDL не выполняется.

DocumentWorkTests и DocumentWorkSqlStandTests добавляют 19 проверок B04.01:
неверные коды/ответы, доступ, captured context, повтор/потерянный ответ, создание
назначения, отмена/deadline, параллельное добавление и rollback. SQL-тест временно
создаёт уникально маркированный документ без work memberships; cleanup по точному
ID/маркеру/создателю удаляет только его. Общий stand guard и SQL collection исключают
чужие наборы и пересечение сценариев. Новый GUI-сценарий —
tools/Test-DocViewDocumentWork.ps1 (--demo), checkpoints/JSON вне Git.

WorkBatchTests/WorkBatchSqlStandTests: 16 новых проверок пакетных расположений,
очереди MVC, mixed/root/copy/move/end-work, отмены, commit/потери ответа и rollback.
SQL создаёт только маркированные локальные документы, папку и сообщения; проверяет
реальные процедуры read/keep, чужого получателя/другой документ/дочерние сообщения.
Требует пустых UDP registrations и stand activity, cleanup восстанавливает набор.
tools/Test-DocViewWorkBatch.ps1 — отдельный --demo UIA сценарий, включая регрессию
TwoWay-привязки ReadMessages и закрытие владельца с открытым дочерним редактором.

WorkHistoryTests и WorkHistorySqlStandTests: 12 проверок выбранных пользователем
ограничений legacy, 50 записей/LIFO/redo-clear, дубликата, mixed first-document,
source-folder end-work, неизменности прочтения, регистрации MVC, очереди/закрытия,
неопределённого ответа, недоступной папки и rollback. SQL использует маркированный
Fixture B04.02 с полным cleanup. GUI — Test-DocViewWorkHistory.ps1;
-NativeKeys дополнительно использует Ctrl+Z/Ctrl+Y в проверенном окне DocView.

MessageTests/MessageSqlStandTests: 16 проверок B06.01 — ограниченная очередь,
последнее выделение, stale completion, hidden/clear/shutdown, ошибки/deadline,
страницы, роли 23/24, own/substitution/outgoing/personal, дочерние сообщения,
язык, отзыв замещения и отсутствие read side effects. SQL использует guarded
rollback-only Fixture из SubstitutionSqlStandTests; sender/time и язык — только
синтетические данные, триггеры не отключаются. Счётчик unread проверяется через
реальный receipt и work-trigger, а не произвольное присваивание флага.
GUI: Test-DocViewMessages.ps1; регрессия отделения имени от счётчика —
Test-DocViewFolderRename.ps1. Снимки и отчёты остаются вне Git.

MessageReadTests/MessageReadViewModelTests/MessageReadSqlStandTests покрывают
B06.03: обход всех текущих сотрудников, продолжение после ошибки отдельной пары,
сохранение подтверждений при поздней отмене, min/max и max-only unread, полную
историю диапазонов, смешанную историю work/message, отзыв доступа, child/foreign
изоляцию и отсутствие создания настроек. Виртуальные часы проверяют одноразовый
deadline и отмену при смене выделения/закрытии без ожидания пяти секунд.
Reconciliation сохраняет выделение и удаляет отозванную ветку. GUI находится в
tools/Test-DocViewMessageRead.ps1 (-Automatic и -NativeKeys).

MailingListTests проверяет правила, scoped draft, confirmation, deduplication,
uncertain outcome, duplicate command, deadline и shutdown. MailingListSqlStandTests
проверяет authorized views, владельца/shared/substitution, paging/eligibility,
каскады и реальные rollback после ошибки/отмены/timeout; concurrent member/share
writes не перетирают соседний набор. Коммитящие тесты используют уникальный DV-ML
маркер на guarded стенде и удаляют созданную запись в finally.

## Search XML compatibility (B08.01)

LegacySearchXmlTests covers B08's ten compatibility families, old send masks,
preserved attributes/unknown nodes, idempotency, ambiguous/partial input, malformed
XML, prohibited DTD and size/depth/option bounds. These are source-derived synthetic
fixtures; they do not establish complete criterion validation or production XML parity.
SearchXmlExecutionTests adds audited ID AND/OR and inclusive calendar boundaries,
Today/missing/reversed ranges, explicit omission/unrestricted confirmation, stale
review invalidation and owned cancellation during analysis. FoundSearchSqlStandTests
also executes combined typed predicates against the real views in rollback fixtures.
Test-DocViewFoundSearch.ps1 exercises the lazily created XML tab and explicit review.
DistributionSearchTests covers the ten repaired image-log families, indivisible
group review, same-image/channel employee conjunction and DIV-010 negation.
DistributionSearchSqlStandTests uses table-variable log fixtures with real authorized
views/found triggers, plus rollback DML against the real fax log/mapping. No sending,
schema changes or disabled triggers. The GUI demo distinguishes email/successful
fax/failed fax and verifies the negative complement through old XML names.
DIV-011 shares literal destination cases between simulator and SQL: prefix/substring,
metacharacters, quotes, Unicode/whitespace and long escaped patterns. SQL additionally
checks the negative complement; XML/domain tests preserve original values and stored
modes while new conditions default to substring. GUI checks full email and literal %.
DocumentTextSearchTests/SqlStandTests share title/number examples covering empty
values, native/English type fallback, exact fragments, alphabet equivalence, suffix
escaping and conjunction boundaries. SQL updates real synthetic metadata with
original triggers inside rollback, and checks every approved character substitution
against the database function in both cases. This is not production/SQL2008R2 parity.

## Notification foundations (B07.01)

NotificationTests checks audited wire examples and malformed/oversized packets,
bounded coalescing under 10,000 publications, failure recovery and shutdown ownership.
Loopback tests replay duplicate/reordered/dropped/delayed packets and release a real
socket. This does not prove production native UDP, SQL registration or WPF parity.

NotificationCoordinatorTests verifies DIV-005 with an injected clock, cancellation,
single refresh ownership, preserved navigation/message paging, lost access and late
responses. No database access contract changes are needed for this client stage.

NotificationSubscriptionTests/SqlStandTests cover the approved subsequent DIV-006
adapter: original registration/usage triggers, permission refusal before writes,
renew/recreate, uncertain commits, cleanup before port release and real loopback.
SQL condition dictionary fixtures are seeded only inside rollback transactions;
no native sender, schema change or durable registration is introduced on the stand.

B09 coverage lives in CatalogDomain/Workflow/LinkTree/Controller/Lookup/SqlStandTests.
It verifies typed scopes, bounded lazy navigation, immutable original drafts,
atomic grants/settings/pins, stale reads, write quarantine and observed shutdown.
SQL fixtures preserve original triggers and roll back all rows. See
[catalog validation](../../docs/features/catalog-validation.md); functional tests
do not establish SQL2008R2 runtime or mandatory legacy screenshot parity.

DocumentTypeLookupTests/DocumentTypeLookupSqlStandTests add 19 source chooser
contracts: unfiltered named directory, direct children/synonyms, invisible-child
default C, exact ID/flag edits, unchanged missing/invalid input, latest/cancel/
deadline/drain, rapid accept and original SQL predicate comparison with rollback.
The corresponding supervised GUI is tools/Test-DocViewTypeLookup.ps1.

SourceLookupSqlStandTests covers exact printed-form names and literal filters,
lazy storage sibling pages/routes, historical employee states and explicit
operator-scoped person history through the original SQL views/triggers. DML
rolls back; it does not create schema objects or bypass authorization. Person
fixtures require the legacy-normalized search copies supplied by the stand seed.

SourceLookupLifetimeTests verifies two-phase cancellation before drain for lookup
and person editors, including providers ignoring cancellation and late publication.
CatalogSqlStandTests compares every visible nested/unnamed-group path and paged
document result with original procedures inside rollback transactions.
