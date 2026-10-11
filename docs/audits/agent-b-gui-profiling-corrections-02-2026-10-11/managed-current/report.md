# GUI correction profiling receipt

Status: INCOMPLETE_OR_FAILED_RETAINED. Backend comparison: NOT_ACCEPTED_WITHOUT_PINNED_PAIR_AND_CORRELATED_GUI_IDENTITY.
Source: 8ddc8aa09a3b87a355f65acb995b1d7df30431ee; tree: 4d8e3d180ad6918e867795586703248431570fb4; runner assembly SHA256: 1CFE1D66EFBEDDC97FD611C0834F45C031991E9BECA6C255668DD6064BED9200.

Run 1: PASS=253, TIMEOUT=16, ERROR=9; missing=0; comparable=True; all required passed=False.
Run 2: PASS=250, ERROR=13, TIMEOUT=15; missing=0; comparable=True; all required passed=False.
Run 3: PASS=89, ERROR=5, TIMEOUT=3; missing=181; comparable=False; all required passed=False.

Arithmetic means require three successful comparable observations. Missing durations are empty, not zero. Failed observations and raw outcomes remain in CSV. This report and both CSV files derive from the same immutable raw receipts; their hashes are in report.json.

Please analyze the implementation correctness of suspiciously long UI operations below, separating runner errors, synchronous UI work, SQL/SMB latency and codec calls. Inclusive durations overlap and must not be summed; the remainder is not exclusive WPF time.

