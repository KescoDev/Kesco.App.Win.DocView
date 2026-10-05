# DocView.Application

EditedAcquiredFaxDocumentSaveSource captures an actual shared unarchived draft and
revision separately from the original registered fax descriptor. SaveAll preparation
uses that owner's existing page queue, transfers newly encoded output before checking
it, and preserves dirty/history. No fictitious archive baseline or source lease is
transferred to Presentation. Acquisition subset/remainder routes remain unavailable.
See [acquisition assignment](../../docs/features/document-save-acquisition-editing-assignment.md).
IDocumentEditingDraftOwner exposes only borrowed draft commands/lifetime/notifications;
archive and acquisition registries retain their distinct identities and disposal.

The shared editing registry reserves absence of all affected printed-form owners
atomically (DIV-131). The root's save boundary holds that bounded group across its
one observed dispatch; Busy never discards a draft. Shutdown joins the single group
release observation only after all markers are removed. Native SQL remains unchanged.

DocumentFaxSaveCaptureService reads exact fax acquisition defaults with a finite
deadline and safe timing logging before file preparation. Facts carry no path,
lease, archive IDs or dispatch authority. DocumentFaxSaveDefaults appends known
people after template initialization without changing document date/requisites.
AcquiredFaxDocumentSaveSource binds an independently registered descriptor;
preparation retains a fresh source lease before validation and native output.
Missing date/current association are explicit failures. Native file adapter,
desktop wiring and B13 functional/GUI acceptance remain pending.

DocumentSaveRemainders optionally persists stand companion files before first-save
preparation completes. Recovery imports immutable source/content/second observations,
never an executable first request. It opens renewed leases only for copy/replacement,
checks the original pinned second token on readonly recovery and transfers verified
companions before provider shutdown. PendingOperationIds includes dormant durable
metadata; PendingCount represents temporary ownership that blocks disposal.
Actual second pre-admission rejection can survive restart. Failed observation
publication does not unlock cleanup; recovery retries only storing that response.
This uses IDocumentSaveRemainderPersistence, without SQL/filesystem/WPF types.
See [subset/recovery assignment](../../docs/features/document-save-subset-assignment.md);
new fault/crash/GUI acceptance follows the remaining B13 logic/visual.

DocumentArchiveMutations/DocumentImageDeletionService owns bounded confirmed-target
deletion and exact-ID historical recovery, cancellation/drain and safe operation
timing. Current facts and durable evidence belong to the provider; it never deletes
archive bytes, repeats an unknown operation or creates a save checkpoint.
[Original and standalone contract](../../docs/features/document-archive-mutations-assignment.md).

SavedQueryService serializes current-session commands with finite bounded async
ownership; original native save/rename/delete have separate completion boundaries.
SavedQueryException/SavedQueryCanceledException retain closed confirmed step flags
and actual source identity after partial effects. Rename preserves raw original XML
without requiring its parsing or invoking an XML-column save.

DocumentSaveTemplateSession owns the immutable process-local native-session template.
DocumentSaveNativeActions bridges verified native follow-ups to existing root Work
and current property use cases, binding the authenticated actor before owned desktop
handoffs. It adds no SQL writer or save transaction; stand composition excludes it.
The follow-up coordinator owns timing, one-shot dispatch and common safe logging.
[Continuation contract](../../docs/features/document-save-followups-assignment.md).
DocumentSavePreferencesService owns finite queued per-dialog settings load and optional
choice persistence after required save completion; neither grants native save capability.
[Original defaults and fields](../../docs/features/document-save-defaults-assignment.md).
DocumentCreationTypeService lazily reads one current type before requisites review;
Domain applies its original protection/custom-name defaults explicitly. This grants
neither EForm authorization nor native save capability.
DocumentCreationSimilarService owns one finite queued original new-document
lookup and returns only bounded visible metadata tied to the captured candidate.
Any selected target requires a separate current rights/revision review.

