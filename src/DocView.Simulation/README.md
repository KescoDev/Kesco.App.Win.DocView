# DocView.Simulation

B10 stand contracts: SimulatedDocumentContent provides multiple typed versions/printed/
data with independent authorized context, explicit rotations and copy-completion
events. SimulatedContentRenderer generates bounded deterministic fixture pixels,
not production file bytes. SimulatedWebSelectionValidator validates explicit
directory fixtures for the same session contract as SQL. Contract/GUI evidence and
production limits: [B10 progress](../../docs/features/document-content-progress.md).
Explicit `--demo --demo-pending-render` holds rendering in a cancellation-owned
task without a timer; the supervised GUI verifies owner shutdown during a pending
request. It cannot select the production provider or claim native decoder fidelity.

SimulatedSharedFolderStore owns separate incoming read/full folders, inherited
grants, explicit revocation, independent document visibility and atomic snapshot
publication. SharedFolderTests covers its contracts. It borrows the archive for
owner-folder existence; it does not simulate the complete production permissions
model or cross-store atomic external folder deletion.

SimulatedArchiveReader.FolderRules shares the folder lock for immutable save/apply
publication. Deletes preserve source input order with before/after individual fault
hooks and verified-prefix failures; a lost response does not restore a removed row.
Portable UI quarantines further writes until explicit reread. This is a simulator
contract, not proof of native transaction/trigger behavior.
Typed message/signature/person/type
facts and directed links avoid parsing display captions. Sent/received automatic
routing is distinct from manual DIV-057 matching. SimulatedSubstitutionArchive maps
isolated owners and explicit grant revocation; SQL collation is approximated only.
FolderRuleTests covers these contracts; production delivery is not simulated fully.

SimulatedImageMetadata rows own consistent per-image storage/size/pages/format facts.
Do not supply both metadata and independent storage arrays. Same-image matching
cannot combine measurements from two different files. Stored formats are TIF/PDF.

Storage search owns per-image storage ID arrays and immutable catalog intervals.
Empty arrays explicitly model no images; missing fixture entries are errors.
Subtree intervals assume a valid nested-set catalog. Zero/unassigned locations are
simulated for legacy semantics even though the current stand's FK has no zero row.

IncomingFaxCriterion reuses owned visible distribution facts: channel Fax and
Outgoing=false, irrespective of Successful. Unlinked or unauthorized fax events
must not be supplied as visible image events. IncomingFaxSearchTests guards this
distinction from DIV-010 outgoing success filtering.

Content-presence searches reuse owned completion snapshots for form/image existence.
Missing snapshot data is a fixture error, not inferred absence. Broken content is
still returned with the approved independent integrity diagnostic.

SimulatedPrintedForm facts carry an authorized image's form ID and name resolved in
the synthetic operator language. The found store copies lists; absent fixture entries
have no printed forms. Matching models exact names with SQL trailing-space equality,
positive-ID existence without catalog names, and approved DIV-020 negative quantifiers.

SimulatedTypeCatalog owns a validated parent hierarchy for S/C searches. Similar
types are siblings, except unnamed groups select direct children; ordinary root
types select themselves. Descendants traverse a cached adjacency list with a queue,
expanding each node once. Missing type/document fixtures fail explicitly; missing
selected IDs match nothing (DIV-019). Shared type examples also run on SQL's L/R tree.

SimulatedFoundSearchStore optionally owns synthetic descriptions separate from
result rows. Description searches use literal substring AND/OR; omitted fixture
descriptions are empty. Shared DescriptionSearchTests examples also run on SQL.

SimulatedFreeSearch interprets the whole synthetic authorized catalog before other
AND conditions, preserving type/title recognition, number OR and last-date rules.
Optional additionalSearchTypes model types without visible documents. It owns type
pairs and borrows immutable store search copies; OrdinalIgnoreCase approximates SQL
collation. FreeSearchExecutionTests shares expected results with SQL stand tests.

SimulatedFoundSearchStore — отдельный найденный набор одного синтетического
оператора. Replace/intersect/add публикуются атомарно, чтение ограничено страницей.
Перед commit можно внедрить контролируемую ошибку/отмену для contract tests.
Он не имитирует production-права; экземпляр принадлежит composition root.
Типизированный XML-путь поддерживает ID AND/OR, границы/отсутствие даты и
пересечение условий. ID-множества пересекаются без линейного поиска каждого кода
для каждого документа; отмена проверяется между условиями и перед публикацией.
Для ВРаботе constructor принимает отдельный snapshot уже видимых рабочих записей
и текущего сотрудника. Он не выводит членство из наличия документа и не имитирует
права production; реальные замещения проверяются SQL integration-тестом.
SimulatedDistributionEvent — отдельный snapshot видимых событий распределения.
Matcher сохраняет группировку по изображению/транспорту и фильтры DIV-010;
реальной отправки нет. Назначение использует буквальные StartsWith/Contains по DIV-011,
OrdinalIgnoreCase для тестовых данных, без эмуляции всех правил SQL collation.
Экземпляром владеет store.
Для текстового поиска каталог содержит сырые названия/номера; RL-копии готовятся
один раз. Необязательные английские названия типов привязаны к ID документа и
захватываются в snapshot. Поиск пустого собственного названия и отображение
названия типа разделены, как в SQL. DocumentTextSearchTests использует тот же
набор бизнес-примеров, что SQL stand-тест.

