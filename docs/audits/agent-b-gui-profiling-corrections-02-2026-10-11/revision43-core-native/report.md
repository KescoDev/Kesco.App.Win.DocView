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
| temporary-convert-reopen-content | 124 | PASS;PASS;PASS | 8159.4861 | 8159.4861 |
| temporary-convert-reopen-content | 125 | PASS;PASS;PASS | 6177.1872 | 6177.1872 |
| startup | stand | PASS;PASS;PASS | 4781.0369 | 4781.0369 |
| search-by-id-draft-cancel | stand | PASS;PASS;PASS | 3856.08106666667 | 3856.08106666667 |
| editor-print-chooser-cancel | 124 | PASS;PASS;PASS | 2463.3856 | 2463.3856 |
| settings-read-cancel | Menu.DocumentLoadSettings | PASS;PASS;PASS | 2190.9814 | 2190.9814 |
| editor-return | 124 | PASS;PASS;PASS | 2181.59943333333 | 2181.59943333333 |
| main-panel-width-resize-restore | stand | PASS;PASS;PASS | 2117.2054 | 2117.2054 |
| editor-return | 125 | PASS;PASS;PASS | 2112.30356666667 | 2112.30356666667 |
| document-reopen-after-cancel | 124 | PASS;PASS;PASS | 2056.0888 | 2056.0888 |
| settings-read-cancel | Menu.LinkSettings | PASS;PASS;PASS | 2003.13506666667 | 2003.13506666667 |
| editor-download-chooser-cancel | 125 | PASS;PASS;PASS | 1991.59963333333 | 1991.59963333333 |
| document-reopen-after-cancel | 125 | PASS;PASS;PASS | 1933.1766 | 1933.1766 |
| editor-print-chooser-cancel | 125 | PASS;PASS;PASS | 1913.8419 | 1913.8419 |
| search-open-cancel | stand | PASS;PASS;PASS | 1848.2278 | 1848.2278 |
| settings-read-cancel | Menu.Language | PASS;PASS;PASS | 1751.31506666667 | 1751.31506666667 |
| last-page | 124 | PASS;PASS;PASS | 1736.51096666667 | 1736.51096666667 |
| window-size | 125 | PASS;PASS;PASS | 1724.65123333333 | 1724.65123333333 |
| window-size | 124 | PASS;PASS;PASS | 1630.1111 | 1630.1111 |
| main-drag-reopen-owned-document | stand | PASS;PASS;PASS | 1620.1993 | 1620.1993 |
| properties-read-cancel | 125 | PASS;PASS;PASS | 1501.59693333333 | 1501.59693333333 |
| open | 124 | PASS;PASS;PASS | 1486.04483333333 | 1486.04483333333 |
| editor-download-chooser-cancel | 124 | PASS;PASS;PASS | 1427.5365 | 1427.5365 |
| main-panel-height-resize-restore | stand | PASS;PASS;PASS | 1304.82036666667 | 1304.82036666667 |
| properties-read-cancel | 124 | PASS;PASS;PASS | 1285.90663333333 | 1285.90663333333 |
| rotate-restore | 124 | PASS;PASS;PASS | 1140.40483333333 | 1140.40483333333 |
| startup-news-close | stand | PASS;PASS;PASS | 1051.9439 | 1051.9439 |
| rotate-restore | 125 | PASS;PASS;PASS | 828.815266666667 | 828.815266666667 |
| editor-open | 125 | PASS;PASS;PASS | 797.787833333333 | 797.787833333333 |
| editor-open | 124 | PASS;PASS;PASS | 694.865066666667 | 694.865066666667 |
| main-drag-close-owned-document | stand | PASS;PASS;PASS | 614.817133333333 | 614.817133333333 |
| zoom-in | 124 | PASS;PASS;PASS | 390.251833333333 | 390.251833333333 |
| primary-close | stand | PASS;PASS;PASS | 333.433566666667 | 333.433566666667 |
| editor-flip-undo-redo | 124 | PASS;PASS;PASS | 309.874366666667 | 309.874366666667 |
| zoom-in | 125 | PASS;PASS;PASS | 304.4885 | 304.4885 |
| editor-flip-undo-redo | 125 | PASS;PASS;PASS | 294.414133333333 | 294.414133333333 |
| zoom-out | 124 | PASS;PASS;PASS | 293.759266666667 | 293.759266666667 |
| middle-page | 124 | PASS;PASS;PASS | 275.9735 | 275.9735 |
| zoom-out | 125 | PASS;PASS;PASS | 261.207966666667 | 261.207966666667 |
| middle-page | 125 | PASS;PASS;PASS | 249.4054 | 249.4054 |
| editor-color-change-undo | 124 | PASS;PASS;PASS | 243.1765 | 243.1765 |
| thumbnail-grid-width-reflow-scroll-restore | 124 | PASS;PASS;PASS | 231.586533333333 | 231.586533333333 |
| thumbnail-grid-width-reflow-scroll-restore | 125 | PASS;PASS;PASS | 231.2202 | 231.2202 |
| editor-color-change-undo | 125 | PASS;PASS;PASS | 229.548766666667 | 229.548766666667 |
| thumbnails-scroll | 125 | PASS;PASS;PASS | 210.5798 | 210.5798 |
| viewport-resize-restore | 124 | PASS;PASS;PASS | 206.9857 | 206.9857 |
| last-page | 125 | PASS;PASS;PASS | 203.7248 | 203.7248 |
| viewport-resize-restore | 125 | PASS;PASS;PASS | 178.762733333333 | 178.762733333333 |
| thumbnails-scroll | 124 | PASS;PASS;PASS | 149.208733333333 | 149.208733333333 |
| first-page | 125 | PASS;PASS;PASS | 88.4239666666667 | 88.4239666666667 |
| first-page | 124 | PASS;PASS;PASS | 84.6732 | 84.6732 |
| close-during-page-load | 124 | PASS;PASS;PASS | 76.5597333333333 | 76.5597333333333 |
| close-during-page-load | 125 | PASS;PASS;PASS | 71.8840333333333 | 71.8840333333333 |
| document-close | 124 | PASS;PASS;PASS | 51.1831666666667 | 51.1831666666667 |
| document-close | 125 | PASS;PASS;PASS | 49.2122333333333 | 49.2122333333333 |
| editor-page-selection | 124 | PASS;PASS;PASS | 47.0188 | 47.0188 |
| editor-page-selection | 125 | PASS;PASS;PASS | 46.0657 | 46.0657 |
