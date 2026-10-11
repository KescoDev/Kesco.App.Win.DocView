# GUI correction profiling receipt

Status: THREE_COMPLETE_REQUIRED_ROUTES_PASSED. Backend comparison: NOT_ACCEPTED_WITHOUT_PINNED_PAIR_AND_CORRELATED_GUI_IDENTITY.
Declared module: CoreGui. Its metrics do not replace missing required actions in the original full scenario.
Source: 6f7dde074093c17384d3c4422380e16ebbcdfd9d; tree: 48af091cc9cf57c71ad2f95dbf16f971729214ef; runner assembly SHA256: 52CD657AF99DB2B5BF01C24633B448911DD83F585D155B6F7B47035D418D7122.

Run 1: PASS=57; missing=0; comparable=True; all required passed=True.
Run 2: PASS=57; missing=0; comparable=True; all required passed=True.
Run 3: PASS=57; missing=0; comparable=True; all required passed=True.

Arithmetic means require three successful comparable observations. Missing durations are empty, not zero. Failed observations and raw outcomes remain in CSV. This report and both CSV files derive from the same immutable raw receipts; their hashes are in report.json.

Please analyze the implementation correctness of suspiciously long UI operations below, separating runner errors, synchronous UI work, SQL/SMB latency and codec calls. Inclusive durations overlap and must not be summed; the remainder is not exclusive WPF time.

