# GUI correction profiling receipt

Status: INCOMPLETE_OR_FAILED_RETAINED. Backend comparison: NOT_ACCEPTED_WITHOUT_PINNED_PAIR_AND_CORRELATED_GUI_IDENTITY.
Declared module: CoreGui. Its metrics do not replace missing required actions in the original full scenario.
Source: 5639573d58c335d961a878338d76926d4627101d; tree: e71d30ec2ead4b457ca1a5ffa3dcb9a0b1cf67f3; runner assembly SHA256: CD326331A1617E23F5C6DD897C89AEC510F9EC919630E4B1C1CB9AC40190E6DA.

Run 1: PASS=37; missing=0; comparable=True; all required passed=True.

Arithmetic means require three successful comparable observations. Missing durations are empty, not zero. Failed observations and raw outcomes remain in CSV. This report and both CSV files derive from the same immutable raw receipts; their hashes are in report.json.

Please analyze the implementation correctness of suspiciously long UI operations below, separating runner errors, synchronous UI work, SQL/SMB latency and codec calls. Inclusive durations overlap and must not be summed; the remainder is not exclusive WPF time.

| Action | Document | Outcomes | Successful mean ms | Observed mean ms |
|---|---|---|---:|---:|
| editor-open | 37315 | PASS |  |  |
| thumbnail-grid-width-reflow-scroll-restore | 37315 | PASS |  |  |
| editor-flip-undo-redo | 37315 | PASS |  |  |
| editor-page-selection | 37315 | PASS |  |  |
| thumbnails-scroll | 37315 | PASS |  |  |
| zoom-in | 37315 | PASS |  |  |
| first-page | 37315 | PASS |  |  |
| rotate-restore | 37315 | PASS |  |  |
| zoom-out | 37315 | PASS |  |  |
| document-reopen-after-cancel | 37315 | PASS |  |  |
| close-during-page-load | 37315 | PASS |  |  |
| primary-close | stand | PASS |  |  |
| document-close | 37315 | PASS |  |  |
| editor-return | 37315 | PASS |  |  |
| editor-download-chooser-cancel | 37315 | PASS |  |  |
| editor-color-change-undo | 37315 | PASS |  |  |
| editor-print-chooser-cancel | 37315 | PASS |  |  |
| temporary-convert-reopen-content | 37315 | PASS |  |  |
| middle-page | 37315 | PASS |  |  |
| main-panel-width-resize-restore | stand | PASS |  |  |
| main-drag-close-owned-document | stand | PASS |  |  |
| main-drag-reopen-owned-document | stand | PASS |  |  |
| main-panel-height-resize-restore | stand | PASS |  |  |
| folder-navigation | Folder.4.0 | PASS |  |  |
| startup-news-close | stand | PASS |  |  |
| startup | stand | PASS |  |  |
| folder-navigation | Folder.4.4665 | PASS |  |  |
| folder-navigation | Folder.4.0 | PASS |  |  |
| properties-read-cancel | 37315 | PASS |  |  |
| window-size | 37315 | PASS |  |  |
| last-page | 37315 | PASS |  |  |
| viewport-resize-restore | 37315 | PASS |  |  |
| settings-read-cancel | Menu.Language | PASS |  |  |
| search-by-id-draft-cancel | stand | PASS |  |  |
| search-open-cancel | stand | PASS |  |  |
| settings-read-cancel | Menu.LinkSettings | PASS |  |  |
| settings-read-cancel | Menu.DocumentLoadSettings | PASS |  |  |
