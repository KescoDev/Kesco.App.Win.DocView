# DocView.Presentation.Core

`DocumentSave/` now composes the supported standalone SavePart workflow:
revision-bound page selection, distinct first/second results, retained remainder
decisions, explicit missing-group completion and independent lazy-copy state.
DocumentDetachedCopyViewModel borrows until the ready-window acknowledgment;
accepted copies own their lease and retry failed disposal. No WPF, native SQL or
source overwrite authority is inferred. See [A-DEV-01](../../docs/features/agent-a-b13-subset-desktop-assignment.md)
and DocumentSaveSubsetDesktopTests/DocumentSaveStandRuntimeTests.

DocumentSaveStandViewModel owns standalone desktop commands/status and conditional
close through IDocumentSaveStandInteraction, without worker/provider/WPF references.
One finite command scope disables overlapping actions; shutdown cancels/joins it,
reviews all drafts and disposes platform ownership only after approval. Refusal
restores admission. Typed stand completion never checkpoints native or acquisition
drafts. New B13 interaction/lifetime/GUI acceptance is still pending.

EditorAcquisitionSaveIntent captures SaveAll of a shared acquisition revision.
DocumentSaveViewModel requires matching original registered fax defaults, prefers
the edited source, preserves format policies and prevents picker substitution. It
never creates an archive key or checkpoints/discards the source after positive IDs.
Concrete acquisition/editor windows and whole-stage acceptance are still pending.
DocumentEditingHostService shares its bounded presentation-context consumer across
archive/acquisition view maps. DocumentEditingViewLease exposes a common DraftOwner
and optional actual ArchiveKey/Acquisition; archive-only Owner access refuses an
acquisition. Last-view and whole-host review retain dirty/refused sources. The common
DocumentEditorViewModel uses this draft for editing/rendering/annotations and exposes
CaptureAcquisitionSave without fictitious archive IDs or hidden output preparation.

DocumentSaveViewModel accepts an optional registered acquisition through its dialog
services. It cannot replace it with picker input or mix it with an archive editing
source. Fax people are applied once after template loading; transfer time is separate
from document date. One immutable submission includes fax/source identity and then
permits recovery only for uncertainty. No WPF, file IO or database access is added.

DocumentImageDeletionViewModel owns one captured image confirmation/submission and
recovery-only unknown state. It rechecks full facts before the prompt, joins commands
and actual prompt closure on shutdown, and never interprets a historical deletion
receipt as current UI state, archive-file cleanup or a save checkpoint.

DocumentSaveViewModel owns the portable AddDBDoc new-document/local-file flow:
opaque picker registration, private raw draft, current creation review/explicit
warnings, one submitted operation and recovery-only uncertainty. Input freezes
during owned commands; normalization is captured separately. It never touches
files, SQL, WPF, native dirty checkpoints or guessed server identities. Source
registration survives through actual submission, then requires fresh selection.
UI ports own finite cancellable picker/confirmation lifetime; close drains all
commands without discarding durable recovery evidence. Other save entry modes,
source-shaped WPF composition and complete B13 tests/GUI remain pending.
[Desktop assignment](../../docs/features/document-save-desktop-assignment.md).

DocumentSaveCompletionViewModel owns fresh review/explicit confirmation for missing
required groups under the original operation ID. Cancel/close await commands and
prompt teardown; recovery is read-only, and native providers offer no continuation
capability. Actual recovery-window layout and whole-stage GUI acceptance are pending.

DocumentRenditionSaveViewModel owns a captured existing-target action and current
admission/confirmation before its single submission. Partial/unknown results permit
exact recovery only. EditorArchiveSaveIntent captures stable included page IDs,
graph revision and source-space crop in graph order; creation may borrow this
instead of a local picker. Neither state resets dirty/history or silently replaces
an old remainder. Desktop and whole-stage acceptance remain pending.

DocumentMergeSelectionViewModel owns only the original removed-document,
description and exact conflict choice. Explicit Yes accepts the immutable intent;
No/Cancel/close/deadline preserve input(DIV-126). Accepted choice never means a
completed merge or full transfer preview; unavailable master remains gated before
property or transfer writes. [Assignment](../../docs/features/document-archive-mutations-assignment.md).

