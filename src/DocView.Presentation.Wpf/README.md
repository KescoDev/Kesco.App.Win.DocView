# DocView.Presentation.Wpf

`DocumentSave/` supplies standalone subset page selection, source-layout remainder
decisions/fresh original review and independently owned readonly copy preview.
The desktop composes the existing Application preparation, save, retained-remainder
and explicit completion engines, with PID-scoped finite GUI validation under
`tools/validation/subset-desktop/`. Windows are modeless owned requests; closing
joins commands/worker leases. Copy pages load only on demand and survive original
editor closure. Native/local overwrite and whole B13 remain gated; see
[A-DEV-01 assignment](../../docs/features/agent-a-b13-subset-desktop-assignment.md).

`--demo-save`/`--demo-save-unc` open a separate standalone B13 desktop before native
database composition. DocumentSaveStandWindow binds portable state; its desktop
adapter owns the actual simulator runtime/editor and modeless reviews. DocumentSaveWindow
reproduces the source two-step AddDB layout using bounded virtualized stand directories;
native follow-ups are disabled. Picker and warning adapters own finite cancellation
and actual child close. Source/partial/unknown operations remain Application-owned.
This initial local/edited-fax composition still needs whole-stage runtime/GUI validation;
it does not enable native save, other B13 dialogs or full-page cache.

`DocumentSave/` supplies the Dispatcher continuation adapter and owned existing
message-composer handoff. Only a confirmed send completes it; explicit user close,
failed send and owner/deadline cancellation remain distinct. Root save wiring and
whole B13 visual/runtime acceptance are pending; it does not enable native save.

Views build C# visual trees and bind portable MVVM state/commands from
Presentation.Core. ArchiveShellViewModel owns command policy; menus, toolbar and
keys share commands. FolderNameEditorViewModel and SharedFolderMembershipViewModel
own detached input, validation and confirmed action. DocumentContentSurface binds
PreviewViewModel commands/page input and only converts frames/owns native browser
visuals. SourceSearchWorkflow is a window adapter for the portable read-only
selection/retry workflow, with OwnedWindowRequest closing cancelled navigation.
Audit and validation: [MVVM](../../docs/audits/mvvm-intermediate.md).

`DocumentEditor/` contains the B12 programmatic surface, recycled thumbnail lane,
bounded frame copies and fragment/annotation input adapters. Style, Apply and dirty
prompts are modeless owned requests with actual closure and finite cancellation;
Application alone commits captured revision-bound intents. The shared runtime's
lazy UI-context host now opens independent application-owned editors from main
and standalone readonly surfaces; shutdown reviews drafts before root teardown,
and existing notification queues revalidate their captured scopes. Final embedded
composition, remaining visual groups and new stage acceptance are pending. See the
[visual assignment](../../docs/features/document-editor-wpf-assignment.md).

The editor's standard Windows import picker has process/thread/owner-scoped
event cancellation and is separate from file processing. Runtime supplies an
`IEditingImportRegistration`; unused one-shot choices are disposed after the
observed Core import command. Page/row menus capture their displayed revision,
selection and annotation identity. Native shell faults still require the final
independent GUI supervisor; new import/menu tests have not yet been written.

SharedFolderAccessWindow preserves the immediate owner employee/right list and
full checkbox. SharedFolderMembershipWindow provides rechecked recipient properties
or one-folder FullAccess mutations. C#-only Views own/drain lookup/confirmation
children and call portable controllers. Test-DocViewSharedFolders validates scoped
actions/history, persisted checkbox writes and actual owned-process shutdown.

FolderRulesWindow owns the modeless B05.03 editor/apply children and controller
lifetime. Settings/tree entry captures authorized folder/owner; lists and scope paths
are virtualized, layout is C# only. Test-DocViewFolderRules checks the complete
workflow and actual owned shutdown under a finite supervisor. See
[folder rules](../../docs/features/folder-rules.md) for visual differences and limits.

SourceSearchEditorFactory maps all eighteen audited legacy editor families to their
owned source-shaped Views and detached XML patches. Web employee/person selectors
remain optional, explicitly deferred adapters; their absence reports unavailable
actions while local historical/recent hints keep working.