DocumentSave owns the B13 phase/receipt ports and one bounded save/recovery queue.
DocumentSaveCoordinator requires durable intent before its single nontransactional
dispatch, independent exact content confirmation and separate required finalization;
unknown outcomes retain ownership and recovery never resends. Failed original RPCs
can preserve observed positive output IDs in the journal; they never trigger automatic
finalization, cleanup or successful checkpoint. Backend provenance prevents simulator
results from checkpointing native archive sources. No UI/SQL/file
APIs enter these use cases. Concrete adapters, visual and stage acceptance remain
in progress: [B13 status](../../docs/features/document-save-progress.md).

DocumentCreationReviewService uses a creation-only current-fact port rather than
a fake DocumentId=0 persisted snapshot. Immutable input/facts/candidate and exact
explicit decisions are rechecked under bounded one-active/sixteen-wait admission;
30s includes queue. MissingNumber requires a renewed NoNumber input. Safe typed
events contain no requisites/person values. No SQL/file mutation or native save
capability is implied. Concrete reader/type/template/Similar/desktop acceptance
follows [the creation assignment](../../docs/features/document-creation-review-assignment.md).

Display/IPhysicalDisplayReader is the optional platform port used by editor Views
for manufacturer-reported physical sizing. Only a device-pixel rectangle and
independent densities cross the boundary; no HWND, device identity or UI dependency.
Unknown is explicit and logical UI DPI cannot substitute for physical measurements.
[Contract and limits](../../docs/features/document-editor-display-assignment.md).

Diagnostics/DocViewLogClassifications is the portable .NET compliance taxonomy for
typed diagnostic parameters: confidential and personal attributes require erasure
in the standard common composition. Only abstractions/source generation enter this
layer; concrete redactors, logger factory, sinks, queues and delivery stay in
Infrastructure. Domain has no logging/compliance dependency. New typed events must
use fixed templates and reviewed safe parameters; logging data does not grant access.

DocumentFullPageCache is a separate application-lifetime 128 MiB/eight-frame LRU
for repeated full-page opening. DocumentContentCatalog rechecks current authority,
exact revision/rotation/copy scope and optional technical source evidence before
reuse, then rechecks DB state afterwards. Unknown evidence decodes again. Disabled
mode never reads/populates this cache; visible thumbnail caching remains separate.
The session registry owns invalidation/shutdown. Configuration and verification:
[Full-page cache](../../docs/features/document-page-cache.md).

B12 DocumentEditingNotifications publishes at most one latest immutable state per
borrowed view (maximum sixteen subscriptions). Mutation actions/history remain
ordered and never coalesced. Command receipts and notifications share a monotonic
local version; no UI callbacks or pixel buffers travel through this state stream.
Session close completes all readers; each view disposes only its registration.
Subscription.Current borrows immutable current metadata under the same short
publication lock so a delayed view projection cannot authorize stale frame display.
It grants no permission and never invokes a View callback from the producer.

B10 ports in progress: DocumentContentCatalog revalidates exact image/rotation/
copies, DocumentSessionRegistry owns bounded shared renderers and per-view leases,
DocumentRenditionCache owns a managed byte LRU. WebSelectionBroker/Session serialize
authorized person/employee proposals independently of HTTP/browser implementation.
Both callback channels share one terminal result. None depends on WPF/CefSharp.
Build-only status and remaining integration/tests: [B10 progress](../../docs/features/document-content-progress.md).

SharedFolderService owns scoped reads, membership writes and actual-owner grant
edits through ISharedFolderStore/ISharedGrantStore. It validates bounded receipts,
propagates cancellation/deadlines and preserves confirmed late commits without
retrying uncertain writes. WorkHistory records/replays whole shared actions through
the same port. SharedFolderTests/SharedFolderCoordinationTests cover the workflow.

FolderRuleService owns B05.03 validation, deadlines and safe receipt checks through
IFolderRuleReader/Writer/Application. Save never applies; source CRUD may preserve
partial deletion effects, without an atomic CAS promise. Native Apply acknowledges
without exact transition evidence; only the simulator supplies transitions for
history. Tasks belong to presentation; no implicit retry.
FolderRuleCoordinationTests covers cancellation/late commits and invalid receipts.

