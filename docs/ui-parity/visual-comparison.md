# B-UI-01: source comparison and actually inspected rendering

All results here are **SOURCE_REFERENCE_ONLY**, not matched legacy runtime or
pixel acceptance. Screenshots stay private. The evidence manifest lists SHA256,
source/binary identity, reproduction and per-file inspection status. WPF/WinForms
theme rendering and nonclient frame pixels are not assumed equivalent.

| View | Inspected difference before → after | Remaining named difference |
| --- | --- | --- |
| CatalogPreferencesWindow grouping/date | Guessed outer sizes and inherited WPF font → explicit234×175/314×187 client canvases, Microsoft Sans Serif11DIP/system control background; selectors/radios/default/cancel unchanged | WPF controls and OS frame; source-only, no runtime pair |
| CurrentOrganizationWindow | Guessed outer194×111 → explicit178×72 client; original font/background | Bounded directory continuation entries remain in combo; failed/empty directory rendering not newly injected |
| PrintedFormPickerWindow | Absolute checkbox strip clipped at minimum width → grid/filter plus wrapping scope strip; normal view retains source filter/two-group/footer order | Status strip and context page actions retained. At minimum width long directory rows use normal horizontal scrolling; status ellipsis has its existing tooltip |
| FolderNameWindow create/rename | Wide modern470 frame/padded buttons → source-width282 client, compact input and75×23 actions; long validation wraps | Existing length explanation and error region deliberately make client taller than legacy95; command captions retained |
| FolderDeleteWindow | Padded variable-size buttons/white background → source typography/system background and75×23 Yes/No/Cancel | Archive-retention warning retained. No default/focus remains unchanged |
| FolderRulesWindow |700-wide unlabelled list/right actions → compact407 client width, folder heading, left-to-right actions | Mode column, bounded paging, refresh and actual operation status extend legacy232 client height; no commands removed |
| FolderRuleEditorWindow | Rule name ABOVE direction/conditions → direction first, conditions, existing explanation, name BELOW, actions; narrower proportions | Existing typed values/chooser fields need more width than legacy466 list. Nine conditions/type flags retained. Correctionecf8550 moves name back inside heading while shared visual rows retain its lower position: original disabled inheritance, no new enabled binding. Real before/current busy/chooser and Name→Received→Sent→Save→Cancel→conditions native Tab pass; see corrections.md |
| FolderRuleApplyWindow | Wide620×440 replacement → narrow/tall list with subfolder flag/status/actions below | Bounded path list replaces source DTree. Mandatory preview + confirmed apply/status requires extra width; actions wrap at320 minimum and remain visible |
| SharedFolderAccessWindow | Wide570 view → source-width314 client proportions, employee group, centered full-access flag and actions | Text access column replaces source imagery, preserving accessible confirmed rights; refresh/status retained. Empty/disabled minimum view inspected |
| SourceSearchWindow normal/saved/read-only | Source regions already present; incorrect min/max buttons removed, long condition/summary captions wrap without replacing caption bindings | Virtualized WPF checkbox/summary lists replace WinForms ListView/HTML. Mandatory review/status remains visible; source footer/order/mode predicates retained |

Already source-shaped views were inspected and retained, rather than changed
solely to generate a diff: CatalogShare confirmation, TypeSelection and its type
chooser/children/synonyms, Storage picker and condition, text/free-text, number
with retained disabled text, date/today and numeric range, description list/mode,
file format/distribution flags, single accounting/financial type, printed-form
selection list, employees single/two lists, persons, linked criterion and read-only
document picker, SaveAs and query rename/overwrite decision. The old compatibility
Found view, generic Lookup, standalone move, limited shared properties and separate
query review remain explicitly pending in the inventory.

At native96 (100%) the inspected corrected controls/actions have no overlap or
unreachable footer. Narrow search preserves tab/list/summary/footer, printed scopes
wrap into distinct rows, rule editor uses one bounded vertical scrollbar without
chooser overlap, rule name/Save/Cancel remain visible, and preview/apply/cancel
wrap without clipping. Single-line inputs scroll long text naturally; lists may
scroll long names. Long OS window titles may be ellipsized by the frame. Those are
not claims that every error/busy/locale/monitor permutation was executed.

Unchanged StoragePicker status is tightly placed at the bottom of its source-sized
client. SearchSaveAs retains its source-width224 client, small existing status
line and horizontally scrolling long name; no new typography rewrite is claimed
for these retained views. The demo document picker shows empty borrowed content
panels when no image is selected; this does not validate A-owned imaging visuals.

Native Tab/Enter/Escape were actually exercised in the finite owned scenario:
create name→Create, blank/oversize validation, cancellation; source/printed/nested
search cancellation. Native Tab from the relocated rule name still reaches the
original selected direction radio. Existing owner-close scenarios drain nested
type/search/rule/query windows and exit the real process.

125/150/200% native DPI: **BLOCKED** without a matching monitor or an authorized
per-window test setup. Enlarging a PNG is not treated as native DPI testing.
Matched legacy runtime: **BLOCKED** without equivalent isolated data/session/
settings reference. No percentage or global B19 acceptance is claimed.