DocumentEditorPaneViewModel owns lazy inline entry and shared-host leave before
workspace/variant replacement. It cancels stale opening, retains a conflicted draft,
and awaits visual drain before runtime releases its VM/lease. ArchiveWorkspaceViewModel.Navigation
admits one finite review before clearing selection/media; Cancel/error/stale result
preserves the context. Provider authority remains separate. Editor-aware signing
checks the displayed scope before and after common-host preparation, including when
the inline transition guard is installed. [Assignment](../../docs/features/document-editor-wpf-assignment.md).

B12 foundations: DocumentEditingHostService owns one bounded asynchronous queue
for shared editor view attach/leave/signing/shutdown decisions. Last-view close
compares the reviewed graph revision through the Application owner; another view
keeps the shared draft. DocumentEditorViewModel contains portable page selection,
typed commands, current state/version and one observed subscription/projection
slot. Metadata indexing runs away from the UI, never eagerly creates page visuals;
non-mutating publications of the same immutable graph reuse that index. Its
Rendering partial requests only the active page through one cancellable owned slot
and the shared permission-checking queue. Current publication/revision checks reject
late pixels before delayed view projection completes; no unobserved automatic reloads.
No WPF/Dispatcher/provider code or fake save receipt; dirty signing and unavailable
B13 Save are refused. Native bounded rendition and portable active-frame state build;
draft cache/visible-thumbnail wiring, writer/WPF composition and new stage tests/GUI remain
pending in [the B12 assignment](../../docs/features/document-editing-assignment.md).

B10 stand implementation: PreviewViewModel.Content owns typed variants and window-local
viewport restoration; ViewportThumbnailViewModel loads only bounded visible pages,
with explicit small prefetch/cache and fresh authorization. WebSelectionViewModel
owns current-draft session/view lifetime and ignores superseded terminal replies.
All remain UI-framework neutral; native browser is a separate View adapter.
Main/child/nested viewer wiring and stage tests/GUI are verified on the local stand:
[B10 progress](../../docs/features/document-content-progress.md). SearchDocumentPickerSurface
refreshes intended anchor/linked target through one latest slot; revoked content
clears pixels while the grid choice stays unchanged. ContentTransitionGuard is
the portable variant save/discard/cancel seam: B10 read-only policy permits it,
B12 must supply the real edit owner and guard document navigation/close before
forced Clear. Clear remains immediate for authorization invalidation, never a save.

SharedFoldersViewModel owns lazy incoming navigation/pages/cards and rejects late
reads. SharedFolderCommandsViewModel owns one bounded mutation queue, captured
grant revisions, scoped history and uncertain-write reconciliation. Both are UI
framework independent and drained by their owning Views/workspace. SharedFolder
tests cover cancellation, receipts, revocation and duplicate task ownership.

FolderRulesViewModel owns a bounded B05.03 command queue, detached draft/scope,
preview invalidation, uncertain-write recovery and whole-action WorkHistory.
The WPF list owns and drains it; no UI framework enters its API. FolderRuleTests
and FolderRuleCoordinationTests validate task sharing and cancellation.

ArchiveWorkspaceViewModel coordinates the shared legacy Work/DocumentNode/Archive
tree and DocGrid without WPF or provider dependencies. Typed DocumentReadContext
keeps membership, archive filters and direct-link access distinct for preview and
messages. CatalogViewModel owns one bounded read/write queue, cached route
restoration, current-context refresh, exact preferences/pin CAS and captured share.
DocumentPeopleViewModel owns one detached cancellable document-person submenu.
Views own Tasks and drain controllers before shared providers are disposed.
DocumentLinkPopupViewModel owns one bounded popup read queue for source field/type
groups, stable direct leaves and presence capability. DocumentCaptionFormatter
keeps DocDisplay formatting outside providers. B09 logic is implemented; its new
tests and source-layout GUI acceptance are the current phase (docs/features/catalog.md).