The source search entry is now wired from Main through SourceSearchWorkflow.
F3 opens its general draft; FindID opens the source code child once. Found rows
remain in the main grid. Saved tree actions edit with Clear/Save, rename through
SearchQueryNameWindow or explicitly confirm delete. SearchDocumentPickerWindow
owns a scoped read-only chooser/surface, preserving the query on zero/retry.
Production selector URLs remain deferred; their adapters and separate B10 document
windows are implemented, with remaining acceptance in the B10 progress document.
SourceSearchWindow consumes the requested child-editor flag once, owns child windows,
and drains its controller before reporting Closed. Checkbox/radio state events support
mouse, keyboard and UI Automation consistently. Tab changes let the UIA selection
callback finish before publishing asynchronous busy state.

Test-DocViewSourceSearch covers the main Found modes, SaveAs/tree selection, nested
read-only document choice and owner shutdown. Test-DocViewTypeLookup starts from
the source condition checkbox and summary, then checks detached type selection.
Test-DocViewSourceEditors covers the other source editor families. Current evidence
and gaps are recorded in docs/features/search-validation.md. Current visual review
uses the user's approximate 80% target; no numerical similarity is measured.
MainWindow starts maximized with 25/75 proportional navigation/document columns
and a movable splitter (DIV-052). Test-DocViewCatalog verifies these proportions
at restored and maximized sizes. Exact legacy screenshots remain B19 evidence.
CommandIcons supplies the original icon artwork as standalone PNG WPF Resources,
using fixed pack URIs, frozen sources and independent Image visuals.
Toolbar/menu/preview captions, tooltips, AutomationIds and accessible names remain
available. No legacy resource containers, assemblies or extraction tooling are used.
Implementation/GUI evidence: [WPF command images](../../docs/wpf-command-images.md).
Workspace profiles, global sorting, InfoGrid placement and cross-page selection
are validated on the local B02 stand; coverage and production limits are in
[Workspace assignment](../../docs/features/workspace-list-assignment.md).
FoundSearchWindow is an unused earlier prototype, not the Main entry.

The .NET 10 Windows entry point is `Program.Main`; it owns `MainWindow` and the
WPF application lifetime. UI is constructed in C#, with no XAML or WinForms.
MainWindow has the shared Work/pinned/Archive tree above InfoGrid and DocGrid on
the left, with a common document surface on the right. MainWindow.Layout uses
source menu order and three InfoGrid placements; DocControl sections and actual
runtime screenshot comparison remain open, so visual acceptance is not claimed.
It supports refresh (F5), cancellation (Esc), page
navigation, preview rotation/zoom, busy/error states and asynchronous close. SQL
mode composes the isolated PDF/TIFF worker. FolderNameWindow is an owned modeless
view for own-folder create/rename; FolderViewModel in Presentation.Core owns the
workflow and applies results to the model. MainWindow drains the controller on close.
The tree context menu opens it. FolderCreateTests/FolderRenameTests and
tools/Test-DocViewFolderCreate.ps1 / Test-DocViewFolderRename.ps1 validate these workflows.
Selection arms the separate B06.03 auto-read workflow when its delay is positive.

FolderDeleteWindow is the passive, owned modeless confirmation view for deleting
an own-folder subtree. It displays the captured target and Yes/No/Cancel (default
No); FolderDeleteViewModel owns the write and FolderViewModel reconciles the
tree. Closing drains the operation asynchronously. FolderDeleteTests and scoped
UIA in tools/Test-DocViewFolderDelete.ps1 validate the workflow and owner lifetime.

FolderMoveWindow provides a virtualized destination list and Into/Before choices
through FolderMoveViewModel. MainWindow retains ordinary/Ctrl drag; it resolves
the nearest nested item and starts asynchronous DB work only after the native
gesture completes. Foreign drag data is rejected. The destination dialog uses
the same controller and remains modeless; close cancels/drains the owned write.
Test-DocViewFolderMove.ps1 verifies semantic UI, with -NativeDrag for real mouse/CTRL.

Preview supports a validated one-based page number and direct first/last navigation
without generating controls or decoding frames for intermediate pages. Enter and
the Go button call the same Presentation.Core action. The stress UI scenario uses
the real SQL catalog with a compressed 116.7 MB, 200-page TIFF.

