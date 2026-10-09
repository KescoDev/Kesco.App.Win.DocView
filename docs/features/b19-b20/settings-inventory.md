# B19 settings inventory — A-B19-B20-DOMAIN-01

Task/source base: aa25842 / product0c9df0a. Legacy root is read-only
`C:\docView_migration\docView_old`; source paths below are relative to it.
This inventory records implementation and gaps separately; a default does not
authorize creating a DB row or overriding an unknown operator language.

| Setting / type / source default | Legacy source | Scope and storage | Current implementation / acceptance |
|---|---|---|---|
| Language ru/en/et; current employee value, no client default write | Kesco.App.Win.DocView/Settings/SettingsLanguageDialog.cs; Kesco.Lib.Win.Data/DALC/Corporate/LanguageDALC.cs | Operator SID; SELECT languages, SELECT employee language (NOLOCK), UPDATE only employee Язык char @Lang WHERE SID=SUSER_SID() | SqlOperatorLanguageStore + owned dialog; confirmed change event; root WPF Language, static captions; exact domain SID gate |
| SQL type captions | SqlCatalogStore.TypeLookups; original DALC type caption query | Server employee language; ru native name / other-language TypeDoc / fn_СинонимыТиповДокументов; absent language may return no rows | Existing server fallback retained; never route through UI translation |
| PersonID int0, GroupOrder varchar LT, SubLevelDocs false | SettingsDALC.UserSettings / SettingsGroupOrderDialog | Operator vwНастройки: КодЛица, ПорядокГруппировки, ДокументыПодуровней | Existing CatalogPreferences, source settings initializer + autocommit view update; independent captured baselines |
| FilterDocDate / FilterArchiveDate int0 | SettingsDateFiltersDialog; SettingsDALC | Operator vwНастройки; indices0..6, not number of days | Existing validated CatalogPreferences; original provider mapping; no local JSON copy |
| Columns/order/visibility/width/key/sort up to5 terms | SettingsColumnsDialog; SelectDataGrid.Init/Layout; Grids/Styles/ColParams | OS user; HKCU Software/Kesco/DocView/Layout/DocGrid/{source style}; НаименованияСтолбцов, Сортировка, СтильИнициализирован; per-column options | Version1 JSON and detached Cancel/reset/apply; absent JSON imports initialized Work/SharedWork/FullAccessWork/Found/SavedQuery/Catalog through explicit field mapping. FoundQuery reads original FoundStyle; new{field} priority preserved without registry writes/deletes. Invalid fields fall back, unknown sort never reaches SQL; source pixel values retain numeric width, cross-DPI parity remains gate |
| ShowInMainWindow int0 (between / left / below) | SettingsDocumentLoadDialog.LoadSettings/SaveSettings | OS user General registry | Current MessagePlacement0..2; read-only first-launch import; existing InfoGrid moved without new message consumer |
| ShowInSubWindow int0; ShowInSubWindowPushed true (hidden / left / below in SubForm.LoadMessage) | Same source plus SubFormDialog.LoadSettings/LoadMessage | OS user General; application to independent subwindow | Validated optional JSON field; read-only first-launch import; each new child restores its own position, changes affect the next child default; existing windows stay independent; serialized owned positioning/close; a338468 developer GUI below/close/reopen pass; f50ae2d focused GUI preserves placement while testing thumbnails. Native SQL/domain parity remains open |
| InfoGridVisible bool true; FoldersHeight, LeftPanelWidth, InfoGridWidth (control defaults) | Forms/MainFormDialog.LoadSettings lines5560–5577 | OS user Layout registry | First-launch import of known safe values; width ratio when total available; own JSON wins, registry unchanged |
| DocGridHeight / InfoGridHeight pixel splitter positions | MainFormDialog.LoadSettings lines5571/5580 | OS user Layout registry | Current DIP list/side/bottom dimensions persisted; unknown legacy track totals deliberately not guessed |
| WindowX/Y/Width/Height, FullScreen last good state | MainFormDialog.LoadSettings lines5531–5552 | OS user Layout registry; physical pixels | New logical main restore bounds, visible-desktop check, minimized retains last normal/maximized state; Version1 optional field; raw old pixel bounds not exact-DPI imported |
| DocID0, ImageID-1, Page0, ScrollPositionX/Y0, ContextMode.WorkFolder, FileName/Path empty | MainFormDialog constructor and RestoreScrollPositionFromOption | General registry; previous main-window navigation / content identity | Current per-owner page/view state; no unsafe automatic document/context reopen during upgrade; persisted parity requires captured source identity/rights lifecycle |
| ShowPagesPanel true | MainFormDialog.LoadSettings/ShowPagesPanel; SubFormDialog.Layout subscription | OS-user Layout registry; pane presentation | Optional Version1 JSON bool, original first-launch readonly import; each main/child view restores after profile load and uses the existing visibility command. New windows adopt confirmed default, open windows independent, no decode/full-frame/cache/SQL mutation; no-image gate retained. Old JSON/false/corrupt/independent-owner/lifetime checks pass; current GUI tracked separately |
| ShowWebPanel current, ShowNoteBar current | MainFormDialog.LoadSettings; SubFormDialog own ShowWebPanel | Layout registry, own subwindow web layout; pane presentation | Existing eform/annotation surfaces; persisted preference application still to connect within consumer ownership |
| LoadMessageFirst false; PersonMessage true | SettingsDocumentLoadDialog + MainFormDialog.LoadSettings | Layout/General registry | Current async owners independent; startup preference parity still to connect; not a new blocking ordering requirement |
| NotifyMessage true | SettingsDALC; SettingsMessagesAndConfirmsDialog | vwНастройки.УведомлениеСообщения | Original typed read/changed-field write port supplied; consumer integration remains DEP-A19/B; unsupported control not enabled |
| ReadTimeout int5000 ms,0 disables | Same source | vwНастройки.ВремяОтметкиПрочтения | Global detached settings editor + confirmed ApplyPreferences; obsolete wait is cancelled, accepted writes preserved, late startup read cannot overwrite newer setting |
| DeleteConfirm true, GroupConfirm true (unused) | Same source | vwНастройки.ПодтвУдаления/ПодтвГрупповыхОпераций | Existing safe confirmation flows; preference wiring gap, unused original field must not create an active workflow |
| GotoNext true, GotoDocument true | Same source | vwНастройки.ПереходНаСледующийПриОтправкеСообщения / ИскатьНесколькоДокументовПоШтрихкоду | Global detached editor writes original GoToNext, existing send options read source; GotoDocument/barcode consumer remains B01–B18 scope |
| MessageOnEndSign true | Same source | vwНастройки.ПодписьВыполненоСообщение | Signature chooser has separate reviewed local preference; original operator-setting parity requires reconciliation, no blind cross-storage migration |
| ReadMessageOnEndWork byte2 (always0 / never1 / ask2) | Same source | vwНастройки.ПрочитыватьСообщениеПриЗавершенииРаботы | Existing work operation owners; source preference consumer wiring must be verified independently |
| CatchScan string False | SettingsMessagesAndConfirmsDialog; MainForm constructor | General registry; scanner activation | Actual WIA opt-in separately USER_DEFERRED; no automatic capture on migration |
| FaxesInUnsavedOnly true / FaxesOutUnsavedOnly false | SettingsFaxesDisplayDialog | Source view columns ФаксыВходящиеТолькоНеСохранённые / ФаксыОтправленныеТолькоНеСохранённые | Native fax filters/source are separate; configuration/runtime fixture acceptance remains gate |
| LinkMode int1, LinkSort int2, OldLinkCount int15 | SettingsLinkShowDialog; MenuList constructor/CreateNode/CreateTree | HKCU Software/Kesco/DocView/Document | Optional Links in existing Version1 JSON; readonly first-launch import/default/clamp; detached owned settings view and new Main B19 partial. Existing Catalog typed threshold/sort defaults apply only to future popups, explicit callers override. SQL/rights/read patterns unchanged. LinkMode preserved but control disabled: original OrderBy is never enumerated and does not reorder Nodes; no invented functional action. Exact tests/GUI tracked separately |
| FolderUpdateTime int-2 (source sentinel;0 disabled) | SettingsAdditionDialog; SettingsDALC | vwНастройки.ВремяОбновленияПапокЗапросов; tinyint only written when >-1 | No timer introduced by inventory; original folder workflow cadence requires B01–B18 audit |
| PersonPrinter varchar empty | SettingsDALC; print workflow | vwНастройки.Принтер, operator (not machine discovery) | Native print explicit opt-in/printer config; spooler driver/ordinary rights gate; no printer install |
| Save AddToWork/OpenSaved/SendMessage choices | SettingsDALC.SetSaveSettings | vwНастройки, original2/optional3 columns | Existing SqlDocumentSavePreferencesStore; simulator not native fallback |
| SortMailingListByAuthor true / ShowNews false | SettingsDALC | Existing view columns, operator | Mailing lists/help entry audit required; no new empty command enabled |
| Print AlwaysShow string True | DocControl.ShowPrintDialog | HKCU Software/Kesco/DocView/Document/Print | Actual print settings/driver acceptance separate; no inferred deployment dependency install |
| Page cache / logging / native integration flags | New accepted runtime configuration / ADR0010 | Process/runtime configuration, not legacy person storage | FullPageCache OFF, diagnostic ErrorMail OFF, integrations explicit; preflight never enables them |