FoundSearchViewModel владеет вводом ID, очередью поиска/страниц и состоянием
неопределённой записи: новые поиски разрешаются только после явной успешной
сверки. Закрытие отменяет и дренирует очередь; подтверждённый receipt сохраняется.
Проверяется FoundSearchViewModelTests без UI-framework.
XML-анализ идёт на одной наблюдаемой CPU-задаче внутри той же очереди. Контроллер
показывает исправления/рабочие/нерабочие условия и по DIV-008 требует отдельного
подтверждения пропуска (особое предупреждение для поиска без ограничений).
Правка XML/смена входа отменяет подтверждение; поздний результат анализа не
публикуется. SearchXmlExecutionTests проверяет этот контракт без WPF.
Review распределения изображений показывает транспорт/отрицание, сотрудников,
дату и назначение единым условием; неисправный подфильтр требует подтверждения
пропуска всей группы. DistributionSearchTests проверяет это через controller.

Сборка переносимых MVVM-моделей представления, команд и их сервисов на обычном net10.0.
Ни WPF, ни Avalonia не входят в контракты; UI предоставляет свой context/dispatch.
ArchiveViewModel и PreviewViewModel публикуют наблюдаемое состояние и вызывают
Application через нейтральные Domain-модели. По решению 03.10.2026 все observable
модели и их partial-файлы названы ViewModel; stateless interaction и background
coordination остаются Service/Coordinator. References/tests/docs обновлены вместе.
ArchiveShellViewModel содержит правила доступности основных команд;
AsyncUiCommand владеет задачей/ошибкой/отменой, явным CanExecuteChanged и запретом
повторного выполнения, без CommandManager/Dispatcher. PreviewViewModel.Commands
содержит toolbar commands и bound page input. FolderNameEditorViewModel и
SharedFolderMembershipViewModel связывают detached input с проверенными операциями.
[Промежуточный аудит](../../docs/audits/mvvm-intermediate.md) описывает границы.
SourceDocumentSelectionViewModel владеет read-only zero/retry/retained XML;
DocumentSelectionViews — neutral navigation ports, которые заменяет другой UI.
ArchiveInteractionService владеет подготовкой отправки (прочтение выбранных
документов и захват следующего ID), решением о переходе после отправки и выбором
сверки после истории. View владеет окнами и передаёт действия/выбор.
ArchiveInteractionTests и ArchitectureTests проверяют эти границы без WPF.

Presentation state без зависимости от WPF. ArchiveViewModel управляет деревом,
списком, карточкой, страницами и состояниями busy/error; MainWindow вызывает её
методы и наблюдает INotifyPropertyChanged. Зависит от Application и его моделей.

LatestOperation отменяет предыдущий запрос и запрещает применять устаревший
результат. У навигации и карточки отдельные слоты, по одному активному вызову.
Вызывающая сторона владеет Task и UI context; DisposeAsync отменяет загрузки и
ожидает завершения. Дерево строится итеративно, без рекурсии по вложенным папкам.

Проверки переходов, отмены и конкуренции: ArchiveTests в DocView.Tests.
Полный UI-сценарий: tools/Test-DocViewArchive.ps1.

PreviewViewModel владеет отдельным слотом загрузки страницы, текущим кадром,
индексом, поворотом и масштабом. Выбор документа сначала очищает старое изображение;
после актуальной карточки загружает preview. PreviewTests проверяет границы,
ошибки и устаревшие завершения; Test-DocViewPreview.ps1 проверяет окно.

GoToPageAsync проверяет номер с единицы и сохраняет текущий кадр при ошибочном
вводе. GoToBoundaryAsync вызывает тот же путь без обхода промежуточных страниц.
PageIndex/параметры вида публикуются до Frame, чтобы подписчик видел согласованное
состояние; этот порядок проверяет регрессионный тест PreviewTests.

FolderRenameViewModel принадлежит одному немодальному диалогу: захватывает ключ
папки, не допускает повторных записей, наблюдает отмену/завершение сохранения и
требует перечитать дерево после неопределённого результата. ArchiveViewModel
применяет подтверждённое имя без замены узла, выделения, реквизитов или preview.
Проверки: FolderRenameTests; обращения к WPF/SQL в модели нет.

Наблюдаемый сервис FolderViewModel координирует создание, переименование и удаление, фиксирует
цель и разрешает один редактор. После записи обновляет Model; при неопределённом
исходе перечитывает дерево без повторной записи. IFolderNameEditor — контракт
состояния/действий общего пассивного окна. FolderCreateViewModel хранит состояние
попытки создания и её задачу. ArchiveViewModel добавляет узел, раскрывает путь,
выделяет его и сбрасывает устаревшие список/карточку/preview. FolderCreateTests
проверяет контроллер без запуска WPF, включая потерянный ответ после commit.

