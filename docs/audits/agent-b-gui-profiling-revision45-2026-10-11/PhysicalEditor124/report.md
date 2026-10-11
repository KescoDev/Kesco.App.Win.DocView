# GUI correction profiling receipt

Status: INCOMPLETE_OR_FAILED_RETAINED. Backend comparison: NOT_ACCEPTED_WITHOUT_PINNED_PAIR_AND_CORRELATED_GUI_IDENTITY.
Declared module: PhysicalResize. Its metrics do not replace missing required actions in the original full scenario.
Source: 6f7dde074093c17384d3c4422380e16ebbcdfd9d; tree: 48af091cc9cf57c71ad2f95dbf16f971729214ef; runner assembly SHA256: 90214BC703730FC4EF445710BDEB5EBEDA9486DC526711FC23A27BC375CF82FD.

Run 1: PASS=9; missing=0; comparable=True; all required passed=True.

Arithmetic means require three successful comparable observations. Missing durations are empty, not zero. Failed observations and raw outcomes remain in CSV. This report and both CSV files derive from the same immutable raw receipts; their hashes are in report.json.

Please analyze the implementation correctness of suspiciously long UI operations below, separating runner errors, synchronous UI work, SQL/SMB latency and codec calls. Inclusive durations overlap and must not be summed; the remainder is not exclusive WPF time.

| Action | Document | Outcomes | Successful mean ms | Observed mean ms |
|---|---|---|---:|---:|
| physical-final-frame-identity | 124 | PASS |  |  |
| editor-return | 124 | PASS |  |  |
| primary-close | stand | PASS |  |  |
| document-close | 124 | PASS |  |  |
| editor-mouse-resize-release-cancel | 124 | PASS |  |  |
| startup-news-close | stand | PASS |  |  |
| startup | stand | PASS |  |  |
| editor-open | 124 | PASS |  |  |
| physical-window-placement | 124 | PASS |  |  |