Missing JSON returns defaults (native first launch may read known legacy layout);
malformed/unknown-version/oversized JSON produces explicit failure and owner-retained
defaults. It never triggers a registry overwrite, server write or migration of
document paths/credentials. Cancel uses a detached draft. Writes are atomic owned
operations; shutdown joins them. RU/EN/ET UI caption resources include241 unambiguous
legacy .Text pairs (8 ambiguous source-caption pairs omitted), plus reviewed new
captions; bound/document/SQL strings are excluded. Full translation/formatting
coverage and native DPI150/200 remain separate runtime gates.
Typed column field captions are explicitly localized in place, preserving detached
width/visibility/order edits; numeric width binding captures the editor's culture.
Ordinary business rows and SQL type captions never pass through this metadata port.
The live main-grid header observer now preserves the confirmed locale after source
sort/context updates, including priority [1..5]. It observes only the known typed
columns and unbound canonical literals; no provider/navigation/draft mutation.
Owned subscriptions are removed on window close and presentation-scope disposal.

Legacy profile import excludes InfoGrid, fax/disk/mail/image grids and arbitrary
style folders. ColParams metadata captions/key flags do not become new business
capabilities. Missing or uninitialized styles keep current defaults; bounded
partial profiles normalize nine unique positions and preserve valid dimensions.
Initialized Found and SavedQuery start from the shared legacy snapshot, then their
new confirmed edits remain independent. Present malformed/future JSON still wins
over registry and remains untouched by the owner, as documented in DIV-152/156.
ShowPagesPanel uses the same local snapshot/queue. Its owner binding starts no I/O
and restores once after profile load; child toggles never change another open view.
The regression keeps an in-flight cancellation-ignoring decode and its final frame,
and verifies that visibility initialization does not cancel it or issue another read.

Server default creation is the original sp_Настройки in product workflows, never
the deployment preflight. No extra server-owned columns, DDL, schema checks,
grant/account/driver changes or production endpoints are introduced.