Явный тестовый адаптер IArchiveReader, зависит только от Application и моделей.
Program выбирает SimulatedArchiveReader только по `--demo`. Один сотрудник,
две папки и 125 синтетических записей позволяют проверять страницы и пустую
папку без БД. Задержки принимают CancellationToken. IFolderWriter изменяет название
папки только в памяти экземпляра; после перезапуска исходные названия восстановятся.
Проверки переименования: FolderRenameTests и Test-DocViewFolderRename.ps1.
IFolderCreator создаёт пустые дочерние папки в памяти, сохраняя родителя и разрешая
дубликаты имён. Снимки чтения и записи синхронизированы одним коротким lock;
ID уникальны внутри экземпляра. FolderCreateTests и Test-DocViewFolderCreate.ps1
проверяют создание, обновление дерева и отмену без обращения к SQL.

IFolderDeleter удаляет собственное поддерево итеративно под тем же lock. Чтение
удалённой папки больше недоступно; исходные 125 документов остаются в корне.
FolderDeleteTests и Test-DocViewFolderDelete.ps1 проверяют подтверждение, обновление
дерева и сохранность архива. Каскады SQL и production-права этим не моделируются.

IFolderMover меняет Parent/порядок в памяти под тем же lock, запрещает циклы и
сохраняет документы/потомков. Into в текущую обычную папку — no-op, Into в корень
ставит папку последней; Before вставляет перед соседней целью. Новый ребёнок
получает порядок после последнего брата, независимо от identity. FolderMoveTests
и Test-DocViewFolderMove.ps1 проверяют эти правила и согласованность UI.

Это не симулятор production-авторизации, UDP или изображений. Ошибка SQL никогда
не включает его автоматически. Используется ArchiveTests и UI-сценарием
tools/Test-DocViewArchive.ps1; данные не содержат реальных документов/лиц.

IDocumentWorkStore добавляет доступный документ 2001 без начальных рабочих записей
для полного UI-сценария B04.01. Собственные memberships хранятся отдельно от
архивных метаданных; повторное добавление идемпотентно, удаление папки сохраняет
документ. Существующие 125 документов находятся в root и папке 10 с разными
WorkItemId; новый ряд получает ID от 251. Все изменения сбрасываются при перезапуске.
Симулятор не воспроизводит production-права/UDP и не подменяет SQL integration.

IWorkBatchStore атомарно применяет явную дельту под folderLock. Удалённые базовые
memberships и прочтение моделируются отдельно; Lookup продолжает видеть архивный
документ после end-work. Непрочитанность синтетическая, не отправка сообщения.
SQL-процедуры и реальные recipient rows проверяются отдельными integration tests.

SimulatedSubstitutionArchive включается только --demo-substitution. Два независимых
SimulatedArchiveReader представляют собственные рабочие записи и замещаемого
сотрудника 2 для того же архива. У второго folder IDs смещены на 1000, work IDs
на 100000; Granted моделирует явный отзыв. Администрирование папок остаётся у
первого адаптера. SubstitutionTests и Test-DocViewSubstitution.ps1 проверяют MVVM/UI;
SQL-авторизация, календарные границы и аудит этим симулятором не доказываются.

IMessageReader возвращает 125 сообщений для документа 1001 и по 3 для остальных;
чтение использует текущую видимость и состояние синтетических memberships.
Workspace содержит точные счётчики этого симулятора под folderLock. Роли,
приоритет получателей и язык проверяются SQL-тестами, а не этим набором.

IMessageReadStore моделирует отдельные отметки основных сообщений под folderLock,
диапазоны истории и счётчики. SimulatedSubstitutionArchive обходит два текущих
контекста при активном Granted. ReadDelayMilliseconds по умолчанию 0;
--demo-auto-read задаёт 5000. Это явный тестовый режим, а не значение SQL-настройки.
MessageReadTests/ControllerTests и GUI проверяют очередь и историю; SQL side effects
остаются предметом integration tests.

SimulatedMailingListStore — отдельный явный in-memory адаптер B06.02: свои,
замещаемые и shared списки, изменения только владельца, отдельные member/share
наборы. Справочник содержит три синтетические записи; поиск в нём упрощён до
совпадения частей имени и не доказывает SQL collation/parser parity. Все снимки
и записи защищены коротким lock; внешних отправок и записей БД нет.

DIV-002: batch writes and replay capture actual membership deltas under folderLock.
Substitution translates both request and receipt folder identities; whole-action
undo restores every affected placement while leaving the other employee untouched.

SimulatedMessageSendStore is the in-memory --demo sender. It records sent messages
in the operator view, has an explicit missing-recipient test event, and never sends
externally. It does not establish recipient permissions/folder rules; those use SQL
integration fixtures. --demo --demo-missing-recipient rejects synthetic employee 3.

