# DocView.Domain

DocumentPrintedFormReplacementRules/Receipt describe replacement of all prior
renditions of one form with one new image, retaining full before/after facts.
Unlike an ordinary deletion, this can replace the sole printed content. All old
image signatures deny replacement; main/audit remain provider-owned. Historical
proof never grants cleanup, undo, current permission or native atomicity.

FaxAcquisitionContext binds native fax identity/direction/current actor separately
from archived document contexts. A provider must recheck these facts; this context
grants no document read, physical source ownership or save permission.

DocumentArchiveMutations includes exact image-deletion capture/historical receipts,
full revision comparison and source main/signature/last-content guards. These are
neither current mutation authority nor physical deletion/undo contracts. Provider
main/audit changes are checked separately from unchanged business metadata.

DocumentSaveDefaults describes the original template fields and save-choice dependencies.
It applies no document-name/number/protection defaults implicitly and distinguishes
the optional message preference from route-forced notification; no SQL/UI dependency.

DocumentSave models explicit target modes, inspected PDF/TIFF artifact evidence,
positive actual identities, required completion and truthful uncertain outcomes.
Simulator provenance is distinct from native archive authority. Its invariants
contain no filesystem/DB/logging/UI dependency; Application owns phase orchestration.
SimulatorDocumentContext captures the durable private catalog GUID and synthetic
actor. Coincident integer IDs cannot authorize native provider access; adapters
recheck this namespace independently on every operation.
[B13 assignment/status](../../docs/features/document-save-progress.md).

DocumentMergeRules preserves original signed/EForm survivor preference, explicit
removed-document and description choices, source conflicts and immediate image
deletion guards. Its plan is a detached input intent, never permission, complete
transfer inventory or a persisted merge/delete receipt. Current original server
history/master contracts remain Application/provider responsibilities.
[Mutation assignment](../../docs/features/document-archive-mutations-assignment.md).

DocumentCreationRules reviews a new object without an invented property snapshot:
it retains original input, returns a separate trimmed candidate and explicit
missing/future-date, name/number/person/country decisions. Current facts and local
business day are supplied by Application. Any visible selected person retains
the original any-match meaning; no query, authority, template overwrite or server
timestamp/normalization enters Domain. Full B13 test/visual acceptance is pending.

B10 stand verified: DocumentContentKey/Variant/Snapshot preserve image versus electronic
data identity, source ordering, paper-original/printed/main meaning and retained
selection/fallback independently of DB/UI/files. Tests, supervised GUI and native
measurements: [B10 progress](../../docs/features/document-content-progress.md).

SharedFolderKey/SharedDocumentContext keep incoming folder authority separate from
normal Work and substitution. SharedFolderGrant carries captured audit CAS;
access 0/1 never implies global document rights. SharedFolderTests covers these
DB/UI-neutral contracts; [B05.04](../../docs/features/shared-folders.md).

FolderRuleDefinition/Snapshot and FolderRuleMatcher describe B05.03 typed conditions,
independent message predicates, effective signers and directed relation sets.
No SQL, permissions transport or UI enters these contracts. FolderRuleTests covers
invariants; [workflow](../../docs/features/folder-rules.md) records manual/automatic differences.

ImageRangeCriterion/ImageFormatCriterion capture recorded image measurements and
stored-format selection. Their predicates share one image with positive storage
conditions. Only TIF/PDF may be persisted; local other-format conversion belongs to
the future write workflow, not this metadata search.

ImageStorageCriterion distinguishes positive inclusive-subtree selection from
document-wide exclusion, which still requires an image. Zero means any assigned
storage; missing subtree roots match nothing under DIV-022. No file paths enter Domain.

IncomingFaxCriterion restores Image.Получено (DIV-021): a linked incoming fax,
regardless of transmission status. It is separate from outgoing distribution.

DocumentContentCriterion expresses electronic-form/image record existence independently
of local files, main-image pointers and completion status. DocumentContentSearchTests
covers both polarities, legacy XML aliases and retained integrity diagnostics.

PrintedFormCriterion captures exact semicolon-separated catalog names and presence/
absence quantification. DIV-020 applies AND/OR to each name's absence; an empty list
means any printed form. Original text survives. PrintedFormSearchTests covers truth
tables, empty-name distinctions, input bounds and XML review without UI or SQL.

DocumentTypeCriterion captures immutable type/flag selections for DIV-018, removing
only exact duplicates. DocumentTypeSearchTests guards order-independent preservation
of broader selectors. Providers resolve S/C at execution; DIV-019 makes missing
types contribute no matches. XML mode does not turn legacy type-list union into AND.

DocumentDescriptionCriterion preserves the legacy comma-separated list and AND/OR
substring contract. Original whitespace/punctuation survives; empty entries are
invalid. DescriptionSearchTests covers bounds and XML review. Alphabet equivalence
is deliberately restricted to title/number and does not apply to descriptions.

FreeSearchCriterion owns original input and bounded lexical spans (DIV-016).
FreeSearchDate recognizes the two explicit calendar formats from DIV-017; catalog
interpretation belongs to providers. FreeSearchInputTests/FreeSearchExecutionTests
cover literal tokens, complexity limits and culture-independent date validation.