MainWindow invokes ArchiveViewModel in Presentation.Core, which calls Application.
Only Program composes SQL/simulation/logging implementations. The default is SQL
with Windows authentication; `--demo` explicitly selects synthetic in-memory data.
No automatic fallback hides database errors. Other product layers cannot depend
on WPF. MainWindow owns the model and drains logging on asynchronous shutdown.

UI checks: tools/Test-DocViewArchive.ps1, then -SqlStand; tools/Test-DocViewPreview.ps1.
Presentation/application
tests run without WPF in DocView.Tests. See docs/features/workspace-browser.md
for legacy references, documented differences and unverified parity.

DocumentWorkWindow — пассивное C# окно точечного поиска по коду, чтения доступных
расположений и добавления документа, ещё не находящегося в работе. MainWindow
предоставляет отдельную строку команд «Документ по коду…» / «Расположения документа…».
MVVM-контроллер создаётся composition root; View не обращается к provider.
Дочернее создание папки использует FolderNameWindow. Закрытие отменяет/дожидается
задач до освобождения окон. UIA: tools/Test-DocViewDocumentWork.ps1.

WorkBatchWindow — пакетный редактор расположений или подтверждение end-work.
Главная таблица допускает Ctrl/Shift multiple selection текущей страницы;
preview отображается только для одиночного выбора. Кнопки EditWork/EndWork
передают копию ID queued MVVM controller. Tri-state Checkbox сохраняет смешанные
принадлежности; ReadMessages использует TwoWay binding, включая UIA Toggle.
tools/Test-DocViewWorkBatch.ps1 проверяет полный путь и закрытие дочерних окон.

Главное окно предоставляет UndoWork/RedoWork/ClearHistory, Ctrl+Z/Ctrl+Y и
контекстные меню нескольких действий. Текстовые поля сохраняют обычный undo ввода.
Запись выполняет WorkHistoryViewModel, окно обновляет текущую навигацию и отдельный
HistoryStatus; на время replay отключает конфликтующие редакторы/refresh.
Shutdown сначала дожидается дочерних редакторов, затем общей очереди истории.
Test-DocViewWorkHistory.ps1 проверяет отмену всей группы и восстановление всех расположений.

B05.02: команды рабочих документов используют сотрудника выбранной ветки.
У замещаемого доступны расположения/end-work, а управление деревом и создание
папки в дочернем диалоге отключены. --demo-substitution явно включает два
синтетических контекста. Test-DocViewSubstitution.ps1 проверяет UIA, исходную
папку при undo и сохранение собственных записей. Общие папки имеют отдельный
B05.04 shared context; [контракт](../../docs/features/shared-folders.md).

MessagePane — пассивная C# InfoGrid-панель в одном из трёх исходных размещений:
виртуализированные sender/time/recipients/body, выделение и копирование read-only текста,
страницы по 100 сообщений. Кнопка «Сообщения» скрывает/показывает панель через
MessageViewModel. MainWindow отсоединяет подписки после дренирования модели.
Дерево показывает собственные счётчики папок и выделяет непрочитанное жирным.
Test-DocViewMessages.ps1 — прежняя functional evidence; его повтор требует
адаптации supervision/layout. Placements реализованы, сохранение размеров — B02.02.

B06.03: Archive.MarkRead переключает прочтение выделенных документов; Space в
таблице только читает. Archive.ReadStatus показывает результат, включая частичный.
MainWindow делегирует команду MessageReadViewModel, при записи отключает
конфликтующие редакторы/history и восстанавливает UI-выбор после сверки модели.
SQL использует сохранённый delay/default 5000 мс. --demo оставляет auto выключенным,
--demo-auto-read явно включает пять секунд для GUI-теста. Закрытие сначала
дожидается очереди отметок, затем истории. Test-DocViewMessageRead.ps1 проверяет
ручную/автоматическую отметку и Space через -NativeKeys.

MailingListWindow сохраняет name/author columns и группу create/edit/delete/share;
MailingListEditorWindow — отдельное owned modeless окно состава/общего доступа
или подтверждения удаления. UI передаёт действия MailingListViewModel; данные
постраничные, списки виртуализированы. Обновление ItemsSource явно снимает старое
выделение, чтобы повторный выбор той же строки загрузил детали. Закрытие владельца
дожидается child/queue. Проверка: Test-DocViewMailingLists.ps1; текущий PrintWindow
снимает чёрную клиентскую область, поэтому визуальная проверка остаётся открытой.