IFolderOperation задаёт общий контракт завершения/отмены для редактора имени и
подтверждения удаления. FolderDeleteViewModel пишет только после ConfirmAsync;
открытие, «Нет» и «Отмена» не вызывают provider. После commit ArchiveViewModel
перечитывает рабочее пространство и выбирает фактического родителя, если выбранный
узел находился в удалённом поддереве. FolderDeleteTests проверяет этот путь,
повторные команды, закрытие и перечитывание после потерянного ответа.

FolderMoveViewModel обслуживает drag и диалог назначения через один контракт:
фиксирует источник, исключает его поддерево/других владельцев из целей, допускает
одну попытку. FolderViewModel перечитывает дерево и выбирает перемещённый узел;
при неопределённом ответе выполняется только чтение. FolderMoveTests проверяет
правила, отмену/повторы/потерянный commit и навигацию во время операции без WPF.

DocumentWorkViewModel — переносимая модель немодального окна B04.01. Захватывает код
и назначение, владеет одной задачей и дочерним FolderCreateViewModel; загружает
назначения захваченного сотрудника, очищает старый документ при новом поиске. Неопределённая
запись запрещает повтор до явного чтения. Владелец обновляет рабочий список после
закрытия окна с выполненной/неопределённой записью. DocumentWorkTests проверяет
контекст, блокировку повторов, создание назначения и асинхронное закрытие.

WorkBatchViewModel владеет событийным Channel ёмкости 1 и одним consumer на
presentation context. Load/Apply и обновление после создания папки — явные события,
без периодического таймера. Повтор во время операции наблюдает ту же задачу;
shutdown завершает producer, отменяет I/O и дожидается consumer/child editor.
WorkFolderChoice хранит tri-state и исходное состояние: mixed без действия
сохраняется. WorkBatchTests проверяет captured IDs, очередь, закрытие и потерю ответа.

WorkHistoryViewModel — общая история одного главного окна. Регистрация commit
из DocumentWorkViewModel/WorkBatchViewModel синхронна на presentation context;
undo/redo — Channel ёмкости 1, один consumer, запускаемый первым UI-событием.
Повтор разделяет задачу, неопределённый ответ блокирует replay до очистки памяти,
Dispose отменяет I/O и дожидается очереди. История живёт до закрытия главного окна,
а не до закрытия отдельного редактора. WorkHistoryTests проверяет этот контракт.

B05.02: FolderNode.CanManageWork независимо от CanCreate/CanRename/CanDelete.
DocumentWorkViewModel и WorkBatchViewModel сохраняют выбранного сотрудника;
CanManageFolders разрешает дочернее создание только владельцу. Provider повторно
проверяет назначение при каждой записи; история удерживает первоначальный контекст.
SubstitutionTests покрывает разные права, изоляцию и отзыв открытого диалога.

MessageViewModel (B06.01) — очередь чтения ёмкости 1 с единственным consumer:
активный запрос отменяется, ожидающий заменяется последним выделением. Все задачи,
включая отброшенные, завершаются; revision запрещает применение старого результата.
Скрытая панель сохраняет только контекст, навигация/множественное выделение очищают
его. ArchiveViewModel запускает сообщения и preview после проверки карточки и
дожидается обоих при shutdown. FolderNode.Caption содержит счётчик, Name остаётся
редактируемым названием. MessageTests покрывает очередь, отмену, ошибки и скрытие.

MessageReadViewModel (B06.03) владеет двумя Channel ёмкости 1: очередью записи и
последним ожидающим выделением. Автопрочтение использует одно отменяемое ожидание
реального ReadTimeout, без периодического опроса. Подтверждённые пары сразу
регистрируются в общей истории; неопределённый результат блокирует новую отметку
до явного успешного refresh. ArchiveViewModel.ReconcileReadAsync сохраняет текущий
выбор по ID, перечитывает строки/сообщения/счётчики и удаляет отозванные контексты.
Shutdown дожидается контроллера до уничтожения истории. MessageReadViewModelTests
проверяет время виртуальными часами, отмену, закрытие и сверку без WPF.