ILegacySearchXmlAdapter / LegacySearchXmlResult define the B08 compatibility
boundary before typed criterion validation. The result retains original XML,
known conversions and non-content diagnostics; successful parsing is not a valid
search or authorization to execute it. ISearchXmlAnalyzer adds per-criterion review
and typed predicates; FoundSearchViewModel requires explicit DIV-008 omission
confirmation. SearchCriteriaAsync uses the same deadline/commit contract as ID search.

FoundSearchService/IFoundSearchStore implement the first B08 ID-search slice:
replace/intersect/add to the current operator's persisted found set (DIV-007),
bounded reads, cancellation/deadline and sanitized unknown-commit failures.
Called by FoundSearchViewModel; no XML-to-SQL compiler or UI dependencies.
FoundSearchTests and FoundSearchSqlStandTests cover its contracts.

Database-neutral archive reading. ArchiveBrowser orchestrates workspace/list/card
loads through IArchiveReader, validates results, propagates cancellation and a
30-second deadline, and logs safe correlation/outcome/duration information.
Depends on Domain, Imaging.Contracts and Logging.Abstractions. Presentation calls its use cases;
SQL and simulation adapters implement the port. No WPF or concrete DB APIs.

Callers own and await tasks; adapters honor cancellation. No implicit retry,
or read-state changes in browsing. Read requests are not one transaction.
ArchiveAccessException is the sanitized provider error contract. ArchiveTests
exercises behavior without a UI or database; adapter tests cover the same port.

DocumentPreview rechecks visible main-image locations through IDocumentImageCatalog
before each IImagePageRenderer call, combines stored/view rotation and owns the
30-second cancellation deadline. Renderer disposal belongs to the composition root.
PreviewTests validates visibility, rotations and presentation state without codecs.

FolderRenamer performs own-folder rename through IFolderWriter, normalizes legacy
names and propagates a 30-second deadline. One provider transaction owns the write;
no retry occurs. FolderWriteException requires reconciling state after a possibly
lost commit response. FolderRenameTests cover this workflow independently of SQL/WPF.

FolderCreator invokes IFolderCreator for own root/nested-folder creation. It validates
the full name and returned owner/parent/identity, bounds the operation to 30 seconds
and preserves confirmed commits after late cancellation. FolderCreateTests covers
these contracts; no schema, nested-set algorithm or WPF state belongs here.

FolderDeleter invokes IFolderDeleter after explicit presentation confirmation,
rejects root deletion and validates the committed FolderDeletion receipt. It owns
the 30-second deadline; the provider owns an atomic subtree transaction. Work
memberships are removed while archive documents/files survive. FolderDeleteTests
checks cancellation, invalid receipts and uncertainty without automatic retries.

FolderMover validates FolderMove intent and the committed source receipt through
IFolderMover. It bounds the write to 30 seconds and logs IDs/outcome/duration.
The provider serializes hierarchy changes and preserves work/document identities;
the MVVM controller owns the task and reconciles unknown results without retry.
FolderMoveTests and FolderMoveSqlStandTests cover these contracts.

DocumentWorkService обслуживает точечное чтение по коду, чтение расположений и
добавление одной рабочей записи через IDocumentWorkStore. Проверяет snapshot и
квитанцию, передаёт отмену/deadline, сохраняет подтверждённый commit при поздней
отмене, не повторяет записи автоматически. SQL и права текущего входа принадлежат
provider; DocumentWorkTests проверяет контракт без WPF/БД.

WorkBatchService/IWorkBatchStore обслуживают B04.02: читают полную выбранную группу,
проверяют лимиты/ответы, копируют входы, применяют дельту папок или end-work.
Один пакет — одна транзакция provider; неопределённый commit не повторяется.
До 1000 ID, 256 изменений и 10000 пар; сообщения читаются только по явному выбору.
WorkBatchTests проверяет права/контракты, cancellation/deadline и результат.

