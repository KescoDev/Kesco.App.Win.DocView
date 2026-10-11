# GUI correction profiling receipt

Status: THREE_COMPLETE_REQUIRED_ROUTES_PASSED. Backend comparison: NOT_ACCEPTED_WITHOUT_PINNED_PAIR_AND_CORRELATED_GUI_IDENTITY.
Declared module: CoreGui. Its metrics do not replace missing required actions in the original full scenario.
Source: 8ddc8aa09a3b87a355f65acb995b1d7df30431ee; tree: 4d8e3d180ad6918e867795586703248431570fb4; runner assembly SHA256: 713801981FA40239BBAA6B106EFD3019BFB4EBEF8EFF772DD37CF02E5ECA203E.

Run 1: PASS=57; missing=0; comparable=True; all required passed=True.
Run 2: PASS=57; missing=0; comparable=True; all required passed=True.
Run 3: PASS=57; missing=0; comparable=True; all required passed=True.

Arithmetic means require three successful comparable observations. Missing durations are empty, not zero. Failed observations and raw outcomes remain in CSV. This report and both CSV files derive from the same immutable raw receipts; their hashes are in report.json.

Please analyze the implementation correctness of suspiciously long UI operations below, separating runner errors, synchronous UI work, SQL/SMB latency and codec calls. Inclusive durations overlap and must not be summed; the remainder is not exclusive WPF time.

