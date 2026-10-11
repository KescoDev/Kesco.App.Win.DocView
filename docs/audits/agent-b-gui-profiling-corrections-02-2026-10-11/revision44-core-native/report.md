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
| temporary-convert-reopen-content | 125 | PASS;PASS;PASS | 10736.8522666667 | 10736.8522666667 |
| temporary-convert-reopen-content | 124 | PASS;PASS;PASS | 9274.58206666667 | 9274.58206666667 |
| editor-download-chooser-cancel | 125 | PASS;PASS;PASS | 5240.5588 | 5240.5588 |
| editor-print-chooser-cancel | 125 | PASS;PASS;PASS | 4931.83883333333 | 4931.83883333333 |
| editor-download-chooser-cancel | 124 | PASS;PASS;PASS | 4915.71203333333 | 4915.71203333333 |
| editor-print-chooser-cancel | 124 | PASS;PASS;PASS | 4761.28163333333 | 4761.28163333333 |
| startup | stand | PASS;PASS;PASS | 4703.41673333333 | 4703.41673333333 |
| search-by-id-draft-cancel | stand | PASS;PASS;PASS | 3696.06683333333 | 3696.06683333333 |
| document-reopen-after-cancel | 124 | PASS;PASS;PASS | 3152.37956666667 | 3152.37956666667 |
| main-panel-width-resize-restore | stand | PASS;PASS;PASS | 2108.194 | 2108.194 |
| editor-return | 124 | PASS;PASS;PASS | 2031.12883333333 | 2031.12883333333 |
| editor-flip-undo-redo | 124 | PASS;PASS;PASS | 2028.71923333333 | 2028.71923333333 |
| editor-return | 125 | PASS;PASS;PASS | 2021.8233 | 2021.8233 |
| document-reopen-after-cancel | 125 | PASS;PASS;PASS | 1897.43083333333 | 1897.43083333333 |
| settings-read-cancel | Menu.DocumentLoadSettings | PASS;PASS;PASS | 1782.08456666667 | 1782.08456666667 |
| search-open-cancel | stand | PASS;PASS;PASS | 1695.7588 | 1695.7588 |
| window-size | 125 | PASS;PASS;PASS | 1630.85046666667 | 1630.85046666667 |
| settings-read-cancel | Menu.LinkSettings | PASS;PASS;PASS | 1621.98273333333 | 1621.98273333333 |
| settings-read-cancel | Menu.Language | PASS;PASS;PASS | 1561.5977 | 1561.5977 |
| main-drag-reopen-owned-document | stand | PASS;PASS;PASS | 1502.7461 | 1502.7461 |
| properties-read-cancel | 125 | PASS;PASS;PASS | 1488.94663333333 | 1488.94663333333 |
| window-size | 124 | PASS;PASS;PASS | 1454.18643333333 | 1454.18643333333 |
| open | 124 | PASS;PASS;PASS | 1445.6785 | 1445.6785 |
| main-panel-height-resize-restore | stand | PASS;PASS;PASS | 1320.11226666667 | 1320.11226666667 |
| properties-read-cancel | 124 | PASS;PASS;PASS | 1286.8928 | 1286.8928 |
| rotate-restore | 124 | PASS;PASS;PASS | 1068.38193333333 | 1068.38193333333 |
| rotate-restore | 125 | PASS;PASS;PASS | 864.5547 | 864.5547 |
| editor-open | 125 | PASS;PASS;PASS | 758.093433333333 | 758.093433333333 |
| startup-news-close | stand | PASS;PASS;PASS | 666.531633333333 | 666.531633333333 |
| editor-open | 124 | PASS;PASS;PASS | 620.502433333333 | 620.502433333333 |
| main-drag-close-owned-document | stand | PASS;PASS;PASS | 592.213633333333 | 592.213633333333 |
| zoom-in | 124 | PASS;PASS;PASS | 373.947 | 373.947 |
| editor-flip-undo-redo | 125 | PASS;PASS;PASS | 350.582433333333 | 350.582433333333 |
| primary-close | stand | PASS;PASS;PASS | 321.613166666667 | 321.613166666667 |
| zoom-in | 125 | PASS;PASS;PASS | 296.306266666667 | 296.306266666667 |
| zoom-out | 124 | PASS;PASS;PASS | 284.982266666667 | 284.982266666667 |
| zoom-out | 125 | PASS;PASS;PASS | 284.761 | 284.761 |
| middle-page | 125 | PASS;PASS;PASS | 279.5578 | 279.5578 |
| middle-page | 124 | PASS;PASS;PASS | 240.062866666667 | 240.062866666667 |
| thumbnail-grid-width-reflow-scroll-restore | 125 | PASS;PASS;PASS | 231.817166666667 | 231.817166666667 |
| editor-color-change-undo | 125 | PASS;PASS;PASS | 222.092166666667 | 222.092166666667 |
| editor-page-selection | 125 | PASS;PASS;PASS | 222.066433333333 | 222.066433333333 |
| thumbnail-grid-width-reflow-scroll-restore | 124 | PASS;PASS;PASS | 213.996866666667 | 213.996866666667 |
| editor-color-change-undo | 124 | PASS;PASS;PASS | 213.992933333333 | 213.992933333333 |
| last-page | 125 | PASS;PASS;PASS | 209.2888 | 209.2888 |
| last-page | 124 | PASS;PASS;PASS | 208.881366666667 | 208.881366666667 |
| editor-page-selection | 124 | PASS;PASS;PASS | 198.542833333333 | 198.542833333333 |
| thumbnails-scroll | 125 | PASS;PASS;PASS | 195.5371 | 195.5371 |
| viewport-resize-restore | 125 | PASS;PASS;PASS | 175.746633333333 | 175.746633333333 |
| viewport-resize-restore | 124 | PASS;PASS;PASS | 172.821566666667 | 172.821566666667 |
| thumbnails-scroll | 124 | PASS;PASS;PASS | 150.221666666667 | 150.221666666667 |
| close-during-page-load | 125 | PASS;PASS;PASS | 106.079533333333 | 106.079533333333 |
| close-during-page-load | 124 | PASS;PASS;PASS | 88.6131333333333 | 88.6131333333333 |
| first-page | 125 | PASS;PASS;PASS | 85.2061333333333 | 85.2061333333333 |
| first-page | 124 | PASS;PASS;PASS | 80.1199 | 80.1199 |
| document-close | 125 | PASS;PASS;PASS | 54.8883 | 54.8883 |
| document-close | 124 | PASS;PASS;PASS | 49.5318666666667 | 49.5318666666667 |