WorkHistory хранит 50 целых действий, до 10000 фактических переходов в каждом.
WorkBatchReceipt получен внутри исходной транзакции; undo/redo атомарно применяет
все изменённые пары, включая удаления и end-work. Дубликаты не регистрируются.
Replay через WorkBatchService не отменяет прочтение сообщений и перемещает стек
после подтверждения. [B04.03](../../docs/features/work-history.md),
[согласованное расхождение DIV-002](../../docs/legacy-divergences.md).
B05.02 расширяет work use cases на авторизованного замещаемого сотрудника без
смены DB-neutral API. EmployeeId означает захваченный рабочий контекст; реального
оператора, даты назначения и аудит определяет provider. Folder CRUD остаётся
own-only. История не перенаправляет операции при смене выбранной ветки.

MessageBrowser/IMessageReader — read-only B06.01: ограниченная страница, проверка
идентичностей/дубликатов, отмена и deadline 30 секунд. null означает утрату доступа,
пустая страница — отсутствие сообщений. Просмотр не изменяет recipient rows.
MessageTests проверяет эти контракты; ручное/автоматическое прочтение — B06.03.

MessageReadService/IMessageReadStore (B06.03) выполняют отметку всех текущих
сотрудников для захваченных документов. Одна подтверждённая пара сразу поступает
в общую WorkHistory как MessageHistoryEntry. Ошибки отдельных пар собираются в
MessageReadBatchException после остальных попыток; явная отмена останавливает
обход. Повторов записи нет. Undo/redo использует весь сохранённый min/max, включая
legacy-различие первоначального unread и redo. MessageReadTests проверяет контракт.

MailingListService/IMailingListStore обслуживают менеджер списков и справочник
адресатов. Validate/capture до записи, 30-секундный deadline, отсутствие retry и
сохранение подтверждения при поздней отмене. Имя/участники и общий доступ меняются
отдельными транзакциями provider; владельца определяет текущая идентичность БД.
MailingListTests и MailingListSqlStandTests проверяют контракт B06.02.


MessageComposeService / MessageSendService now serve MessageSendViewModel through
SqlMessageSendStore or the explicit demo adapter. DIV-001 rejects empty effective
messages; DIV-003 rejects any missing recipient transactionally. Partial commit IDs
remain observable after dispatch failure. See the [single divergence register](../../docs/legacy-divergences.md)
and [B06.02](../../docs/features/message-send.md); no bodies/recipients are logged.

NotificationQueue is the B07 foundation: any producer publishes invalidation hints,
one consumer awaits authorized refresh work. At most 256 distinct pending hints and
one wake-up are retained; overflow/failure require full reconciliation. No periodic
timer or automatic retry. Its owner must cancel/drain it before disposing readers.
NotificationTests covers bursts, duplicate collapse, overflow, failure and shutdown.
WPF reconciliation and the separate subscription lifecycle now consume these contracts;
production/runtime limits remain in [B07.01](../../docs/features/notifications.md).

NotificationSubscriptionSession owns at most nine receivers (operator 11 and up
to eight distinct main/owned-child documents 14), their observed tasks and one bounded lifecycle queue. Existing
activation/60-second checks, selection and packets trigger renewal; no second timer.
INotificationSubscriptionStore and INotificationReceiverFactory keep SQL/socket APIs
out of the workflow and future UI frameworks. Cleanup precedes socket release even
after an uncertain opening. NotificationSubscriptionTests covers loss, usage, failure,
cancellation and the real loopback path with an explicit simulated store.
The B10 additional-document extension is build-verified only; its usage/deduplication/
close coverage belongs to the pending B10 testing phase.

B10 DocumentSessionRegistry owns exact-context/document catalog/decoder sessions;
DocumentViewLease transfers only one View's cancellation/release responsibility.
Eight live/retiring sessions, sixteen leases per session and two active decodes
bound resources. Last-release native drain occurs outside registration locking.
ElectronicFormNavigationService rechecks electronic-data existence before pure
URI resolution; browser lifecycle belongs to Presentation adapters, not Application.
See docs/features/document-content-assignment.md and document-content-progress.md.