MessageSendWindow is the C# composer opened by F7/Archive.SendMessage. It owns its
optional mailing-list editor, commits text edits before commands and drains both
controllers when MainWindow closes. All send/removal logic is in Application.
Test-DocViewMessageSend.ps1 verifies empty/missing-recipient refusal, lists/search,
normal/send-and-remove, GotoNext and nested shutdown. SQL stand delivery requires
explicit --stand-message-delivery; normal SQL mode retains the production launcher.

MainWindow owns NotificationCoordinator, pauses it on deactivation/editing/loading,
and disposes it before readers and logging. Existing SQL reads support the control
check without any persistence changes. --demo-notifications explicitly adds a
loopback source and synthetic external-rename button; production SQL subscriptions
use the separate explicit switch described below. Test-DocViewNotifications.ps1 exercises the UI path; timer
activation requires an unlocked foreground-capable desktop.

`--sql-notifications` explicitly enables the real subscription session. Set
`DOCVIEW_NOTIFICATION_LOCAL_IPV4` to a reachable local IPv4 address and
`DOCVIEW_NOTIFICATION_SERVER_IPV4` to the SQL sender's IPv4 address (process or user
environment). The client does not change firewall/network settings. Missing native
sender capability is logged and creates no SQL subscription; control reads continue.
Do not combine this switch with demo mode. `--demo-notifications` remains isolated.
MainWindow forwards the authorized current card's ID; lifecycle logic stays in
Application and remains reusable by an Avalonia UI adapter.

Saved-query name pages and exact XML snapshots are read independently. Main tree
actions forward save/rename/delete plus explicit confirmation to portable MVVM state;
loading a saved node does not replace the persisted Found set.

Program connects CatalogBrowser/ViewModel and the detached lookup factory.
CurrentOrganizationWindow and CatalogPreferencesWindow follow audited source
dialog layouts; settings/grants/pins write only through portable controllers.
MainWindow.DocumentMenu owns lazy document-person submenu reads and rejects stale
source rows. Closing awaits owned catalog dialogs and their reads/writes before
disposing shared stores. See docs/features/catalog.md for remaining B09 acceptance.
DocViewStandOutputPath optionally isolates WPF output for a build while a manually
opened stand instance retains its executable; it is not used by ordinary builds.

DocumentLinksWindow reproduces MenuList's borderless anchored tree and bottom
Show in catalog button, with virtualized lazy field/type groups. It drains its
detached queue on Escape/deactivation/owner close before the workspace pin CAS.
Opening a linked leaf in a separate content window remains the explicit B10
capability; it is not redirected to a work-placement window. Current GUI tests
and runtime visual comparison remain required before acceptance.

TypeSelectionWindow and DocumentTypePickerWindow replace the document-type
generic popup with the two audited source layouts and hide/child/return sequence.
ListBox rows expose their visible names to UIA; selected names load only from
realized viewport containers. IOwnedLookupWindow lets the search owner drain
hidden parents and open children. LegacyDialogFrame changes only borrowed HWND
chrome for sizable source dialogs; no WinForms dependency is introduced.
Test-DocViewTypeLookup exercises actual nested owner shutdown and source geometry.

B08 SourceSearchWindow and owned interval/text/document-ID/format/transport/SaveAs
Views use portable detached drafts and exact XML sessions. Search results remain
in the main grid. Source dimensions and remaining acceptance requirements are
documented in docs/features/search-legacy-layout.md.

Number/description/single-catalog Views follow their source geometry.
Single-catalog pages preserve unknown original IDs and own cancellation on close;
DIV-043 restores selection by identity instead of the legacy object comparisons.

Printed-form and storage editors now have source-specific owned chooser Views:
two type/form lists and a lazy storage tree. Their geometry comes from source
resources; runtime screenshot parity and stage GUI scenarios remain unverified.

SearchEmployeesWindow preserves source one-list/two-list geometry and input
placement, with virtualized names and an owned cancellable external chooser
callback. Its HTML source baseline and production adapter are not yet verified;
the deferred external window is not emulated by a generic directory dialog.

