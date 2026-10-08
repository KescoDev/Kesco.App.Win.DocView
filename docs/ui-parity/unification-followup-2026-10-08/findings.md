# A-UI-UNIFY-02 findings

Presentation changes only; handlers, constructors, bindings, default/cancel and command assignments are checked against `961f9304426bbfea17e2cc6262a94debbce2167d` in `source-contracts.json` (57 files).

| Finding | Reproduction and before | Correction and verification |
| --- | --- | --- |
| A02-01, accessibility | Identified search/catalog/property/feature inputs returned empty names from their WPF UIA peers. `LabeledBy` alone did not provide a name for PrintedFormPicker's input. Eight paging/column-order buttons exposed only arrow glyphs. | Explicit existing-purpose names and local label associations; `-VerifyNames` rejects unnamed identified focusable controls and unnamed icon actions. No automation IDs changed. |
| A02-02, keyboard | Focus first radio in CatalogPreferences/DocumentDate and press Right: focus left the group for Cancel. | Local directional navigation cycles within the radio container. Native Right moves focus and Space checks the focused radio. No selection handler changed. |
| A02-03, readability | A long synthetic folder caption pushed the final explanation of save semantics beyond the old bounded TextBlock. Tooltip was the only full-text alternative. | Bounded, focusable/tabbable ScrollViewer around the original explanatory text; no trimming. At tested minimum size the full explanation fits. Keyboard scrolling is available if it overflows. |
| A02-04, readability | SearchDocumentPicker's single-line long summary caused a horizontal scrollbar to consume almost all of its 22-pixel content viewport. | Wrapped text, vertical scrolling, explicit tab stop and accessible name. Native PageDown/PageUp reaches the end and returns to the beginning at normal and minimum sizes. |

Before/after native screenshots remain in TEMP; see `review-index.csv`. Metadata changes have UIA evidence rather than a claimed visible geometry difference. No raw image bundles are committed.

## Probe corrections and first failures

- Initial foreground activation reported WPF IsActive but actual foreground belonged to the terminal. No keys were sent to it. Restoring only the owned test window, and its own fixture owner when necessary, made native input possible. Foreign windows/processes are never controlled.
- Fixture mistakes were corrected: TypeSelection requires `LookupValueFormat.Types`; a disposed query-name controller cannot be reused for Save As; property names must fit 100 characters and persisted/business dates must match; similarity results require the same length limits and an explicit public LoadCommand; message folder 10 contains the chosen synthetic document, folder 11 does not.
- A textbox at MaxLength correctly rejected another newline; the multiline-input test now uses an input with remaining capacity. WPF End/Home are not vertical page navigation: the scroll regression uses PageDown/PageUp.
- The initial eight-second load deadline was inadvertently reused for closure after keyboard traversal. Load and close now have separate eight-second budgets; the existing outer process deadline remains finite.
- Earlier failed or supplementary-only runs are diagnostic evidence, not successful acceptance. Final invocation receipts identify accepted runs.

## Limits and functional observations

- Native 96 DPI only. Expected 120 DPI was rejected with actual 96; 125/150/200% require a suitable user-owned session/monitor. No shared display settings changed.
- UIA names and native keys do not establish screen-reader acceptance. No reader was exercised.
- Legacy comparison is source-based, with inherited A-UI-UNIFY-01 visual references; no paired legacy runtime acceptance is claimed.
- Signature pane is checked without a selected saved image; image-backed actions and production transport/DB operations are outside these synthetic runs. The document picker has no preview factory and correctly displays the unavailable-preview state.
- Embedded OS file dialogs/context menus and employee hint popup are listed separately in coverage; opening their owner does not prove those popup states.
- Esc does not close every existing dialog (for example LookupWindow and DocumentColumnsWindow); this is recorded, with the original source contract retained. The task does not authorize introducing new cancel handlers.
- UI-THUMB-EMPTY and UI-FAX-DISPLAY remain shared/editor or functional integration work for B. No competing shared patch is included.