SavedQueryService owns B08 saved-query validation, deadlines and safe timing logs through ISavedQueryStore. Original XML is retained; malformed envelopes cannot be saved. Explicit overwrite/delete confirmation belongs to the MVVM controller.

IFoundResultEditor is an optional port for legacy single-row remove-from-found, with confirmed receipts/deadlines through FoundSearchService. It never deletes documents or saved queries.

ISearchCriteriaEditor is the pure bounded XML editing port: read original, patch one option, remove, clear while retaining fixed restrictions. No execution or omission permission is granted by editing.

Its root metadata snapshot and SelectCategory preserve unknown attributes while
changing groupIndex only on an explicit tab action. SetSelected applies the whole
Domain dependency transition atomically. SearchResultsBrowser is the read-only
Found/saved-query navigation port: bounded pages, exact source membership and
lazy original XML; it never replaces persisted Found when reading a saved node.

CatalogBrowser orchestrates B09 ICatalogReader/ILookupReader/ICatalogSettingsStore/ICatalogShareStore,
IPinnedDocumentStore and IDocumentPeopleReader with deadlines and safe logs.
Reads never initialize preferences; grants require a captured explicit request.
DocumentReadContext carries the actual Work/Catalog/DocumentNode access scope
to preview and messages without UI or provider types. See docs/features/catalog.md.

ITypeLookupReader is the source type-chooser directory, independent of archive
filters. CatalogBrowser validates bounded pages/names, locates a related type,
and publishes child/synonym pages plus any-child existence under one deadline.
Reads never change settings or criterion XML. DocumentTypeLookupTests and
DocumentTypeLookupSqlStandTests cover source relationships and failure handling.

IPrintedFormLookupReader and IStorageLookupReader support the reopened B08 source
editors. CatalogBrowser validates bounded form/type pages and storage routes
(identity, parent chain, depth and offsets) under read deadlines. These contracts
never print, mutate Found, initialize settings or confer document write rights.
New tests belong to the complete B08 testing phase, still pending.

SearchResultsBrowser also serves nested document selection through the typed
AdHocQueryDocumentContext. Its predicates must already have passed XML review and
any required omission/unrestricted-search confirmation; reads never invoke the
Found mutation service. List, metadata and dependent media/person/link adapters
revalidate the same scope and actual operator.

SearchEntryDrafts creates the separate source FindID/open=true and literal DocBlock
entry using the pure editor port. SearchResultsBrowser.LocateQueryAsync restores
one saved name's hundred-row page by identity; providers return its offset without
transferring preceding name pages. These methods have no persistence side effects.

ISearchEmployeeReader preserves the historical employee directory independently
of B06 recipients: state <5 for inline candidates, unrestricted selected-ID name
resolution in bounded batches. CatalogBrowser adds deadline/output validation;
the external HTML chooser is a separate presentation interaction.

ISearchPersonDirectory separates recent-only PersonBlock suggestions, visible-name
resolution and explicit RememberSearchPerson. Cancel of the criterion does not
undo already committed recent history, matching source. Provider errors/deadlines
surface independently; there are no implicit writes on opening or loading names.

B11 DocumentPropertyService owns read/review/confirmed-save orchestration through
IDocumentPropertyStore. Confirmations bind to immutable input and facts; full
snapshot conflict retains the draft. Native provider preserves original independent
metadata/person writes; preflights do not promise atomic authority. Safe confirmed
step masks survive later failure. Writes never retry; partial/unknown outcomes require reconciliation.
Portable action/chooser state is implemented; View wiring and stage tests/SQL/GUI are pending.

DocumentSignatureService rechecks full scope/content/employee/financial reviews
and requires actual server add/remove receipts. SignaturePostCommitService yields
confirmed read/work receipts before subsequent cancellation; failed later steps
do not repeat the signature. MessageReady only requests an explicit recipient editor.
SimilarDocumentService builds a bounded visible lookup from a captured property
review without changing found results or merging documents. Stage wiring/coverage pending.