MailingListViewModel владеет менеджером и одним captured draft (create/members/
sharing/delete). Channel ёмкости 1, один consumer, повтор кнопки наблюдает ту же
задачу; закрытие дочернего окна отменяет/дожидается активного I/O, менеджер дренирует
consumer. Неопределённая запись запрещает повтор до явного refresh. Состав и
выбранные адресаты хранятся вне WPF; удаление требует explicit confirmation.

DIV-002: WorkBatchViewModel registers the committed receipt as one history action;
its former captured source-folder argument is removed. WorkHistoryViewModel still
owns the capacity-one event queue. Duplicate/no-op adds do not invalidate redo.

MessageSendViewModel captures the work owner/document selection, owns its bounded
queue and common/personal recipient draft, prevents duplicate or uncertain resends,
and feeds checked recipients to an owned list editor. ArchiveViewModel reconciles
confirmed sends and GotoNext by captured identity without stealing navigation.
MessageSendViewModelTests covers these contracts; no WPF/SQL types enter this assembly.

NotificationCoordinator implements DIV-005: one 60-second timer publishes only into
the bounded notification queue while the owning view is active/ready. Editor/busy/
inactive states cancel the read phase; resume requests full reconciliation. The
injected TimeProvider makes scheduling tests immediate. ArchiveViewModel reconciles
existing authorized reads by identity, preserving expansion, work/message paging,
selection and unchanged preview. Navigation/cancellation reject obsolete snapshots.
NotificationCoordinatorTests covers activation, concurrency, cancellation and lost access.

FoundSearchViewModel.SavedQueries shares the owned bounded search command queue for lazy names/open/save/rename/delete. Explicit overwrite/delete snapshots are invalidated by editor changes. Uncertain mutations require reconciliation; stale editor data is never silently rebased on a changed query.

SearchCriterionCatalog describes audited editor fields without UI types. FoundSearchViewModel.CriteriaEditor uses the same bounded queue as search and saved-query work, rejects obsolete positional snapshots and invalidates confirmations after edits.

DocumentTypePickerViewModel owns the source directory/related latest read slots,
direct-child default C and detached explicit choices. LookupViewModel appends
whole ID/flag triples (DIV-018/038), preserves original drafts, and resolves only
realized selected-name chunks. A rapid accept observes the owned selection task
and the View rechecks its captured identity. These contracts remain UI-neutral;
DocumentTypeLookupTests cover latest completion, deadlines, disposal and exact edits.

SearchResultsViewModel owns read-only Found/saved-query navigation, lazy query
names, explicit XML review and separate bounded metadata reads. ArchiveWorkspaceViewModel
routes Work, Catalog and Search explicitly; search rows never receive fabricated
work-placement capabilities. Refresh repeats source membership and invalidates
changed saved-query XML. Stage-level tests/GUI for this B08 reopening are pending.

The reopened source editor uses exact-XML SearchCriterionEditSession snapshots,
root groupIndex and activation-only defaults. SearchIntervalEditorState,
SearchTextEditorState, SearchIdListDraft and SearchChoiceDraft own detached child
draft semantics; their Views perform no business conversion. DIV-041/042 preserve
imported IDs and old title behavior while exposing explicit new prefix search.

SearchNumberEditorState and SearchDescriptionListDraft preserve literal input and
separate explicit list edits from merely opening a legacy condition.

PrintedFormPickerViewModel owns two bounded latest-read slots; type selection
and filter edits follow source directory scope. SearchPrintedFormListDraft removes
exact positions. StoragePickerViewModel loads direct-child pages and only the
ancestor pages required to restore a selection; the field controller resolves a
name without editing its original ID. Closing cancels/drains every owned read.

SearchEmployeeListDraft owns the ordinary AND/OR and two-sided employee values.
SearchEmployeeInputViewModel provides bounded historical hints; explicit Enter
confirms only a fully unambiguous multi-expression input (DIV-048). Neither name
resolution nor typing rewrites original tokens. External chooser intent is typed
separately, with no production browser dependency in Core.

SearchPersonEditorViewModel preserves hidden Person* attributes and the source
simple-list enablement rule. Names/hints are bounded latest reads; explicit
selection and recent-use writes run through one owned capacity-one queue.
History failures preserve the detached choice and never trigger automatic retries.

