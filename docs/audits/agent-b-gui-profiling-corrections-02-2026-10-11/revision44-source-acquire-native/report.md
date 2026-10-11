# GUI correction profiling receipt

Status: INCOMPLETE_OR_FAILED_RETAINED. Backend comparison: NOT_ACCEPTED_WITHOUT_PINNED_PAIR_AND_CORRELATED_GUI_IDENTITY.
Declared module: CoreGui. Its metrics do not replace missing required actions in the original full scenario.
Source: 6f7dde074093c17384d3c4422380e16ebbcdfd9d; tree: 48af091cc9cf57c71ad2f95dbf16f971729214ef; runner assembly SHA256: 52CD657AF99DB2B5BF01C24633B448911DD83F585D155B6F7B47035D418D7122.

Run 1: PASS=33, ERROR=1; missing=0; comparable=True; all required passed=False.

Arithmetic means require three successful comparable observations. Missing durations are empty, not zero. Failed observations and raw outcomes remain in CSV. This report and both CSV files derive from the same immutable raw receipts; their hashes are in report.json.

Please analyze the implementation correctness of suspiciously long UI operations below, separating runner errors, synchronous UI work, SQL/SMB latency and codec calls. Inclusive durations overlap and must not be summed; the remainder is not exclusive WPF time.

| Action | Document | Outcomes | Successful mean ms | Observed mean ms |
|---|---|---|---:|---:|
| editor-open | 119 | PASS |  |  |
| thumbnail-grid-width-reflow-scroll-restore | 119 | PASS |  |  |
| editor-flip-undo-redo | 119 | PASS |  |  |
| editor-page-selection | 119 | PASS |  |  |
| zoom-out | 119 | PASS |  |  |
| zoom-in | 119 | PASS |  |  |
| thumbnails-scroll | 119 | PASS |  |  |
| rotate-restore | 119 | PASS |  |  |
| editor-color-change-undo | 119 | PASS |  |  |
| document-reopen-after-cancel | 119 | PASS |  |  |
| close-during-page-load | 119 | PASS |  |  |
| primary-close | stand | PASS |  |  |
| document-close | 119 | PASS |  |  |
| temporary-convert-reopen-content | 119 | ERROR |  |  |
| editor-download-chooser-cancel | 119 | PASS |  |  |
| editor-return | 119 | PASS |  |  |
| editor-print-chooser-cancel | 119 | PASS |  |  |
| main-drag-reopen-owned-document | stand | PASS |  |  |
| main-panel-height-resize-restore | stand | PASS |  |  |
| search-by-id-draft-cancel | stand | PASS |  |  |
| search-open-cancel | stand | PASS |  |  |
| startup-news-close | stand | PASS |  |  |
| startup | stand | PASS |  |  |
| main-panel-width-resize-restore | stand | PASS |  |  |
| main-drag-close-owned-document | stand | PASS |  |  |
| settings-read-cancel | Menu.DocumentLoadSettings | PASS |  |  |
| last-page | 119 | PASS |  |  |
| viewport-resize-restore | 119 | PASS |  |  |
| first-page | 119 | PASS |  |  |
| middle-page | 119 | PASS |  |  |
| settings-read-cancel | Menu.Language | PASS |  |  |
| settings-read-cancel | Menu.LinkSettings | PASS |  |  |
| properties-read-cancel | 119 | PASS |  |  |
| window-size | 119 | PASS |  |  |