DocumentLinkService captures both endpoint origins/revisions and safe graph categories;
add/delete/order receipts describe actual relations after source trigger effects.
Native providers use original graph/procedure and view mutations with their own
effect boundaries. A separate current preflight is not an atomic authorization
promise; failed/lost responses require explicit reconciliation before replay.
DocumentActionHistoryService replays whole metadata/person actions and own signatures
through current rights and conditional providers. WorkHistory shares these LIFO stacks
with placement/message actions; redo updates actual signature IDs/dates. Financial or
foreign signature removal has no safe undo and clears redo. Property replay warnings
require an explicit confirmation port. Same-transaction signature snapshots prevent
history baselines from accidentally absorbing later edits; opaque bodies are reduced
to SHA-256 fingerprints in history. Exact general-link identities and both order rows
are replayed through newly authorized conditional actions (DIV-078); source propagation
and audit are never fabricated. Core history reservation excludes overlapping actions;
composition/confirmation adapters and stage runtime coverage are pending.

DocumentPropertyPersonsService bounds name/role/historical-card validity reads to a
viewport page without changing recent-use settings. ElectronicFormEditorService
separates existing-data selection, authorized server-editor handoff and explicit
persisted-data observation. ElectronicFormCreationService supplies named form types
and visible related service contracts; ambiguous contracts require explicit selection.
URI construction is an Infrastructure port. No server fields/save operation is
invented in B11; B13 owns the separately correlated new-document save/work workflow.

DocumentRightsService preserves the separate read-only sp_ПраваНаДокумент list and
its exclusions, not message-recipient/grant-editor semantics. SignaturePreferencesService
owns finite read/write access to MessageOnEndSign outside database/history transactions;
failure stops the chooser before signing, read degradation uses the documented default.
General link reviews preserve the source chronological role restriction for known
dates; field links retain their separate server contracts. B11 local acceptance is
recorded in docs/features/document-properties-validation.md.
Production web URLs remain deferred. All services use common structured logging,
cancellation and finite deadlines; no URI/page contents enter diagnostics.

B12 DocumentEditingAccessService reads current exact-origin permission, all image
signatures, later form signatures and complete document/image revisions before
an edit owner can prepare a working source or accept a new operation. It returns
no file handle and does not promise atomic server CAS; that separate B13 save
capability follows ADR 0007. DocumentEditingSessionFactory/DocumentEditingSession
prepare/recheck a clean baseline, own one bounded eight-slot operation queue and
retain source leases required by graph/undo/redo. Typed metadata actions freeze on
revocation/conflict; close drains every accepted request before lease release.
DocumentEditingOwnerRegistry shares one exact-origin/revision draft per image
across presentation hosts, bounds opening/retiring tasks and retires cancelled
unpublished preparations. Conditional close runs in that same operation queue;
stale reviews/dirty default shutdown preserve the draft. Borrowed owners cannot
dispose their underlying session. Published-owner/last-View lifetime belongs to
the future portable editor host, whose composition and scenarios remain pending.
IEditingArtifactProvider now has an isolated working-copy/inspection adapter in
Infrastructure. Native edit render/writing, shared-window composition and full
editor UI/coverage remain in the B12 assignment. No save/reset-dirty API substitutes
for the actual B13 receipt.
DocumentEditingSession.Annotations serializes lazy selected-page inspection,
current-session author lookup and captured-revision layer mutations in the same
owner queue/history. Current baseline is rechecked after dependency reads; a stale
dialog cannot overwrite another view's edit. Group labels are not authority, and
new attribution never comes from a UI-selected/substituted employee. Native tags,
DIBs, codecs and paths remain behind IEditingArtifactAnnotationReader. Typed safe
EditingAnnotationEvents use common .NET logging/compliance without annotation text.