UdpNotificationSimulator replays explicit bounded wire scripts to IPv4 loopback only.
Ordering, duplicates, omitted packets, malformed bytes and one-shot delays are script
data; the caller awaits replay and owns the immutable input bytes. The simulator owns
its socket, makes no SQL registrations and does not promise UDP delivery. B07 tests
exercise the real receiver; production UDP/native SQL calls remain unverified.

SimulatedNotificationSubscriptionStore models registration, trust=3, three missed
emissions expiring a row and document-usage increments on insertion only. It never
touches SQL or pretends the native sender is installed. Session tests combine it
with real loopback receivers to verify the same application-facing lifecycle.

SimulatedFoundSearchStore accepts explicit ContentMissing diagnostics on synthetic
catalog rows; it retains those rows and reports the resulting set's damaged count.
The WPF --demo-content-missing option marks document 1125 for the DIV-013 GUI test
and 1124 with SignatureWithoutForm for DIV-014. Both diagnostics remain independent.
This models diagnostic/display behavior only; SQL tests check real content existence
and authorization. Normal demo catalogs make no assertions about production files.

Optional DocumentCompletionSnapshot entries provide owned, immutable form/signature
facts for completed/incomplete searches and derive both integrity diagnostics. Missing
snapshots are a fixture error, not an assumed completion status. Demo documents 1001/1002
have forms completed by different authors; 1003 has images annulled by different authors,
1004 by one author. Domain truth cases and SQL stand tests validate the same search rules.

Search fixtures now include SimulatedSearchMessage with explicit per-view visibility,
SimulatedFormFinancialFacts with owned form/curator/posting/operation arrays, and
SimulatedSearchDocumentLink adjacency lists for direct/transitive search. These emulate
the B08 predicate contract, not production permissions or accounting infrastructure.
The demo supplies concrete message/form/financial/link examples; image audit facts are
optional fixture values on SimulatedImageMetadata, with default zero/null meaning
unrecorded synthetic metadata. New tests and simulator GUI runs await the B08 testing phase.

SimulatedSignatureSearchFacts owns recorded signature metadata, authorized image IDs,
form visibility and the independent main pointer. Null references and damaged records
are accepted for regression scenarios. The demo includes form completions, distinct
image annulment authors, a stamp and a mixed restricted/unrestricted image document.
These fixtures are implementation inputs; their new GUI scenarios have not yet run.

SimulatedPersonSearch copies authorized person links and metadata plus optional
theme/project nested sets. Attribute selectors resolve once per criterion; simple
identity searches require no person attributes. Demo persons cover organization,
individual, bank, verified/unverified, themes, responsibility and project conditions.

SimulatedSavedQueryStore owns an atomic current-operator dictionary protected by one asynchronous semaphore. Fixtures may inject an encoding policy; production collation is not claimed. Composition disposes the adapter after controllers drain. New scenarios remain pending the B08 testing phase.

SimulatedCatalogStore is the B09 synthetic catalog/lookup/settings/grant adapter. It has explicit facts, injectable time/precommit failures and copy/publish grants; no SQL fallback or SQL collation emulation.
Original resolve simulation uses separately captured SavedAt facts, preserving the
catalog-hint no-reset and noncatalog-hint document-filter reset. Unknown SavedAt
under an active filter fails before any simulated change; image archive dates are
never substituted. Person hints remain independent of grouping order. Native
unordered selection/collation are approximations, not production parity.
[Resolve contract](../../docs/features/catalog-resolve-pattern-restoration.md).

CatalogDemo explicitly supplies 125 archive documents, all lookup kinds and a
cyclic direct-link graph. Pins use exact original-string CAS; unavailable IDs are
retained. ExistingRights of any type suppress duplicate type-8 grants. Facts/links
are defensively copied. DocumentPeople reads use the borrowed stand Work source
for membership checks, or captured catalog/direct-link scopes. Composition owns
the store and disposes it after the catalog queue and detached controllers drain.

LinkFacts/Fields supply explicit synthetic MenuList grouping/order, independently
of pair-only graph fixtures; their snapshots are copied. Presence and leaf reads
recheck the borrowed Work source or catalog/direct-link scope. This does not
establish SQL authorization, collation or production popup parity.

TypeLookups supplies named/direct-child/unnamed-parent sibling fixtures without
document or organization filters. CatalogDemo includes types without documents,
an unnamed synonym group and two named siblings for the source chooser GUI.
Any-child existence includes invisible groups. These copied facts are explicit
simulation; they do not establish SQL localization or production directory parity.

PrintedForms and Storages add copied, explicit form/type and storage-parent facts
for the source search pickers. No relation is inferred from numeric IDs or from
documents. Their new controller/provider/GUI checks are pending the B08 test phase.

SearchEmployeeDirectory contains explicit name components and state, including a
former employee. Its prefix-permutation matcher models the source historical
directory, not the approximate B06 recipient-name simulator.

SearchPersonDirectory and InitialRecentPersons keep exact synthetic name/RL facts
separate from operator recent membership. Explicit Remember updates a serialized
200-entry LRU substitute; this does not validate production trigger permissions.