| Action | Document | Outcomes | Successful mean ms | Observed mean ms |
|---|---|---|---:|---:|
| temporary-convert-reopen-content | 125 | PASS;PASS;PASS | 9610.31726666667 | 9610.31726666667 |
| temporary-convert-reopen-content | 124 | PASS;PASS;PASS | 9365.9142 | 9365.9142 |
| editor-print-chooser-cancel | 125 | PASS;PASS;PASS | 6585.3832 | 6585.3832 |
| startup | stand | PASS;PASS;PASS | 5722.5444 | 5722.5444 |
| editor-download-chooser-cancel | 125 | PASS;PASS;PASS | 5231.70703333333 | 5231.70703333333 |
| editor-download-chooser-cancel | 124 | PASS;PASS;PASS | 5090.15906666667 | 5090.15906666667 |
| editor-print-chooser-cancel | 124 | PASS;PASS;PASS | 4851.98263333333 | 4851.98263333333 |
| search-by-id-draft-cancel | stand | PASS;PASS;PASS | 3702.19273333333 | 3702.19273333333 |
| editor-return | 125 | PASS;PASS;PASS | 2052.38846666667 | 2052.38846666667 |
| editor-return | 124 | PASS;PASS;PASS | 2011.21033333333 | 2011.21033333333 |
| main-panel-width-resize-restore | stand | PASS;PASS;PASS | 1988.46863333333 | 1988.46863333333 |
| settings-read-cancel | Menu.DocumentLoadSettings | PASS;PASS;PASS | 1988.17106666667 | 1988.17106666667 |
| document-reopen-after-cancel | 125 | PASS;PASS;PASS | 1972.14796666667 | 1972.14796666667 |
| document-reopen-after-cancel | 124 | PASS;PASS;PASS | 1879.26476666667 | 1879.26476666667 |
| last-page | 125 | PASS;PASS;PASS | 1804.24023333333 | 1804.24023333333 |
| search-open-cancel | stand | PASS;PASS;PASS | 1628.7152 | 1628.7152 |
| window-size | 125 | PASS;PASS;PASS | 1591.61046666667 | 1591.61046666667 |
| window-size | 124 | PASS;PASS;PASS | 1509.04196666667 | 1509.04196666667 |
| main-drag-reopen-owned-document | stand | PASS;PASS;PASS | 1446.61873333333 | 1446.61873333333 |
| open | 124 | PASS;PASS;PASS | 1441.2429 | 1441.2429 |
| settings-read-cancel | Menu.LinkSettings | PASS;PASS;PASS | 1408.8894 | 1408.8894 |
| properties-read-cancel | 125 | PASS;PASS;PASS | 1390.96693333333 | 1390.96693333333 |
| properties-read-cancel | 124 | PASS;PASS;PASS | 1357.0229 | 1357.0229 |
| settings-read-cancel | Menu.Language | PASS;PASS;PASS | 1345.32783333333 | 1345.32783333333 |
| main-panel-height-resize-restore | stand | PASS;PASS;PASS | 1315.29433333333 | 1315.29433333333 |
| rotate-restore | 124 | PASS;PASS;PASS | 1139.3129 | 1139.3129 |
| startup-news-close | stand | PASS;PASS;PASS | 882.423966666667 | 882.423966666667 |
| rotate-restore | 125 | PASS;PASS;PASS | 823.677266666667 | 823.677266666667 |
| editor-open | 125 | PASS;PASS;PASS | 718.207466666667 | 718.207466666667 |
| editor-open | 124 | PASS;PASS;PASS | 588.516633333333 | 588.516633333333 |
| main-drag-close-owned-document | stand | PASS;PASS;PASS | 551.709833333333 | 551.709833333333 |
| zoom-in | 124 | PASS;PASS;PASS | 394.092166666667 | 394.092166666667 |
| primary-close | stand | PASS;PASS;PASS | 380.350233333333 | 380.350233333333 |
| editor-flip-undo-redo | 125 | PASS;PASS;PASS | 289.679533333333 | 289.679533333333 |
| zoom-in | 125 | PASS;PASS;PASS | 283.532733333333 | 283.532733333333 |
| zoom-out | 124 | PASS;PASS;PASS | 278.596333333333 | 278.596333333333 |
| middle-page | 124 | PASS;PASS;PASS | 242.452666666667 | 242.452666666667 |
| middle-page | 125 | PASS;PASS;PASS | 230.5641 | 230.5641 |
| editor-flip-undo-redo | 124 | PASS;PASS;PASS | 229.8269 | 229.8269 |
| last-page | 124 | PASS;PASS;PASS | 229.158633333333 | 229.158633333333 |
| zoom-out | 125 | PASS;PASS;PASS | 227.821433333333 | 227.821433333333 |
| thumbnail-grid-width-reflow-scroll-restore | 125 | PASS;PASS;PASS | 225.380166666667 | 225.380166666667 |
| thumbnail-grid-width-reflow-scroll-restore | 124 | PASS;PASS;PASS | 215.6996 | 215.6996 |
| editor-page-selection | 125 | PASS;PASS;PASS | 206.9254 | 206.9254 |
| editor-color-change-undo | 124 | PASS;PASS;PASS | 201.990633333333 | 201.990633333333 |
| editor-color-change-undo | 125 | PASS;PASS;PASS | 200.808666666667 | 200.808666666667 |
| viewport-resize-restore | 125 | PASS;PASS;PASS | 190.9631 | 190.9631 |
| editor-page-selection | 124 | PASS;PASS;PASS | 190.203533333333 | 190.203533333333 |
| viewport-resize-restore | 124 | PASS;PASS;PASS | 181.2215 | 181.2215 |
| thumbnails-scroll | 124 | PASS;PASS;PASS | 148.708466666667 | 148.708466666667 |
| thumbnails-scroll | 125 | PASS;PASS;PASS | 145.5995 | 145.5995 |
| close-during-page-load | 124 | PASS;PASS;PASS | 117.649566666667 | 117.649566666667 |
| close-during-page-load | 125 | PASS;PASS;PASS | 100.425066666667 | 100.425066666667 |
| first-page | 124 | PASS;PASS;PASS | 83.6660666666667 | 83.6660666666667 |
| first-page | 125 | PASS;PASS;PASS | 78.9627666666667 | 78.9627666666667 |
| document-close | 125 | PASS;PASS;PASS | 48.5231 | 48.5231 |
| document-close | 124 | PASS;PASS;PASS | 46.2835 | 46.2835 |