DocumentEditingSession.Output accepts captured-revision PrepareEditingOutput in
the same queue, with a five-minute deadline including waiting. Its neutral native
preparation port returns a new owned private lease, never a path or server receipt.
Authority is checked before/after IO; current image signatures/stamps prohibit
this native rewrite seam. The owner checks expected page geometry, retains at most
eight prepared/failed-cleanup leases and invalidates evidence after graph changes,
freeze or close. Dirty and undo history remain intact. No output lease ownership
enters view broadcasts. B13 staging/recovery, full TIFF/AP/stamp fidelity, WPF
composition and complete B12 testing/GUI remain separate required work.

EditingRenditionCache is shared by sessions created through one factory. It keeps
separate bounded page/thumbnail buckets keyed by owner, graph/page/view identity
and requested dimensions. Full-page reuse is disabled by default. Optional source
seal evidence and current authority are required even for a hit; revision/freeze/
close releases owner entries. Typed EditingRenderEvents contain only safe outcomes,
dimensions and counts. Viewport scheduling and new B12 acceptance remain pending.

DocumentStampCatalogService reads image-specific chooser metadata between matching
B11 signature reviews. Disabled choices retain their required-approval explanation;
no bitmap collection, write, editor bypass or substitute actor is produced. Stamp
ACL remains advisory until the existing commit trigger rechecks it. Chooser
composition and complete B12 acceptance are tracked in the stamp assignment.

Its explicit ReadAppearanceAsync transfers only one allowed selected bitmap,
bounded to 8 MiB encoded, between fresh captured-content/definition reviews.
Managed bytes are immutable and owned by the placement caller; no native decode
or signing occurs. Oversized/missing data is a safe error. Final commit must still
verify exact selected bytes against a changed stamp definition, not just ID/length.

IStampBitmapDecoder isolates selected-image decoding from permission/placement.
Its returned straight-alpha pixels and physical DPI are technical preview data,
never a committed stamp. The process adapter shares bounded admission with editor
previews; no full-page cache is involved. BMP and a bounded PNG subset are admitted.

DocumentStampOverlayService reads existing layers for one visible page, separately
from new-stamp chooser permissions. It checks actual persisted signatures against
B11 reviews and retains saved page rotation; a separate call transfers one regular
appearance, bounded to 8 MiB. Read-only/signed images remain eligible. No global
cache, physical editing owner, mutation or implied save receipt is created. Caller
owns cancellation, result lifetime and decode; WPF composition is still pending B12.

Its ComposeAsync now brackets the entire lazy encoded-layer stream and isolated
composition with fresh page reviews. It validates same-render page/rotation metadata,
uses a separate fixed DSP artwork port, and removes base-only cache evidence even
for an empty overlay list. No per-layer full metadata reread or decoded collection.
Caller must supply the exact authorized base image frame and discard late view
generations. Actual WPF integration and whole-stage acceptance remain pending.

DocumentStampPlacementService prepares ordinary/DSP placement drafts between fresh
capability checks and isolated decoding. It retains exact encoded bytes for final
definition verification and returns no provisional DB ID or saved state. Duplicate
DSP is rejected before/after preparation. Actual placement commit and force-save
receipt remain separate workflows; caller owns cancellation and stale-preview guards.

DocumentStampCommitService now executes a captured proposal through the shared
DocumentEditingOwnerRegistry reservation. Existing owners hold the actual write
inside their typed mutation queue after checking clean state; signed images without
an owner do not require physical editing permission. Dirty drafts stay unchanged.
Fresh page review and guarded SQL produce a validated real receipt. Unknown outcomes
freeze the old owner and block repeat placement/new editing until an explicitly
reviewed fresh signature snapshot is acknowledged. Shutdown drains reservations;
no implicit retry or saved flag. B13 dirty-save, WPF wiring and new stage tests remain.

IDocumentStampHistoryRestorer now connects B11 history to that same guarded path.
Replay rereads current allowed artwork without decoding it, retains historical
Page/X/Y/Zoom/requested angle, and records the server's actual new receipt. Stamp
replay never falls through ordinary signature Add or repeats post-commit side effects.

DocumentStampPageComposer bridges B10 visible pages to fresh B12 DB layers.
DocumentContentCatalog caches only base file pixels and composes afterward under
one deadline. Its separate RenderSourceAsync/ComposePageAsync pair is for the bounded
thumbnail owner, which must never cache a composed frame using an image-only key.
Captured stored rotation and exact image revision bracket the overlay work.