SearchPersonsWindow reproduces the visible PersonBlock, OR/AND and footer; all
seven advanced source groups remain hidden. Copy-name and person-card actions
follow source interaction, with separate injected external chooser/card adapters.
New tests/GUI are pending, including external HTML baseline and owner shutdown.

B10 DocumentContentSurface is shared by MainWindow and owned DocumentWindow:
source variant strip, page navigation, virtualized thumbnail lane and image/native
browser region, all built in C#. ThumbnailLane stores an indexed page count,
creates recycled realized containers and coalesces visible-page work; it does not
allocate/decode every page. ElectronicFormDisplay owns the isolated CEF host only
for the currently selected data variant. MainWindow.Documents bounds child windows
and routes their notifications through the existing root queue/60-second exception.
Windows own their portable ViewModels and release only their registry lease.
Production origins are opt-in environment configuration. B10 tests, supervised
GUI and native codec measurements pass on the local stand. Thumbnail image state
is bound explicitly to its visual panel because recycled containers own page-index
DataContext. GUI checks require actual loaded pixels, not only realized rows.
See [B10 evidence and production gates](../../docs/features/document-content-progress.md).

B11 property Views retain source requisite/person/description/protection/audit groups,
with owned warning, Similar and read-only rights windows. Program connects SQL services
to the shared document-action history; the demo has no invented B11 persistence adapter.
DocumentSignaturesPane expands lazily in main and standalone content surfaces; chooser
and financial-removal dialogs use frozen portable state. Closing drains these owners
before borrowed history/preview services. Sign follow-ups open the ordinary explicit
recipient composer and publish invalidations through the existing root queue.
DocumentLinksWindow holds deactivation while its source picker/role/confirmation is
open, uses exact relation/group identities, and offers manual order only for sort=0.
ElectronicFormWorkflowWindow owns paged type/contract selection and the isolated CEF
host. Opened pages are distinct from persisted forms; production URLs remain deferred,
new server-save callbacks/work placement belong to B13. DocumentWindow uses its own
immutable origin for Properties/AddEForm. Stage SQL/GUI runtime acceptance is pending;
see [B11 assignment and validation limits](../../docs/features/document-properties-assignment.md).

DocumentEditingRuntime lazily composes one B12 artifact/worker provider and shared
owner registry. B11 stamp-history restore already uses its guarded stamp service;
future editor/chooser views must borrow the same owners. Main-window async shutdown
drains history before owners/workers. This dependency/lifetime wiring opens no native
worker at startup and does not finish B12 visual layout, new tests or GUI acceptance.
The SQL content-session registry now uses that runtime's page overlay composer for
main/standalone pages and visible thumbnails. The demo keeps its explicit no-overlay
adapter; it cannot establish stamp parity. Source caches never retain DB composites.

DocumentEditorSurface provides legacy toolbar groups, recycled thumbnail rows,
scrollable editing canvas and finite owned note/output/group dialogs. The group
dialog loads a complete metadata-only catalog through Core/Application and never
decodes offscreen pages; Retry is explicit and stale choices are rejected after
actual closure. The main surface embeds the same editor under its variant strip;
independent application-owned editor windows share its host. Workspace/variant
guards resolve the draft before switching, and teardown drains visuals before the
borrowed model. Final stage tests/GUI are still pending.
[Visual assignment](../../docs/features/document-editor-wpf-assignment.md).

DocumentStampChoiceWindow retains the source left-list/right-command grouping with
metadata recycling and selected-only preview. DocumentContentSurface.Stamps owns
one transient pointer overlay over a fresh captured frame; mouse motion only updates
the portable affine map. Escape/right click, layout changes and owned cancellation
release the overlay. Runtime shares existing catalog/placement/commit/history ports;
catalog maintenance, dirty archive save and new B12 native/SQL/GUI acceptance remain
separate pending work. Stamp/DSP artwork uses ordinary allowlisted WPF PNG resources.

EditorDisplayObserver owns one capacity-one event queue and a three-second metadata
deadline. Window movement/DPI/display changes invalidate old physical density before
reading; generation and current bounds reject late results. Disposal detaches its
own window hooks and joins the actual read. Pure editor metrics keep logical WPF DPI
separate from reported monitor density. Hiding thumbnails collapses both their column
and splitter and restores the user's width. Physical/visual acceptance is pending.
[Display assignment](../../docs/features/document-editor-display-assignment.md).