| Action | Document | Outcomes | Successful mean ms | Observed mean ms |
|---|---|---|---:|---:|
| editor-mouse-resize-release-cancel | 123 | TIMEOUT;TIMEOUT;TIMEOUT |  | 14370.9838666667 |
| editor-mouse-resize-release-cancel | 124 | TIMEOUT;TIMEOUT;TIMEOUT |  | 14296.6196333333 |
| editor-mouse-resize-release-cancel | 119 | TIMEOUT;TIMEOUT;PASS |  | 11628.2147 |
| preview-mouse-resize-release-cancel | 123 | TIMEOUT;TIMEOUT;ERROR |  | 11487.6795 |
| preview-mouse-resize-release-cancel | 121 | TIMEOUT;ERROR;ERROR |  | 10438.7731333333 |
| thumbnail-grid-width-reflow-scroll-restore | 119 | PASS;PASS;PASS |  | 9800.814 |
| preview-mouse-resize-release-cancel | 124 | ERROR;ERROR;TIMEOUT |  | 8892.9483 |
| preview-mouse-resize-release-cancel | 119 | TIMEOUT;ERROR;ERROR |  | 8505.25003333333 |
| temporary-convert-reopen-content | 123 | ERROR;ERROR;ERROR |  | 8135.13776666667 |
| temporary-convert-reopen-content | 119 | ERROR;ERROR;ERROR |  | 8085.55676666667 |
| temporary-convert-reopen-content | 124 | PASS;PASS;PASS |  | 6822.142 |
| startup | stand | PASS;PASS;PASS |  | 5369.59523333333 |
| search-by-id-draft-cancel | stand | PASS;PASS;PASS |  | 4515.61283333333 |
| main-panel-mouse-width | stand | PASS;PASS;PASS |  | 3827.28656666667 |
| main-panel-mouse-height | stand | PASS;PASS;PASS |  | 3398.49556666667 |
| editor-print-chooser-cancel | 119 | PASS;PASS;PASS |  | 3316.18833333333 |
| editor-return | 119 | PASS;PASS;PASS |  | 2474.91196666667 |
| folder-navigation | Folder.4.0 | PASS;PASS;PASS |  | 2472.43186666667 |
| document-reopen-after-cancel | 119 | PASS;PASS;PASS |  | 2228.99593333333 |
| editor-return | 124 | PASS;PASS;PASS |  | 2190.501 |
| editor-return | 123 | PASS;PASS;PASS |  | 2172.2987 |
| document-frame-mouse-resize | 123 | PASS;PASS;PASS |  | 2118.7511 |
| document-frame-mouse-resize | 119 | PASS;PASS;PASS |  | 2108.18726666667 |
| document-reopen-after-cancel | 124 | PASS;PASS;PASS |  | 2099.087 |
| editor-download-chooser-cancel | 119 | PASS;PASS;PASS |  | 2093.74113333333 |
| document-frame-mouse-resize | 124 | PASS;PASS;PASS |  | 2093.0737 |
| main-frame-mouse-resize | stand | PASS;PASS;PASS |  | 2059.11726666667 |
| document-reopen-after-cancel | 123 | PASS;PASS;PASS |  | 2049.65366666667 |
| editor-print-chooser-cancel | 123 | PASS;PASS;PASS |  | 1987.95963333333 |
| folder-navigation | Folder.4.0 | PASS;PASS;PASS |  | 1977.02903333333 |
| settings-read-cancel | Menu.Language | PASS;PASS;PASS |  | 1973.04133333333 |
| editor-download-chooser-cancel | 123 | PASS;PASS;PASS |  | 1939.2958 |
| editor-print-chooser-cancel | 124 | PASS;PASS;PASS |  | 1902.67973333333 |
| settings-read-cancel | Menu.DocumentLoadSettings | PASS;PASS;PASS |  | 1872.8894 |
| window-size | 119 | PASS;PASS;PASS |  | 1841.16546666667 |
| settings-read-cancel | Menu.LinkSettings | PASS;PASS;PASS |  | 1839.8877 |
| window-size | 123 | PASS;PASS;PASS |  | 1812.0192 |
| editor-download-chooser-cancel | 124 | PASS;PASS;PASS |  | 1796.34193333333 |
| window-size | 124 | PASS;PASS;PASS |  | 1789.98383333333 |
| open | 124 | PASS;PASS;PASS |  | 1772.12443333333 |
| properties-read-cancel | 123 | PASS;PASS;PASS |  | 1759.10693333333 |
| search-open-cancel | stand | PASS;PASS;PASS |  | 1748.5094 |
| main-panel-width-resize-restore | stand | PASS;PASS;PASS |  | 1738.0029 |
| main-drag-reopen-owned-document | stand | PASS;PASS;PASS |  | 1731.7788 |
| properties-read-cancel | 119 | PASS;PASS;PASS |  | 1674.45873333333 |
| window-size | 121 | PASS;PASS;PASS |  | 1670.40696666667 |
| open | 123 | PASS;PASS;PASS |  | 1651.31326666667 |
| open | 121 | PASS;PASS;PASS |  | 1525.51993333333 |
| editor-open | 119 | PASS;PASS;PASS |  | 1508.09716666667 |
| properties-read-cancel | 124 | PASS;PASS;PASS |  | 1499.96173333333 |
| startup-news-close | stand | PASS;PASS;PASS |  | 1390.45306666667 |
| rotate-restore | 123 | PASS;PASS;PASS |  | 1342.47423333333 |
| main-panel-height-resize-restore | stand | PASS;PASS;PASS |  | 1322.4432 |
| rotate-restore | 124 | PASS;PASS;PASS |  | 1255.2529 |
| folder-navigation | Folder.4.4665 | PASS;PASS;PASS |  | 1144.57643333333 |
| rotate-restore | 119 | PASS;PASS;PASS |  | 1140.8679 |
| thumbnails-scroll | 119 | PASS;PASS;PASS |  | 1043.61566666667 |
| main-drag-close-owned-document | stand | PASS;PASS;PASS |  | 733.5252 |
| editor-open | 123 | PASS;PASS;PASS |  | 702.838666666667 |
| editor-open | 124 | PASS;PASS;PASS |  | 700.495666666667 |
| zoom-in | 119 | PASS;PASS;PASS |  | 453.217733333333 |
| zoom-in | 123 | PASS;PASS;PASS |  | 393.562 |
| zoom-in | 124 | PASS;PASS;PASS |  | 381.5411 |
| editor-flip-undo-redo | 119 | PASS;PASS;PASS |  | 345.6567 |
| zoom-out | 123 | PASS;PASS;PASS |  | 325.466633333333 |
| middle-page | 123 | PASS;PASS;PASS |  | 324.339333333333 |
| middle-page | 119 | PASS;PASS;PASS |  | 319.661 |
| zoom-out | 119 | PASS;PASS;PASS |  | 304.030266666667 |
| editor-flip-undo-redo | 123 | PASS;PASS;PASS |  | 299.855933333333 |
| last-page | 123 | PASS;PASS;PASS |  | 298.625266666667 |
| first-page | 119 | PASS;PASS;PASS |  | 292.957966666667 |
| last-page | 119 | PASS;PASS;PASS |  | 292.0711 |
| editor-flip-undo-redo | 124 | PASS;PASS;PASS |  | 286.791666666667 |
| zoom-out | 124 | PASS;PASS;PASS |  | 278.776233333333 |
| editor-color-change-undo | 119 | PASS;PASS;PASS |  | 268.9368 |
| editor-color-change-undo | 123 | PASS;PASS;PASS |  | 250.6181 |
| editor-color-change-undo | 124 | PASS;PASS;PASS |  | 236.846466666667 |
| middle-page | 124 | PASS;PASS;PASS |  | 235.425866666667 |
| thumbnail-grid-width-reflow-scroll-restore | 124 | PASS;PASS;PASS |  | 221.9614 |
| last-page | 124 | PASS;PASS;PASS |  | 217.028166666667 |
| thumbnail-grid-width-reflow-scroll-restore | 123 | PASS;PASS;PASS |  | 209.047133333333 |
| viewport-resize-restore | 119 | PASS;PASS;PASS |  | 206.9468 |
| viewport-resize-restore | 123 | PASS;PASS;PASS |  | 193.829566666667 |
| viewport-resize-restore | 124 | PASS;PASS;PASS |  | 171.901233333333 |
| thumbnails-scroll | 124 | PASS;PASS;PASS |  | 151.324 |
| close-during-page-load | 119 | PASS;PASS;PASS |  | 124.116833333333 |
| thumbnails-scroll | 123 | PASS;PASS;PASS |  | 123.957266666667 |
| close-during-page-load | 124 | PASS;PASS;PASS |  | 92.0721666666667 |
| close-during-page-load | 123 | PASS;PASS;PASS |  | 85.4601666666667 |
| first-page | 123 | PASS;PASS;PASS |  | 79.9134666666667 |
| first-page | 124 | PASS;PASS;PASS |  | 78.3225666666667 |
| document-close | 119 | PASS;PASS;PASS |  | 48.9864 |
| editor-page-selection | 119 | PASS;PASS;PASS |  | 48.8362666666667 |
| document-close | 124 | PASS;PASS;PASS |  | 47.5269666666667 |
| document-close | 123 | PASS;PASS;PASS |  | 47.3819666666667 |
| editor-page-selection | 123 | PASS;PASS;PASS |  | 45.1593666666667 |
| editor-page-selection | 124 | PASS;PASS;PASS |  | 44.7579 |
| temporary-convert-reopen-content | 37316 | PASS;PASS;MISSING |  |  |
| editor-download-chooser-cancel | 37316 | PASS;PASS;MISSING |  |  |
| editor-print-chooser-cancel | 37316 | PASS;PASS;MISSING |  |  |
| close-during-page-load | 37316 | PASS;PASS;MISSING |  |  |
| editor-return | 37316 | PASS;PASS;MISSING |  |  |
| editor-color-change-undo | 37316 | PASS;PASS;MISSING |  |  |
| editor-open | 37316 | PASS;PASS;MISSING |  |  |
| thumbnail-grid-width-reflow-scroll-restore | 37316 | PASS;PASS;MISSING |  |  |
| editor-mouse-resize-release-cancel | 37316 | TIMEOUT;TIMEOUT;MISSING |  |  |
| editor-flip-undo-redo | 37316 | PASS;PASS;MISSING |  |  |
| editor-page-selection | 37316 | PASS;PASS;MISSING |  |  |
| viewport-resize-restore | 37317 | PASS;PASS;MISSING |  |  |
| properties-read-cancel | 37317 | PASS;PASS;MISSING |  |  |
| last-page | 37317 | PASS;PASS;MISSING |  |  |
| first-page | 37317 | PASS;PASS;MISSING |  |  |
| middle-page | 37317 | PASS;PASS;MISSING |  |  |
| document-frame-mouse-resize | 37317 | PASS;PASS;MISSING |  |  |
| document-close | 37316 | PASS;PASS;MISSING |  |  |
| document-reopen-after-cancel | 37316 | PASS;PASS;MISSING |  |  |
| open | 37317 | PASS;PASS;MISSING |  |  |
| preview-mouse-resize-release-cancel | 37317 | TIMEOUT;ERROR;MISSING |  |  |
| window-size | 37317 | PASS;PASS;MISSING |  |  |
| thumbnails-scroll | 37316 | PASS;PASS;MISSING |  |  |
| close-during-page-load | 37315 | PASS;PASS;MISSING |  |  |
| editor-return | 37315 | PASS;PASS;MISSING |  |  |
| document-reopen-after-cancel | 37315 | PASS;PASS;MISSING |  |  |
| open | 37316 | PASS;PASS;MISSING |  |  |
| document-close | 37315 | PASS;PASS;MISSING |  |  |
| editor-print-chooser-cancel | 37315 | PASS;PASS;MISSING |  |  |
| editor-flip-undo-redo | 37315 | PASS;PASS;MISSING |  |  |
| editor-page-selection | 37315 | PASS;PASS;MISSING |  |  |
| editor-color-change-undo | 37315 | PASS;PASS;MISSING |  |  |
| temporary-convert-reopen-content | 37315 | ERROR;ERROR;MISSING |  |  |
| editor-download-chooser-cancel | 37315 | PASS;PASS;MISSING |  |  |
| first-page | 37316 | PASS;PASS;MISSING |  |  |
| middle-page | 37316 | PASS;PASS;MISSING |  |  |
| zoom-in | 37316 | PASS;PASS;MISSING |  |  |
| rotate-restore | 37316 | PASS;PASS;MISSING |  |  |
| zoom-out | 37316 | PASS;PASS;MISSING |  |  |
| last-page | 37316 | PASS;PASS;MISSING |  |  |
| preview-mouse-resize-release-cancel | 37316 | ERROR;TIMEOUT;MISSING |  |  |
| window-size | 37316 | PASS;PASS;MISSING |  |  |
| document-frame-mouse-resize | 37316 | PASS;PASS;MISSING |  |  |
| viewport-resize-restore | 37316 | PASS;PASS;MISSING |  |  |
| properties-read-cancel | 37316 | PASS;PASS;MISSING |  |  |
| thumbnail-grid-width-reflow-scroll-restore | 122 | PASS;PASS;MISSING |  |  |
| thumbnails-scroll | 122 | PASS;PASS;MISSING |  |  |
| editor-open | 122 | PASS;PASS;MISSING |  |  |
| editor-page-selection | 122 | PASS;PASS;MISSING |  |  |
| editor-mouse-resize-release-cancel | 122 | TIMEOUT;TIMEOUT;MISSING |  |  |
| rotate-restore | 122 | PASS;PASS;MISSING |  |  |
| middle-page | 122 | PASS;PASS;MISSING |  |  |
| last-page | 122 | PASS;PASS;MISSING |  |  |
| first-page | 122 | PASS;PASS;MISSING |  |  |
| zoom-out | 122 | PASS;PASS;MISSING |  |  |
| zoom-in | 122 | PASS;PASS;MISSING |  |  |
| document-reopen-after-cancel | 122 | PASS;PASS;MISSING |  |  |
| close-during-page-load | 122 | PASS;PASS;MISSING |  |  |
| document-close | 122 | PASS;PASS;MISSING |  |  |
| primary-close | stand | PASS;PASS;MISSING |  |  |
| invalid-source-refusal | 120 | PASS;PASS;MISSING |  |  |
| editor-return | 122 | PASS;PASS;MISSING |  |  |
| editor-color-change-undo | 122 | PASS;PASS;MISSING |  |  |
| editor-flip-undo-redo | 122 | PASS;PASS;MISSING |  |  |
| editor-download-chooser-cancel | 122 | PASS;PASS;MISSING |  |  |
| editor-print-chooser-cancel | 122 | PASS;PASS;MISSING |  |  |
| temporary-convert-reopen-content | 122 | ERROR;ERROR;MISSING |  |  |
| viewport-resize-restore | 122 | PASS;PASS;MISSING |  |  |
| editor-page-selection | 37317 | PASS;PASS;MISSING |  |  |
| editor-mouse-resize-release-cancel | 37317 | TIMEOUT;TIMEOUT;MISSING |  |  |
| editor-flip-undo-redo | 37317 | PASS;PASS;MISSING |  |  |
| editor-download-chooser-cancel | 37317 | PASS;PASS;MISSING |  |  |
| editor-color-change-undo | 37317 | PASS;PASS;MISSING |  |  |
| editor-open | 37317 | PASS;PASS;MISSING |  |  |
| zoom-out | 37317 | PASS;PASS;MISSING |  |  |
| zoom-in | 37317 | PASS;PASS;MISSING |  |  |
| rotate-restore | 37317 | PASS;PASS;MISSING |  |  |
| thumbnail-grid-width-reflow-scroll-restore | 37317 | PASS;PASS;MISSING |  |  |
| thumbnails-scroll | 37317 | PASS;PASS;MISSING |  |  |
| window-size | 122 | PASS;PASS;MISSING |  |  |
| open | 122 | PASS;PASS;MISSING |  |  |
| preview-mouse-resize-release-cancel | 122 | ERROR;ERROR;MISSING |  |  |
| properties-read-cancel | 122 | PASS;PASS;MISSING |  |  |
| document-frame-mouse-resize | 122 | PASS;PASS;MISSING |  |  |
| document-close | 37317 | PASS;PASS;MISSING |  |  |
| editor-print-chooser-cancel | 37317 | PASS;PASS;MISSING |  |  |
| temporary-convert-reopen-content | 37317 | PASS;PASS;MISSING |  |  |
| editor-return | 37317 | PASS;PASS;MISSING |  |  |
| document-reopen-after-cancel | 37317 | PASS;PASS;MISSING |  |  |
| close-during-page-load | 37317 | PASS;PASS;MISSING |  |  |
| editor-mouse-resize-release-cancel | 37315 | TIMEOUT;TIMEOUT;MISSING |  |  |
| middle-page | 125 | PASS;PASS;MISSING |  |  |
| last-page | 125 | PASS;PASS;MISSING |  |  |
| first-page | 125 | PASS;PASS;MISSING |  |  |
| zoom-out | 125 | PASS;PASS;MISSING |  |  |
| zoom-in | 125 | PASS;PASS;MISSING |  |  |
| viewport-resize-restore | 125 | PASS;TIMEOUT;MISSING |  |  |
| window-size | 125 | PASS;PASS;MISSING |  |  |
| open | 125 | PASS;PASS;MISSING |  |  |
| preview-mouse-resize-release-cancel | 125 | TIMEOUT;ERROR;MISSING |  |  |
| properties-read-cancel | 125 | PASS;PASS;MISSING |  |  |
| document-frame-mouse-resize | 125 | PASS;TIMEOUT;MISSING |  |  |
| editor-color-change-undo | 125 | PASS;PASS;MISSING |  |  |
| editor-flip-undo-redo | 125 | PASS;PASS;MISSING |  |  |
| editor-download-chooser-cancel | 125 | PASS;PASS;MISSING |  |  |
| editor-print-chooser-cancel | 125 | PASS;PASS;MISSING |  |  |
| temporary-convert-reopen-content | 125 | PASS;PASS;MISSING |  |  |
| editor-page-selection | 125 | PASS;PASS;MISSING |  |  |
| thumbnails-scroll | 125 | PASS;PASS;MISSING |  |  |
| rotate-restore | 125 | PASS;PASS;MISSING |  |  |
| thumbnail-grid-width-reflow-scroll-restore | 125 | PASS;PASS;MISSING |  |  |
| editor-mouse-resize-release-cancel | 125 | TIMEOUT;TIMEOUT;MISSING |  |  |
| editor-open | 125 | PASS;PASS;MISSING |  |  |
| document-close | 121 | PASS;PASS;MISSING |  |  |
| zoom-out | 121 | PASS;PASS;MISSING |  |  |
| zoom-in | 121 | PASS;PASS;MISSING |  |  |
| rotate-restore | 121 | PASS;PASS;MISSING |  |  |
| thumbnail-grid-width-reflow-scroll-restore | 121 | PASS;PASS;MISSING |  |  |
| thumbnails-scroll | 121 | PASS;PASS;MISSING |  |  |
| first-page | 121 | PASS;PASS;MISSING |  |  |
| properties-read-cancel | 121 | PASS;PASS;MISSING |  |  |
| document-frame-mouse-resize | 121 | PASS;PASS;MISSING |  |  |
| viewport-resize-restore | 121 | PASS;PASS;MISSING |  |  |
| middle-page | 121 | PASS;PASS;MISSING |  |  |
| last-page | 121 | PASS;PASS;MISSING |  |  |
| editor-print-chooser-cancel | 121 | PASS;PASS;MISSING |  |  |
| temporary-convert-reopen-content | 121 | ERROR;ERROR;MISSING |  |  |
| editor-return | 121 | PASS;PASS;MISSING |  |  |
| document-reopen-after-cancel | 121 | PASS;PASS;MISSING |  |  |
| close-during-page-load | 121 | PASS;PASS;MISSING |  |  |
| editor-download-chooser-cancel | 121 | PASS;PASS;MISSING |  |  |
| editor-mouse-resize-release-cancel | 121 | TIMEOUT;TIMEOUT;MISSING |  |  |
| editor-open | 121 | PASS;PASS;MISSING |  |  |
| editor-page-selection | 121 | PASS;PASS;MISSING |  |  |
| editor-color-change-undo | 121 | PASS;PASS;MISSING |  |  |
| editor-flip-undo-redo | 121 | PASS;PASS;MISSING |  |  |
| open | 37315 | PASS;PASS;MISSING |  |  |
| document-close | 37314 | PASS;PASS;MISSING |  |  |
| window-size | 37315 | PASS;PASS;MISSING |  |  |
| document-frame-mouse-resize | 37315 | PASS;PASS;MISSING |  |  |
| preview-mouse-resize-release-cancel | 37315 | TIMEOUT;TIMEOUT;MISSING |  |  |
| document-reopen-after-cancel | 37314 | PASS;PASS;MISSING |  |  |
| temporary-convert-reopen-content | 37314 | ERROR;ERROR;MISSING |  |  |
| editor-download-chooser-cancel | 37314 | PASS;PASS;MISSING |  |  |
| editor-print-chooser-cancel | 37314 | PASS;PASS;MISSING |  |  |
| close-during-page-load | 37314 | PASS;PASS;MISSING |  |  |
| editor-return | 37314 | PASS;PASS;MISSING |  |  |
| rotate-restore | 37315 | PASS;PASS;MISSING |  |  |
| zoom-out | 37315 | PASS;PASS;MISSING |  |  |
| thumbnails-scroll | 37315 | PASS;PASS;MISSING |  |  |
| editor-open | 37315 | PASS;PASS;MISSING |  |  |
| thumbnail-grid-width-reflow-scroll-restore | 37315 | PASS;PASS;MISSING |  |  |
| zoom-in | 37315 | PASS;PASS;MISSING |  |  |
| viewport-resize-restore | 37315 | PASS;PASS;MISSING |  |  |
| properties-read-cancel | 37315 | PASS;PASS;MISSING |  |  |
| last-page | 37315 | PASS;PASS;MISSING |  |  |
| first-page | 37315 | PASS;PASS;MISSING |  |  |
| middle-page | 37315 | PASS;PASS;MISSING |  |  |
| editor-color-change-undo | 37314 | PASS;PASS;MISSING |  |  |
| document-frame-mouse-resize | 37314 | PASS;PASS;MISSING |  |  |
| preview-mouse-resize-release-cancel | 37314 | TIMEOUT;ERROR;MISSING |  |  |
| properties-read-cancel | 37314 | PASS;PASS;MISSING |  |  |
| last-page | 37314 | PASS;PASS;MISSING |  |  |
| viewport-resize-restore | 37314 | PASS;PASS;MISSING |  |  |
| window-size | 37314 | PASS;PASS;MISSING |  |  |
| close-during-page-load | 125 | PASS;PASS;MISSING |  |  |
| editor-return | 125 | PASS;PASS;MISSING |  |  |
| document-reopen-after-cancel | 125 | PASS;PASS;MISSING |  |  |
| open | 37314 | PASS;PASS;MISSING |  |  |
| document-close | 125 | PASS;PASS;MISSING |  |  |
| editor-open | 37314 | PASS;PASS;MISSING |  |  |
| thumbnail-grid-width-reflow-scroll-restore | 37314 | PASS;PASS;MISSING |  |  |
| editor-mouse-resize-release-cancel | 37314 | PASS;TIMEOUT;MISSING |  |  |
| editor-flip-undo-redo | 37314 | PASS;PASS;MISSING |  |  |
| editor-page-selection | 37314 | PASS;PASS;MISSING |  |  |
| thumbnails-scroll | 37314 | PASS;PASS;MISSING |  |  |
| first-page | 37314 | PASS;PASS;MISSING |  |  |
| middle-page | 37314 | PASS;PASS;MISSING |  |  |
| zoom-in | 37314 | PASS;PASS;MISSING |  |  |
| rotate-restore | 37314 | PASS;PASS;MISSING |  |  |
| zoom-out | 37314 | PASS;PASS;MISSING |  |  |