SearchLinkedDocumentDraft/ViewModel implement the one-anchor source search editor:
an authorized read-only ID context resolves its caption, without rewriting XML.
SearchDocumentPickerViewModel owns bounded result/card/acceptance reads for a
reviewed AdHocQueryDocumentContext. Acceptance rechecks the complete predicate and
current access (DIV-050); page/selection changes invalidate old receipts. Neither
workflow touches persisted Found or creates work placements. Stage tests remain pending.

SearchDocumentPickerSurface owns the lower source people/links/preview region.
Selection replacement clears stale visuals, cancels the old card lifetime and
drains its link controller before starting a new bounded read. Its PreviewViewModel
is exclusive to this surface; the imaging renderer remains composition-owned.
Its separate preview-target slot implements DIV-051: following a relation changes
preview/caption only, and a typed source-and-target scope rechecks access before
metadata/decoding. Returning to the anchor repeats the original reviewed query.

B02 workspace display and selection: WorkspaceDisplayViewModel owns bounded coalescing
saves and initialization/drain; DocumentColumnsViewModel owns detached edits.
WorkspaceSelection retains only source/order-scoped identities across bounded pages;
ArchiveWorkspaceViewModel routes captures and authoritative reconciliation. Storage
and UI remain ports/adapters. Coverage: WorkspaceDisplayTests, WorkspaceListTests.

B10 PreviewViewModel borrows a DocumentSessionRegistry and owns one independently
cancellable view lease, viewport thumbnail controller and bounded release queue.
Variant/page/zoom/rotation/normalized scroll are window-local, never shared with
another consumer. DocumentWindowViewModel owns exact-scope standalone metadata
and preview refresh. ElectronicFormViewModel serializes electronic selection
through a capacity-one event queue and borrowed IElectronicFormDisplay/dispatch
ports; no WPF/browser/SQL types enter these contracts. B10 contracts and GUI pass
on the stand; production limits are recorded in document-content-progress.md.

B11 DocumentPropertiesViewModel owns immutable input, field availability, sequential
named confirmations and single-write commands. Its portable interaction port returns
explicit cancel/edit/accept/no-number decisions. Conflict preserves input; uncertain
writes require successful explicit reload. Verified first-step metadata plus failed
persons shows partial status and quarantines whole-action history without a retry.
All commands are observed and drained
on close. SimilarDocumentsViewModel keeps a bounded visible page and explicit
keep-own/cancel/merge-to-B13 decision. DocumentPropertyPersonsViewModel coalesces
viewport reads with one active and one pending request, cancelling obsolete dates
or selections. No name query is issued merely because an invisible draft changes.

DocumentSignaturesViewModel owns dirty-save preparation, frozen employee/options,
actual receipt registration and independently observed read/work/message follow-ups.
It releases its history reservation before opening the normal message editor.
DocumentLinksViewModel owns exact selected-relation/group add/delete/order actions.
WorkHistoryViewModel.DocumentActions serializes these actions with ordinary history,
records receipts before the next await, and blocks replay after uncertain writes.
ElectronicFormEditorViewModel and ElectronicFormCreationViewModel distinguish
editor opening from actual saved data; they use configured browser ports only.
DocumentSignaturePanelViewModel creates one exact-scope owner only while expanded;
obsolete scopes cancel immediately and a bounded queue observes their drain before
replacement. SignatureEmployeeChoiceViewModel persists only the original final/annul
message option before a signature attempt. ReadOnlyPreviewSignaturePreparation
checks real B10 identity and refuses when a persistent-edit guard is configured.
DocumentRightsViewModel owns explicitly requested read-only employee pages.
SourceDocumentSelectionViewModel retains the accepted query origin for link mutation;
popup selection/neighbor helpers retain actual relation IDs and source sort/group rules.
ElectronicFormPreviewService rechecks and selects actual persisted content, never a
placeholder or a document inferred from a browser URL. All new state is framework-neutral.
WPF SQL composition and full B11 local tests/SQL/GUI are accepted; production
forms/accounting and B12 dirty/stamp editor remain separately tracked gates.