FoundSearchMode defines replace/intersect/add semantics. FoundIdSearch captures
validated explicit IDs; FoundSearchReceipt and FoundDocumentPage describe committed
counts and bounded results. These contracts contain no XML, SQL, UI or employee-login
configuration; the provider determines current-principal authorization.
FoundCriteriaSearch captures a bounded AND query of immutable DocumentIdsCriterion
and DocumentDateCriterion predicates. Empty queries require explicit acknowledgement;
date upper bounds are exclusive calendar days, missing dates are distinct predicates.
SearchXmlExecutionTests covers query capture, bounds and set/predicate semantics.
DocumentWorkCriterion preserves an explicit employee or dynamically resolves the
executing operator through the provider, per DIV-009; it does not grant permissions.
ImageDistributionCriterion captures channels, employees, date bounds and destination
as one immutable predicate. All employees must match within one image/channel;
negation complements the entire predicate. DistributionSearchTests covers DIV-010.
DocumentTextCriterion captures title/number literals and position/missing-number rules.
DocumentSearchEquivalence implements the approved search-copy alphabet substitutions
for neutral adapters; SQL uses its existing function. DocumentTextSearchTests and
its SQL contract tests verify equivalence without changing original input.

Business concepts for the first read workflow: employee/folder identities,
navigation hierarchy, list rows, metadata cards and bounded page requests.
WorkspaceRules validates ownership, parents and cycles without reordering or
silently hiding folders. No project/package dependencies; Application uses these
models. UI, drivers and integration APIs remain outside this layer.

Rule and boundary tests live in tests/DocView.Tests/ArchiveTests.cs. These models
do not yet define document editing, lifecycle transitions or image ownership.

FolderName preserves legacy normalization: rename truncates to 50 characters,
creation rejects oversize names without silently truncating them.
ArchiveEmployee.CanManageFolders is a presentation capability, not an authorization
grant; the write provider rechecks the authenticated owner. FolderRenameTests and FolderCreateTests cover these rules.

FolderMove/FolderMoveKind preserve ordinary drop (Into) and Ctrl-drop (Before)
intent and reject source roots, self-targets, cross-owner moves and Before-root.
Actual ancestry/authorization remains a transactional provider responsibility.
FolderMoveTests covers the independent rules without SQL or WPF.

WorkPlacement, DocumentWorkState и WorkPlacementReceipt описывают принадлежность
архивного документа рабочей папке и подтверждённый результат добавления.
Отсутствие рабочих записей не означает отсутствие документа. Root — отдельное
назначение с null FolderId. Контракты использует B04.01 через Application.

WorkBatchSnapshot/Request/Receipt и WorkFolderChange задают явное намерение группы:
сохранить неуказанные папки, добавить/удалить указанную принадлежность либо завершить
всю собственную работу. Согласие на прочтение сообщений отделено от удаления memberships.

DocumentMessage/MessagePage описывают доступные сообщения без команд записи.
FolderCounter считает непосредственные memberships, а не сумму потомков.
WorkspaceRules проверяет принадлежность, уникальность и границы счётчиков;
MessageTests покрывает недопустимые данные до создания дерева.

MessageReadReceipt хранит сотрудника, документ, исходный диапазон основных сообщений
и направление подтверждённой отметки. MessageReadOptions задаёт задержку
автопрочтения; неположительное значение отключает его. Это данные B06.03,
без таймеров, SQL и ресурсов; история и применение принадлежат Application.

MailingListModels и EmployeeSearch задают имена/участников списков рассылки и
нормализацию legacy-поиска сотрудников. Имя не Trim-ится; ID устраняют дубликаты.
SelectionPage ограничивает выдачу справочника и списков. MailingListTests покрывает
валидацию и замену похожих кириллических букв, без UI/SQL.

WorkBatchReceipt carries actual membership transitions captured under the mutation
lock/transaction. WorkHistory replays one complete action through ReplayBatchAsync,
including every removal; no-op commands are excluded. See approved DIV-002 in
[the divergence register](../../docs/legacy-divergences.md).

MessageSendPlan captures a nonempty immutable message sequence before any I/O.
It preserves personal-before-common ordering and rejects empty/whitespace-only
attempts (approved DIV-001). MessageSendTests covers normalization and bounds.

DocumentCompletionCriterion describes completed/incomplete search membership;
DocumentCompletionSnapshot evaluates neutral form/signature facts for simulation
and rule tests. Employee AND quantifies the whole condition (DIV-015). Incomplete
remains an independent legacy predicate; corrupt data can satisfy both searches,
with DIV-013/014 diagnostics. These models do not define or persist a new document
status and do not load production images or signature contents into Presentation.

B08's additional search contracts are MessageSearchCriterion (same-message
participants/date/text/read state, DIV-024), ImageActorCriterion/ImageDateCriterion
(same-image audit metadata), form/accounting/financial predicates and document
relations/linked-type predicates (DIV-025). These capture immutable bounded input;
they do not grant permissions, execute SQL or access WPF. Financial options stay
independent existential predicates; a type and a date may match different operations.
New coverage is pending the B08 stage's testing phase, not claimed by compilation.

