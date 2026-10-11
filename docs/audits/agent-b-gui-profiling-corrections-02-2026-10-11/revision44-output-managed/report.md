# GUI correction profiling receipt

Status: INCOMPLETE_OR_FAILED_RETAINED. Backend comparison: NOT_ACCEPTED_WITHOUT_PINNED_PAIR_AND_CORRELATED_GUI_IDENTITY.
Declared module: OutputMenus. Its metrics do not replace missing required actions in the original full scenario.
Source: 6f7dde074093c17384d3c4422380e16ebbcdfd9d; tree: 48af091cc9cf57c71ad2f95dbf16f971729214ef; runner assembly SHA256: 78FE3A3BF894B1CE3341BE49AFC2EB76F31F8F059BED8745AFE043826EF288BB.

Run 1: PASS=19, ERROR=2; missing=0; comparable=True; all required passed=False.

Arithmetic means require three successful comparable observations. Missing durations are empty, not zero. Failed observations and raw outcomes remain in CSV. This report and both CSV files derive from the same immutable raw receipts; their hashes are in report.json.

Please analyze the implementation correctness of suspiciously long UI operations below, separating runner errors, synchronous UI work, SQL/SMB latency and codec calls. Inclusive durations overlap and must not be summed; the remainder is not exclusive WPF time.

| Action | Document | Outcomes | Successful mean ms | Observed mean ms |
|---|---|---|---:|---:|
| output-guard-empty-Thumbnail | 125 | PASS |  |  |
| output-guard-revision-Thumbnail | 125 | ERROR |  |  |
| output-menu-Thumbnail-Print-All | 125 | PASS |  |  |
| output-menu-Thumbnail-Download-All | 125 | PASS |  |  |
| output-menu-Thumbnail-Print-Selected | 125 | PASS |  |  |
| document-close | 125 | PASS |  |  |
| primary-close | stand | PASS |  |  |
| editor-return | 125 | PASS |  |  |
| output-content-Selected | 125 | PASS |  |  |
| output-content-All | 125 | PASS |  |  |
| output-menu-Thumbnail-Download-Selected | 125 | PASS |  |  |
| editor-page-selection | 125 | PASS |  |  |
| output-menu-Page-Download-Selected | 125 | PASS |  |  |
| editor-open | 125 | PASS |  |  |
| startup | stand | PASS |  |  |
| startup-news-close | stand | PASS |  |  |
| output-guard-empty-Page | 125 | PASS |  |  |
| output-guard-revision-Page | 125 | ERROR |  |  |
| output-menu-Page-Print-All | 125 | PASS |  |  |
| output-menu-Page-Download-All | 125 | PASS |  |  |
| output-menu-Page-Print-Selected | 125 | PASS |  |  |
