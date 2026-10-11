# GUI correction profiling receipt

Status: INCOMPLETE_OR_FAILED_RETAINED. Backend comparison: NOT_ACCEPTED_WITHOUT_PINNED_PAIR_AND_CORRELATED_GUI_IDENTITY.
Declared module: PhysicalResize. Its metrics do not replace missing required actions in the original full scenario.
Source: 5639573d58c335d961a878338d76926d4627101d; tree: e71d30ec2ead4b457ca1a5ffa3dcb9a0b1cf67f3; runner assembly SHA256: 9D8B2ED6C65A08935128314888C1E0C63EB88645794F4A7D59A50DEF67454296.

Run 1: PASS=3, ERROR=1; missing=3; comparable=False; all required passed=False.

Arithmetic means require three successful comparable observations. Missing durations are empty, not zero. Failed observations and raw outcomes remain in CSV. This report and both CSV files derive from the same immutable raw receipts; their hashes are in report.json.

Please analyze the implementation correctness of suspiciously long UI operations below, separating runner errors, synchronous UI work, SQL/SMB latency and codec calls. Inclusive durations overlap and must not be summed; the remainder is not exclusive WPF time.

| Action | Document | Outcomes | Successful mean ms | Observed mean ms |
|---|---|---|---:|---:|
| physical-final-frame-identity | 122 | MISSING |  |  |
| document-close | 122 | MISSING |  |  |
| primary-close | stand | MISSING |  |  |
| preview-mouse-resize-release-cancel | 122 | ERROR |  |  |
| startup | stand | PASS |  |  |
| startup-news-close | stand | PASS |  |  |
| physical-window-placement | 122 | PASS |  |  |