SignatureSearchCriterion separates signature kind/scope, actual versus represented
authors, stamp IDs, list quantification and the main-image prerequisite. Completion/
annulment groups match one signature row; ordinary employee AND may match different
rows. This search contract preserves legacy negative rules rather than redefining
document status. Signature bodies and native resources never enter this model.

PersonSearchCriterion separates simple linked-person identities from immutable
PersonAttributeFilters. Advanced predicates refer to one person and carry explicit
theme/project selectors; their catalog expansion and permissions belong to providers.

SavedSearchQuery defines bounded original query snapshots and provider-neutral lifecycle outcomes. Source/conflict snapshots prevent silent overwrites (DIV-028); names/XML remain unchanged.

CatalogModels contains B09 typed path/grouping/preferences, paged navigation, lookup and grant contracts. Organization/person/operator identities remain distinct; see docs/features/catalog.md.

CatalogRoute models actual grouped/type ancestor paths with a bounded, unique
ancestry. DocumentReadContext distinguishes Work membership, captured catalog
filters and direct DocumentNode relations without infrastructure or UI dependencies.
PinnedDocumentSettings retains exact legacy CSV for compare-and-swap, accepts
legacy integer formatting on read and diagnoses malformed tokens without hiding
valid identities (DIV-037). Malformed originals cannot be edited implicitly;
changed values use the existing bounded positive-identity ASCII format.
DocumentLinkTree describes one finite direct-relation level, field/type groups
and stable link identities. DocumentCaptionData carries raw metadata; formatting
belongs to Presentation.Core rather than Domain or provider SQL.

DocumentTypeLookupSection and DocumentTypeLookupChoice carry source directory
sections and explicit detached S/C intent. They neither resolve catalogs nor
authorize documents; Application/providers own those operations.

B11 DocumentPropertyRules reviews detached values with explicit type/person/country
facts and a captured local date. Full snapshots retain raw nullable SQL date,
creator/editor audit, person row revisions and all signature revisions for CAS.
Readonly values and derived/signature-protected people survive editing; no-number
is presentation intent, not a new database column. B11 local tests/SQL/finite GUI
are accepted; production integration gates remain in the B11 validation report.

DocumentSignatures retains real/audit signature rows, original kind values and
typed image/form scope. Full review tokens remain opaque and must never be logged.
SimilarDocuments defines visible bounded match pages and source mode choices;
its subset/superset matching is intentionally different from strict person-set equality.

DocumentLinks retains captured endpoints, direction, field/type group and exact
persisted relation revisions. Popup deletion excludes field links; group-aware order
exchange and self-link rejection are explicit rules. Graph/visibility checks remain
behind Application ports and never expose hidden intermediate document identities.

B12 foundation: PageEditingGeometry retains source pixel/PDF-point coordinates,
independent density axes (including explicit unknown density) and exactly invertible
physical transforms. DocumentEditingState
owns only page metadata and bounded whole-action deltas for rotate/flip/crop,
soft-delete/restore/shift/insert and format/color intent. Bitmap/file leases are
Application/Infrastructure responsibilities, including references kept by redo.
This graph has no native writer, save receipt or WPF lifetime; stage tests and
full editor integration follow completion of B12 logic/visual per the assignment.
EditingAnnotations extends this same history with stable layer identities, complete
style/text/bounds deltas and explicit annotation/stamp output intent. Lazy source
hydration is separate from page deltas and never becomes dirty or disappears on
an earlier page undo. Window-local visibility cannot remove persisted layers.
Opaque resources stay in Application-owned artifacts; reachable identities/text
are reserved across both history branches so later replay stays bounded. Native
author/codec/output capabilities remain separate from Domain rules.
EditingAnnotationOrder retains legacy stable signed-index layering. An add with
no index captures its next label once (including soft-removed layers), caps the
final stable bucket without overflow and retains it through undo/redo. Existing
labels are never renumbered. Portable visible projections use that same order;
native rendition/output tests remain in the whole-stage B12 acceptance phase.

DocumentStampDefinition describes an image-specific chooser option, including a
captured CanPlace decision and private approval explanation. It owns no bitmap,
file or SQL state; Application rechecks the review and the server owns final rights.

EditingOutputGeometry keeps PDF-to-TIFF rasterization opt-in: callers must supply
predetermined cropped pixel geometry/density before user rotation. Domain validates
that input and transforms it once, without selecting DPI or referencing imaging.
Default calls still reject implicit rasterization; Application owns the current
explicit legacy-grid policy and independently validates native receipts.

EditingOutputOptions represents explicitly checked page output choices plus the
document format. DocumentEditingState.ApplyOutputOptions validates the complete
target batch and records one combined delta in shared undo/redo, leaving null
fields unchanged. It performs no encoding/save/signature operation and never
silently skips an explicit colour choice because the source is grayscale (DIV-116).