| Action | Document | Outcomes | Successful mean ms | Observed mean ms |
|---|---|---|---:|---:|
| temporary-convert-reopen-content | 124 | PASS;PASS;PASS | 6627.32856666667 | 6627.32856666667 |
| temporary-convert-reopen-content | 125 | PASS;PASS;PASS | 6369.83703333333 | 6369.83703333333 |
| startup | stand | PASS;PASS;PASS | 4883.98673333333 | 4883.98673333333 |
| window-size | 125 | PASS;PASS;PASS | 4049.68776666667 | 4049.68776666667 |
| search-by-id-draft-cancel | stand | PASS;PASS;PASS | 3987.82053333333 | 3987.82053333333 |
| settings-read-cancel | Menu.Language | PASS;PASS;PASS | 2125.12463333333 | 2125.12463333333 |
| editor-return | 124 | PASS;PASS;PASS | 2122.63786666667 | 2122.63786666667 |
| main-panel-width-resize-restore | stand | PASS;PASS;PASS | 2102.5382 | 2102.5382 |
| editor-return | 125 | PASS;PASS;PASS | 2087.426 | 2087.426 |
| settings-read-cancel | Menu.DocumentLoadSettings | PASS;PASS;PASS | 2080.80273333333 | 2080.80273333333 |
| document-reopen-after-cancel | 124 | PASS;PASS;PASS | 2014.33833333333 | 2014.33833333333 |
| document-reopen-after-cancel | 125 | PASS;PASS;PASS | 1992.6532 | 1992.6532 |
| editor-download-chooser-cancel | 125 | PASS;PASS;PASS | 1957.67733333333 | 1957.67733333333 |
| editor-print-chooser-cancel | 124 | PASS;PASS;PASS | 1936.34783333333 | 1936.34783333333 |
| editor-print-chooser-cancel | 125 | PASS;PASS;PASS | 1860.54716666667 | 1860.54716666667 |
| editor-download-chooser-cancel | 124 | PASS;PASS;PASS | 1815.63793333333 | 1815.63793333333 |
| settings-read-cancel | Menu.LinkSettings | PASS;PASS;PASS | 1779.7093 | 1779.7093 |
| search-open-cancel | stand | PASS;PASS;PASS | 1664.69613333333 | 1664.69613333333 |
| properties-read-cancel | 125 | PASS;PASS;PASS | 1623.59716666667 | 1623.59716666667 |
| window-size | 124 | PASS;PASS;PASS | 1599.73403333333 | 1599.73403333333 |
| open | 124 | PASS;PASS;PASS | 1583.0021 | 1583.0021 |
| main-drag-reopen-owned-document | stand | PASS;PASS;PASS | 1472.06483333333 | 1472.06483333333 |
| properties-read-cancel | 124 | PASS;PASS;PASS | 1372.89313333333 | 1372.89313333333 |
| main-panel-height-resize-restore | stand | PASS;PASS;PASS | 1300.78346666667 | 1300.78346666667 |
| rotate-restore | 124 | PASS;PASS;PASS | 1246.77956666667 | 1246.77956666667 |
| editor-open | 125 | PASS;PASS;PASS | 1080.57776666667 | 1080.57776666667 |
| startup-news-close | stand | PASS;PASS;PASS | 1010.60293333333 | 1010.60293333333 |
| rotate-restore | 125 | PASS;PASS;PASS | 810.7823 | 810.7823 |
| editor-flip-undo-redo | 125 | PASS;PASS;PASS | 750.8035 | 750.8035 |
| editor-open | 124 | PASS;PASS;PASS | 695.063833333333 | 695.063833333333 |
| editor-color-change-undo | 125 | PASS;PASS;PASS | 682.977766666667 | 682.977766666667 |
| main-drag-close-owned-document | stand | PASS;PASS;PASS | 652.314633333333 | 652.314633333333 |
| zoom-in | 124 | PASS;PASS;PASS | 392.403033333333 | 392.403033333333 |
| primary-close | stand | PASS;PASS;PASS | 372.301733333333 | 372.301733333333 |
| editor-flip-undo-redo | 124 | PASS;PASS;PASS | 294.027066666667 | 294.027066666667 |
| zoom-in | 125 | PASS;PASS;PASS | 275.695066666667 | 275.695066666667 |
| zoom-out | 124 | PASS;PASS;PASS | 274.9185 | 274.9185 |
| zoom-out | 125 | PASS;PASS;PASS | 252.557366666667 | 252.557366666667 |
| middle-page | 124 | PASS;PASS;PASS | 248.0956 | 248.0956 |
| thumbnail-grid-width-reflow-scroll-restore | 124 | PASS;PASS;PASS | 235.116666666667 | 235.116666666667 |
| thumbnail-grid-width-reflow-scroll-restore | 125 | PASS;PASS;PASS | 233.800433333333 | 233.800433333333 |
| last-page | 124 | PASS;PASS;PASS | 231.344866666667 | 231.344866666667 |
| editor-color-change-undo | 124 | PASS;PASS;PASS | 224.959066666667 | 224.959066666667 |
| middle-page | 125 | PASS;PASS;PASS | 224.285966666667 | 224.285966666667 |
| last-page | 125 | PASS;PASS;PASS | 212.318333333333 | 212.318333333333 |
| thumbnails-scroll | 125 | PASS;PASS;PASS | 197.457833333333 | 197.457833333333 |
| viewport-resize-restore | 124 | PASS;PASS;PASS | 178.262266666667 | 178.262266666667 |
| viewport-resize-restore | 125 | PASS;PASS;PASS | 176.283633333333 | 176.283633333333 |
| thumbnails-scroll | 124 | PASS;PASS;PASS | 145.925566666667 | 145.925566666667 |
| close-during-page-load | 125 | PASS;PASS;PASS | 88.9799666666667 | 88.9799666666667 |
| first-page | 125 | PASS;PASS;PASS | 78.8729333333333 | 78.8729333333333 |
| first-page | 124 | PASS;PASS;PASS | 75.3236666666667 | 75.3236666666667 |
| close-during-page-load | 124 | PASS;PASS;PASS | 72.1237666666667 | 72.1237666666667 |
| document-close | 125 | PASS;PASS;PASS | 49.9522333333333 | 49.9522333333333 |
| editor-page-selection | 124 | PASS;PASS;PASS | 46.4181666666667 | 46.4181666666667 |
| editor-page-selection | 125 | PASS;PASS;PASS | 44.8788666666667 | 44.8788666666667 |
| document-close | 124 | PASS;PASS;PASS | 44.4057666666667 | 44.4057666666667 |