B12 DocumentEditorViewModel.Annotations owns captured-revision dialog intents,
observed inspection/create/style/move/remove/output commands and independent
selection/ordinal group filters. Uninspected does not mean empty; hidden/removed
layers cannot enable a style command. It calls only the common Application owner,
never native codecs or author SQL. These are portable command/state foundations;
full native layer rendering, WPF composition and complete B12 tests/GUI are pending.

DocumentEditorViewModel.Thumbnails owns one cancellable viewport slot and at most
32 EditingPageThumbnail rows (240x320 each). Stable page IDs and captured graph/view
generations reject late pixels against the owner's current publication. Requests
are sequential through Application, with a cumulative 30-second deadline; no
extra pixel cache, timer polling, prefetch or eager all-page renders. Excluded pages
remain metadata-only. Close drains owned work. DIV-098 defines preview parity;
WPF viewport wiring and new whole-stage tests/GUI remain pending.

DocumentStampChoiceViewModel is the portable stamp chooser state. Explicit activation
loads metadata; only the current allowed selection decodes an appearance. Disabled
rows preserve required approvals. Superseded/source-invalidated/closed requests
cannot publish late pixels. Owned commands accept a placement draft or cancel;
neither writes a signature or confirms a save. Accepted draft ownership survives
chooser disposal. WPF layout and stage acceptance remain pending.

ViewportThumbnailViewModel caches only source-file pixels. Every visible cache
hit passes through the configured Application overlay composer; prefetch does not
load DB artwork. One 30-second cancellation budget covers each page's complete load.

DocumentStampPlacementViewModel borrows one prepared bitmap and same-render source
geometry. Pointer movement produces only an affine overlay transform; it never
decodes, writes or copies the page. Capture transfers one proposal, invalidation
releases borrowed state. The initial complete-page path requires stored rotation
to match the displayed rotation; dirty-save/commit reservation and WPF wiring are
separate unfinished work. Shared coordinate math lives in Imaging.Contracts.

DocumentStampWorkflowViewModel owns one captured clean-image action across current
review, ordinary chooser/DSP preparation, pointer interaction and reserved commit.
Only final writing holds a shared history lease; confirmed receipts enter history
(DIV-100) before refresh callbacks. Dirty refusal never resets a draft. Unknown
outcome marks history uncertain, and late cancellation never hides a confirmed write.
Parent invalidation/async disposal drain prompts and release the captured frame.
WPF interaction adapters and whole-stage acceptance remain pending.

EditorPageSelectionViewModel borrows the current authorized editor frame and
captures page/revision/transform once per fragment selection. Viewport adapters
pass displayed native coordinates; portable inverse mapping and explicit raster
edge snapping (DIV-106) produce source bounds. No bitmap copy, timer, IO or edit
runs on pointer movement. Completed selection produces a captured EditorCropIntent;
CropCommand and the Application single-writer queue reject stale revision (DIV-105).
Esc/unexpected capture loss, frame/page/authority changes and disposal clear the
owned listener/capture. Native fractions survive for PDF. WPF layout and new stage
acceptance remain pending; see the editor selection assignment.

EditorAnnotationInteractionViewModel borrows that same authorized frame and
loaded annotation snapshot. It caches only visible sorted hit metadata, selects
frontmost rectangles, maps source edges to displayed cursors and previews one
bounded move/resize outline. Mouse movement creates no dirty/undo/pixel work;
End exposes one captured EditorAnnotationMove for observed command dispatch.
PDF fractions, legacy grid tolerance/minimum size, raster absolute-anchor
rounding and original author/style are explicit. Stale frame/selection/filter,
Esc/capture loss and disposal release the capture/listener (DIV-108). WPF wiring
and new whole-stage acceptance remain pending; see the annotation interaction
assignment.
The editor's OutputFormatNotice comes from its detached graph metadata index,
explaining explicit PDF-to-TIFF rasterization without scanning pages on pointer or
thumbnail updates. It grants no save permission and keeps source/draft identities
unchanged. WPF format-choice wiring follows the B12 logic phase; see
[conversion assignment](../../docs/features/document-pdf-tiff-assignment.md).
DocumentEditorViewModel.Output owns the observed PrepareOutputCommand and only
borrowed opaque preparation metadata. Current publication rejects stale evidence
before delayed view projection; the Application session owns native files/cleanup.
Preparation never resets dirty or represents archive persistence. WPF wiring and
new multi-view/native/GUI acceptance follow the remaining B12 logic/visual.

