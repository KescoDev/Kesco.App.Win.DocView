# B-UI-01: reference and preflight

Assignment/base: `b2932ba0212052392787758ba763191a73214175`; accepted source checkpoint
`0e0ffd32f6b63f23e505dedcd62bccdb3afbdf64`. Work/publication: `codex/agent-b-legacy-ui`.
The inventory covers actual Window declarations, their variants, embedded surfaces,
owner menus/popups and OS dialogs. A reservation does not assert functional readiness.

Legacy main checkout is unchanged at `cda8bc4eb27e7c72189ed40781b1d10cbebf1537`.
Relevant actual submodules: Document `cde65781b44a50b6abeef150baec2e23688e6cbd`,
Win `c745f94502d1e9129b499b00e6842abab8ee1d1a`, Data
`e04c55a34e04b207020138eadbacd9336fee0159`, DocumentImageEditor
`8e6c4548e66ddbacf6d53a8b7fdf020c3d6f46a2`.
CSV paths identify the exact class code, separate Designer where present, neutral
and Russian resources. Many old forms embed InitializeComponent in the class file.
BaseSearchForm/TemplateListSearchForm and FreeDialog inheritance must be considered.

All comparisons in this batch are **SOURCE_REFERENCE_ONLY**. Legacy runtime is not
launched: an equivalent isolated runtime/database/user-settings baseline has not
been supplied. No synthetic source screenshot is presented as legacy rendering.
New screenshots are real rendered WPF windows, Russian captions, synthetic demo
data, fresh-process default splitters, current monitor DPI. No production data used.

## Active ready layouts

| New view | Exact source and runtime interpretation | Remaining visual work |
| --- | --- | --- |
| CatalogPreferencesWindow | SettingsGroupOrderDialog: client234×175, selectors8,32/8,80, sublevels8,112; SettingsDateFiltersDialog: client314×187, group6,12 296×128 and two radio columns | Explicit client size, inherited font/background; retain draft/write semantics |
| CurrentOrganizationWindow | PropertesCurrentPersonDialog: client178×72, combo8,8 160×21; inherited FreeDialog and localized button placement | Explicit client size and font/background; retain bounded combo continuations |
| DocumentTypePickerWindow / TypeSelectionWindow | SelectTypeDialog and ТипДокументаSearchForm→BaseSearchForm; client538×471/410×151; previous/in-out panels hidden in search runtime; direct children/synonyms, selected-list hide/return | Existing three sections, flags and list composition retained |
| StoragePickerWindow / SearchStorageWindow | ХранилищеSearchForm→SelectArchiveDialog(ArchiveID,true); client346×143/292×273; root/parent selectable; subnodes flag source runtime | Existing source composition retained |
| PrintedFormPickerWindow / SearchPrintedFormsWindow | ТипПечатнойФормыSearchForm→SelectPrintingFormDialog; client402×166/407×442, filter48, groups194/4/209, footer34, constructor resize behavior | Filter scopes must remain visible at minimum width; preserve both handlers/selections |
| FolderNameWindow | WorkFolderNode create/rename both call Document.EnterStringDialog; NOT unused RenameFolderDialog. Client282×95, label8,11, input8,32 264×20, footer OK/Cancel | Compact entry/footer and original font. Extra height for existing length/status safety messages is deliberate |
| FolderDeleteWindow | WorkFolderNode→Win.MessageForm Yes/No/Cancel; runtime text determines size | Compact consistent typography/buttons, preserve No default/focus and archive-retention warning |
| FolderRulesWindow | PropertiesFolderRuleViewDialog client407×232; folder label above list8,48 397×144; Create/Edit/Delete/Apply/Close left-to-right below | Restore compact proportions and folder heading. Keep existing mode column, bounded paging and status explicitly |
| FolderRuleEditorWindow | PropertiesFolderRuleSearchDialog client466×440; direction above conditions, summary below conditions, rule name BELOW summary (8,374 448×20), bottom footer; runtime ParamLv/check conditions | Move existing name field below conditions/explanation; stack direction radios. Keep typed condition values and flags; no fake summary generator |
| FolderRuleApplyWindow | PropertiesFolderRuleApplyDialog client304×440; explanatory heading, source folders0,80 304×280, subfolders below | Narrow tall proportions, wrap existing preview/apply/cancel. Keep actual bounded path list and mandatory preview/status |
| SharedFolderAccessWindow | ShareWorkFolder client314×391; employee group above centered full-access checkbox and Add/Delete/Close | Restore narrow tall group/checkbox/buttons proportions. Keep existing textual access column and explicit refresh/status |
| SourceSearchWindow | XmlSearchForm→SearchOptionsDialog client560×446; TabHeightResize reduces category area to actual headers, list232, splitter3, query summary, modes, footer40. EnabledFeatures controls saved-edit/read-only variants | Preserve original composition; dialog resize chrome, wrap long condition/summary captions |
| Search editors | SourceSearchEditorFactory maps 18 actual families; BaseSearchForm footer40, TemplateListSearchForm inherited list/mode controls; exact variant references in inventory and catalog-lookup-layouts/search-legacy-layout docs | Preserve already implemented client sizes and control order; inspect rendered current variants and named DIV differences |
| SearchDocumentPickerWindow | SelectDocUniversalDialog plus embedded DocControl; read-only query, list and borrowed content surface | Preserve source composition and owned-child/preview lifetimes; shared surface remains A-owned |
| SearchQueryNameWindow / SearchSaveAsWindow | Document.EnterStringDialog / Search.SaveAsDialog; explicit canvas client282×95 /224×237 | Preserve existing source composition and detached cancellation/overwrite handling |

## Preflight findings and limits

Existing combined evidence names Catalog/TypeLookup/SourceEditors/SourceSearch/
SavedQueryTree and all six folder workflows. A fresh before batch has 10 successful
scenarios and one SharedFolders failure: `Menu disabled Menu.SharedAccess` before
opening the owner-grant window. Seven earlier membership checks completed. This is
a baseline behavior blocker; B does not edit MainWindow, predicates or tests.
The unchanged assertion passed on the next complete after run, including opening,
adding, changing access, refresh and revoke. B made no functional or test correction.
That run supplies actual owner-grant preflight and before evidence for its unchanged
view (`after/SharedFolders/artifacts/owner-shared-access.png`). It is now eligible
for visual work; the initial failure remains recorded for A as possible route flakiness.

FoundSearchWindow and its CriteriaEditor are compatibility visuals with old
tabs/results, outside the accepted SourceSearch route. Generic LookupWindow has
no external UserDialog HTML reference. SharedFolderMembershipWindow properties
does not expose the source creator/allowed-employee list as controls. A must decide
or supply those behaviors; B does not manufacture inert UI.
FolderMoveWindow has no standalone legacy equivalent: source is FolderTree
drag/drop. Preserve the existing keyboard-accessible replacement and list/modes.
SearchQueryReviewWindow requires a separately named current GUI checkpoint before
visual transfer; the approved DIV-008 confirmation is retained.

Before implementation, inventory marks readiness separately from acceptance.
No approved DIV is changed. In particular DIV-008 review, DIV-011 literal policy,
DIV-018/019/039 type flags, DIV-024 two employee sides, DIV-030 number mode,
DIV-041 invalid IDs, DIV-045 exact print rows, DIV-046 missing storage,
DIV-047/048 inline employees, DIV-057/058/059 rules and shared-folder access
protections remain functional constraints.