EditingOutputGeometryPolicy predetermines physical output dimensions before worker
dispatch and shares them with the artifact provider's receipt check. PDF-to-TIFF
uses only Imaging.Contracts source-grid metadata and explicitly supplies cropped
pixel geometry to Domain; no codec, UI, IO or output-derived sizing enters the
policy. Existing formats retain their density/crop/rotation rules. Prepared output
still requires current authority and sealed-source checks and is not a DB save.

DocumentSavePreparation consumes one explicit picker registration or the exact
already-published shared editing draft, builds selected-page metadata and calls
the existing native output preparer. It retains
source/output ownership through sixteen bounded operations until a proven abort or
required save completion; no SQL or editing checkpoint is performed. Unknown outcomes
require the provider lifetime to remain owned until durable recovery transfer.
Shared drafts transfer a newly owned output through their existing queue. Registry
reservation prevents close/stamp during preparation; the original graph/history/dirty
stay intact. Prepared output then survives newer edits and owner close; it cannot
checkpoint those newer revisions. DraftId is private draft identity, never permission.
[Transfer assignment](../../docs/features/document-save-editing-preparation.md).

ApplyEditingOutputOptions is one revision-bound request for one draft's checked
page settings and document format. The existing access-checked single-consumer
session calls one Domain delta/history operation; stale/invalid targets cannot
produce partial settings. It neither persists a file nor applies choices to
another open document. Multi-document export/mail options remain B14/B15.

ReadEditingAnnotationGroups uses the same revision/access-checked owner queue for
an explicit full-document visibility catalog. Current draft marks replace hydrated
source labels; unhydrated and recoverable pages are metadata-only scans. Source
labels on hydrated pages are still validated, with no graph/history/pixel mutation.
Partial/faulted catalogs never become empty success; new B12 acceptance is pending.

DocumentSaveFinalization orchestrates separate original persons, parent/child
links and fax completion after verified native content. Provider ports return
canonical next revisions; the bounded caller-owned action preserves confirmed
groups in a safe partial exception. The coordinator journals that mask with an
independent deadline and retains observed evidence if persistence is uncertain.
No content replay, client transaction, WPF or automatic recovery mutation.
[B13 source assignment](../../docs/features/document-save-finalization-assignment.md).
Native composition and whole-stage SQL/fault/GUI acceptance remain pending.

DocumentSaveFollowUps consumes captured post-save options and a full verified
native completion. It updates the session template/original preferences, then
coordinates typed existing Work/message/navigation/form ports. Only explicit
forced-message user Cancel adds the document to Work; failed/unknown sends never
take that path. Simulator provenance is rejected before native effects. Owned
sequential interactions have finite deadlines, no automatic replay or file save.
Concrete ports/desktop wiring and B13 functional/GUI acceptance remain pending.
[Source assignment](../../docs/features/document-save-followups-assignment.md).

DocumentSaveCompletionContinuation defines non-executable current reviews and explicit
missing-group approvals. DocumentSaveCoordinator queues those actions separately from
read-only recovery and file dispatch, retains observed masks on late failures and never
replays optional follow-ups. Only the standalone adapter supplies this optional port;
native SQL workflow is unchanged. [Assignment](../../docs/features/document-save-completion-continuation-assignment.md).

DocumentEditingSession uses an internal source-authority strategy around its existing
page/history/annotation/render/output engine. The archive factory retains its original
full access/signature checks. DocumentAcquisitionEditingSessionFactory creates the
same engine from an actual registered fax source, without archive property/image IDs;
archive-only save/stamp contracts reject it. DocumentAcquisitionEditingOwners supplies
bounded source-GUID shared drafts/conditional close. The actual parent registry fences
new openings and joins clean acquisition closure before combined disposal; dirty refusal
retains reusable queues. Edited save transfer remains pending.
[Assignment](../../docs/features/document-save-acquisition-editing-assignment.md).