EditorAnnotationDialogViewModel owns a detached bounded marker/frame/text/note
draft for both TIFF and PDF. It borrows one current hydrated editor scope and
detaches on Cancel/accept/invalidation/disposal. Legacy colour/font/thickness
defaults use the source grid; unmodified original style stays exact. TryAccept
transfers one complete revision-bound intent for the parent's observed Add/Edit
command; it neither mutates the graph per keystroke nor waits for a text timer.
Application remains responsible for authenticated author/current permission;
native adapters prove output encoding/font capability. WPF and new acceptance
follow all B12 logic; see [dialog assignment](../../docs/features/document-annotation-dialogs-assignment.md).

EditorViewportLoadCoordinator borrows one editor and serializes lazy selected-page
annotation inspection, active-frame and realized-thumbnail demand. A capacity-one
event queue coalesces resize/scroll/state changes; stale work is cancelled and
every task is drained before editor disposal. Same-page scrolling reuses the
current bounded frame while requesting at most 32 new rows; errors wait for
explicit refresh/input change. Exact publication/filter keys and actual command
completion notifications prevent stale pixels, retry loops or disabled peer
commands. This is viewport scheduling, not full-page caching or new parity
evidence; see [assignment](../../docs/features/document-editor-viewport-assignment.md).

DocumentEditorViewModel.Navigation uses the current included-page index for
First/Previous/Next/Last and bounded one-based input. Binary lookup skips excluded
restore rows without scanning the entire page graph; selection is view-local and
never changes dirty/history/source identities. Commands share normal logging and
observed lifetime; passive viewport loads remain navigable and accepted physical
actions cannot retarget selection. [Assignment](../../docs/features/document-editor-navigation-assignment.md).

EditorDisplayGeometry supplies portable legacy fit/percentage/physical layout,
independent XY pointer mapping and bounded renderer demand. Physical sizing uses
explicit source/current-monitor density, not logical UI DPI. DocumentEditorViewModel.Display
remembers only visited current-graph page metadata, restores zoom/scroll and
calculates centre zoom without dirty/history or a pixel cache. Scale is bounded
1–10000% (DIV-115); high zoom does not promise unlimited native rendition detail.
Views supply measured metrics/offsets and own their platform rendering adapter.
[Assignment](../../docs/features/document-editor-display-assignment.md).

DocumentEditorViewModel.OutputOptions captures selected/all included IDs and
revision before the Apply dialog. Confirmation changes only checked options on
that intent and uses the common observed command; immediate owner publication
rejects stale actions. Format and page policies are one undo operation, not save
or cross-document export. [Assignment](../../docs/features/document-editor-output-options-assignment.md).

EditorAnnotationGroupsViewModel owns detached visibility choices, an authenticated
author lookup and an explicit full-document metadata catalog. Only complete ordinal
labels are selectable; stale publication/page clears rows and prevents confirmation.
No pixels/history/output policies change. The WPF owner drains cancellation before
applying the original revision-bound filter. Native/GUI acceptance remains pending.
[Assignment](../../docs/features/document-editor-wpf-assignment.md#group-visibility-adapter).

DocumentStampEntryViewModel captures the readonly origin/image/page/frame and owns
one finite Stamp/DSP workflow plus an extra content-registry lease. Navigation and
frame replacement cancel without retargeting; actual receipt/history precede refresh.
Platform interactions own finite chooser/pointer visuals, while Application owns
final authority/reservation/write. Dirty save remains B13; new acceptance is pending.
[Stamp assignment](../../docs/features/document-stamps-assignment.md).

DocumentSaveViewModel owns new-document initialization, requisites review and
archive-options state, with exact warning acceptance and fresh type/facts checks.
Raw strings remain detached from normalization. Original settings/template/Similar
services belong to native composition; explicit stand type/options fixtures never
call those native adapters. Protection may change on the second page without
reapplying type defaults. Save/recovery and close own finite observed commands;
concrete desktop and whole-stage acceptance remain pending.
[Desktop assignment](../../docs/features/document-save-desktop-assignment.md).
