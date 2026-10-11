# GUI correction profiling receipt

Status: INCOMPLETE_OR_FAILED_RETAINED. Backend comparison: NOT_ACCEPTED_WITHOUT_PINNED_PAIR_AND_CORRELATED_GUI_IDENTITY.
Source: 8ddc8aa09a3b87a355f65acb995b1d7df30431ee; tree: 4d8e3d180ad6918e867795586703248431570fb4; runner assembly SHA256: 1CFE1D66EFBEDDC97FD611C0834F45C031991E9BECA6C255668DD6064BED9200.

Run 1: PASS=252, TIMEOUT=20, ERROR=6; missing=0; comparable=True; all required passed=False.
Run 2: PASS=252, TIMEOUT=20, ERROR=6; missing=0; comparable=True; all required passed=False.
Run 3: PASS=252, TIMEOUT=20, ERROR=6; missing=0; comparable=True; all required passed=False.

Arithmetic means require three successful comparable observations. Missing durations are empty, not zero. Failed observations and raw outcomes remain in CSV. This report and both CSV files derive from the same immutable raw receipts; their hashes are in report.json.

Please analyze the implementation correctness of suspiciously long UI operations below, separating runner errors, synchronous UI work, SQL/SMB latency and codec calls. Inclusive durations overlap and must not be summed; the remainder is not exclusive WPF time.

| Action | Document | Outcomes | Successful mean ms | Observed mean ms |
|---|---|---|---:|---:|
| temporary-convert-reopen-content | 37316 | PASS;PASS;PASS | 18173.0409666667 | 18173.0409666667 |
| editor-mouse-resize-release-cancel | 125 | TIMEOUT;TIMEOUT;TIMEOUT |  | 13870.2998666667 |
| temporary-convert-reopen-content | 37317 | PASS;PASS;PASS | 13802.0884666667 | 13802.0884666667 |
| editor-mouse-resize-release-cancel | 37315 | TIMEOUT;TIMEOUT;TIMEOUT |  | 13780.5908666667 |
| editor-mouse-resize-release-cancel | 122 | TIMEOUT;TIMEOUT;TIMEOUT |  | 13424.5855333333 |
| preview-mouse-resize-release-cancel | 37316 | TIMEOUT;TIMEOUT;TIMEOUT |  | 13183.0642333333 |
| preview-mouse-resize-release-cancel | 122 | TIMEOUT;TIMEOUT;TIMEOUT |  | 13063.2830666667 |
| preview-mouse-resize-release-cancel | 124 | TIMEOUT;TIMEOUT;TIMEOUT |  | 12920.0484666667 |
| preview-mouse-resize-release-cancel | 125 | TIMEOUT;TIMEOUT;TIMEOUT |  | 12889.0707666667 |
| editor-mouse-resize-release-cancel | 37314 | TIMEOUT;TIMEOUT;TIMEOUT |  | 12883.3306 |
| editor-mouse-resize-release-cancel | 119 | TIMEOUT;TIMEOUT;TIMEOUT |  | 12883.1354 |
| preview-mouse-resize-release-cancel | 37317 | TIMEOUT;TIMEOUT;TIMEOUT |  | 12878.8992 |
| preview-mouse-resize-release-cancel | 37315 | TIMEOUT;TIMEOUT;TIMEOUT |  | 12869.5927333333 |
| editor-mouse-resize-release-cancel | 37316 | TIMEOUT;TIMEOUT;TIMEOUT |  | 12862.0231333333 |
| editor-mouse-resize-release-cancel | 123 | TIMEOUT;TIMEOUT;TIMEOUT |  | 12794.3579 |
| editor-mouse-resize-release-cancel | 37317 | TIMEOUT;TIMEOUT;TIMEOUT |  | 12702.7725 |
| preview-mouse-resize-release-cancel | 37314 | TIMEOUT;TIMEOUT;TIMEOUT |  | 12695.3673666667 |
| editor-mouse-resize-release-cancel | 121 | TIMEOUT;TIMEOUT;TIMEOUT |  | 12661.62 |
| editor-mouse-resize-release-cancel | 124 | TIMEOUT;TIMEOUT;TIMEOUT |  | 12655.3457 |
| preview-mouse-resize-release-cancel | 121 | TIMEOUT;TIMEOUT;TIMEOUT |  | 12609.1427333333 |
| preview-mouse-resize-release-cancel | 119 | TIMEOUT;TIMEOUT;TIMEOUT |  | 12591.8360333333 |
| preview-mouse-resize-release-cancel | 123 | TIMEOUT;TIMEOUT;TIMEOUT |  | 12478.2062333333 |
| thumbnail-grid-width-reflow-scroll-restore | 119 | PASS;PASS;PASS | 10609.6025333333 | 10609.6025333333 |
| editor-open | 37316 | PASS;PASS;PASS | 9497.10826666667 | 9497.10826666667 |
| temporary-convert-reopen-content | 37314 | ERROR;ERROR;ERROR |  | 8891.85643333333 |
| temporary-convert-reopen-content | 121 | ERROR;ERROR;ERROR |  | 8684.01343333333 |
| thumbnail-grid-width-reflow-scroll-restore | 37316 | PASS;PASS;PASS | 8328.48776666667 | 8328.48776666667 |
| thumbnail-grid-width-reflow-scroll-restore | 37314 | PASS;PASS;PASS | 8241.68446666667 | 8241.68446666667 |
| temporary-convert-reopen-content | 123 | ERROR;ERROR;ERROR |  | 8138.5006 |
| temporary-convert-reopen-content | 119 | ERROR;ERROR;ERROR |  | 7838.11423333333 |
| temporary-convert-reopen-content | 37315 | ERROR;ERROR;ERROR |  | 7592.20846666667 |
| temporary-convert-reopen-content | 122 | ERROR;ERROR;ERROR |  | 7483.56513333333 |
| temporary-convert-reopen-content | 125 | PASS;PASS;PASS | 7090.67543333333 | 7090.67543333333 |
| temporary-convert-reopen-content | 124 | PASS;PASS;PASS | 6596.76516666667 | 6596.76516666667 |
| rotate-restore | 37315 | PASS;PASS;PASS | 5090.05823333333 | 5090.05823333333 |
| startup | stand | PASS;PASS;PASS | 5020.89073333333 | 5020.89073333333 |
| rotate-restore | 37317 | PASS;PASS;PASS | 4405.707 | 4405.707 |
| search-by-id-draft-cancel | stand | PASS;PASS;PASS | 4170.42153333333 | 4170.42153333333 |
| editor-print-chooser-cancel | 37317 | PASS;PASS;PASS | 3674.02956666667 | 3674.02956666667 |
| main-panel-mouse-width | stand | PASS;PASS;PASS | 3327.7308 | 3327.7308 |
| main-panel-mouse-height | stand | PASS;PASS;PASS | 3138.2329 | 3138.2329 |
| editor-open | 37317 | PASS;PASS;PASS | 3129.5538 | 3129.5538 |
| rotate-restore | 122 | PASS;PASS;PASS | 3105.84013333333 | 3105.84013333333 |
| thumbnails-scroll | 37317 | PASS;PASS;PASS | 3050.30066666667 | 3050.30066666667 |
| editor-print-chooser-cancel | 37316 | PASS;PASS;PASS | 2888.2678 | 2888.2678 |
| editor-print-chooser-cancel | 125 | PASS;PASS;PASS | 2876.9949 | 2876.9949 |
| document-reopen-after-cancel | 37317 | PASS;PASS;PASS | 2841.95083333333 | 2841.95083333333 |
| document-frame-mouse-resize | 37317 | PASS;PASS;PASS | 2834.1054 | 2834.1054 |
| document-reopen-after-cancel | 37315 | PASS;PASS;PASS | 2801.89226666667 | 2801.89226666667 |
| editor-print-chooser-cancel | 37315 | PASS;PASS;PASS | 2764.3449 | 2764.3449 |
| editor-print-chooser-cancel | 37314 | PASS;PASS;PASS | 2761.30416666667 | 2761.30416666667 |
| editor-return | 119 | PASS;PASS;PASS | 2661.9647 | 2661.9647 |
| document-reopen-after-cancel | 122 | PASS;PASS;PASS | 2602.38983333333 | 2602.38983333333 |
| open | 37317 | PASS;PASS;PASS | 2541.9935 | 2541.9935 |
| editor-return | 37316 | PASS;PASS;PASS | 2501.5756 | 2501.5756 |
| document-reopen-after-cancel | 119 | PASS;PASS;PASS | 2497.02326666667 | 2497.02326666667 |
| editor-return | 125 | PASS;PASS;PASS | 2493.03186666667 | 2493.03186666667 |
| folder-navigation | Folder.4.0 | PASS;PASS;PASS | 2485.2498 | 2485.2498 |
| editor-return | 37314 | PASS;PASS;PASS | 2466.23853333333 | 2466.23853333333 |
| editor-return | 37317 | PASS;PASS;PASS | 2445.42206666667 | 2445.42206666667 |
| document-reopen-after-cancel | 37316 | PASS;PASS;PASS | 2417.45323333333 | 2417.45323333333 |
| editor-return | 37315 | PASS;PASS;PASS | 2386.02146666667 | 2386.02146666667 |
| editor-download-chooser-cancel | 122 | PASS;PASS;PASS | 2320.87943333333 | 2320.87943333333 |
| editor-return | 122 | PASS;PASS;PASS | 2315.67076666667 | 2315.67076666667 |
| editor-return | 121 | PASS;PASS;PASS | 2270.4806 | 2270.4806 |
| document-reopen-after-cancel | 125 | PASS;PASS;PASS | 2269.2715 | 2269.2715 |
| editor-open | 37314 | PASS;PASS;PASS | 2247.00526666667 | 2247.00526666667 |
| open | 37315 | PASS;PASS;PASS | 2231.0961 | 2231.0961 |
| editor-return | 123 | PASS;PASS;PASS | 2207.99143333333 | 2207.99143333333 |
| editor-print-chooser-cancel | 119 | PASS;PASS;PASS | 2193.0454 | 2193.0454 |
| document-reopen-after-cancel | 123 | PASS;PASS;PASS | 2186.41373333333 | 2186.41373333333 |
| editor-print-chooser-cancel | 123 | PASS;PASS;PASS | 2182.8215 | 2182.8215 |
| editor-print-chooser-cancel | 122 | PASS;PASS;PASS | 2149.59466666667 | 2149.59466666667 |
| document-reopen-after-cancel | 37314 | PASS;PASS;PASS | 2132.46963333333 | 2132.46963333333 |
| editor-download-chooser-cancel | 37315 | PASS;PASS;PASS | 2131.93733333333 | 2131.93733333333 |
| document-frame-mouse-resize | 122 | PASS;PASS;PASS | 2130.34516666667 | 2130.34516666667 |
| document-frame-mouse-resize | 119 | PASS;PASS;PASS | 2124.61513333333 | 2124.61513333333 |
| document-frame-mouse-resize | 37314 | PASS;PASS;PASS | 2108.7521 | 2108.7521 |
| editor-return | 124 | PASS;PASS;PASS | 2103.75906666667 | 2103.75906666667 |
| open | 122 | PASS;PASS;PASS | 2098.89693333333 | 2098.89693333333 |
| document-frame-mouse-resize | 125 | PASS;PASS;PASS | 2093.20483333333 | 2093.20483333333 |
| document-frame-mouse-resize | 37316 | PASS;PASS;PASS | 2087.12136666667 | 2087.12136666667 |
| document-frame-mouse-resize | 124 | PASS;PASS;PASS | 2085.2703 | 2085.2703 |
| window-size | 37316 | PASS;PASS;PASS | 2083.74566666667 | 2083.74566666667 |
| main-frame-mouse-resize | stand | PASS;PASS;PASS | 2065.39926666667 | 2065.39926666667 |
| document-frame-mouse-resize | 37315 | PASS;PASS;PASS | 2065.2676 | 2065.2676 |
| document-frame-mouse-resize | 123 | PASS;PASS;PASS | 2062.95153333333 | 2062.95153333333 |
| document-frame-mouse-resize | 121 | PASS;PASS;PASS | 2054.14846666667 | 2054.14846666667 |
| properties-read-cancel | 37314 | PASS;PASS;PASS | 2039.8764 | 2039.8764 |
| editor-download-chooser-cancel | 125 | PASS;PASS;PASS | 2029.54943333333 | 2029.54943333333 |
| window-size | 37317 | PASS;PASS;PASS | 2028.00853333333 | 2028.00853333333 |
| document-reopen-after-cancel | 121 | PASS;PASS;PASS | 1998.17343333333 | 1998.17343333333 |
| editor-print-chooser-cancel | 121 | PASS;PASS;PASS | 1974.37423333333 | 1974.37423333333 |
| settings-read-cancel | Menu.DocumentLoadSettings | PASS;PASS;PASS | 1973.18053333333 | 1973.18053333333 |
| editor-download-chooser-cancel | 119 | PASS;PASS;PASS | 1970.7191 | 1970.7191 |
| open | 121 | PASS;PASS;PASS | 1969.96443333333 | 1969.96443333333 |
| middle-page | 122 | PASS;PASS;PASS | 1944.7158 | 1944.7158 |
| window-size | 119 | PASS;PASS;PASS | 1940.98403333333 | 1940.98403333333 |
| editor-download-chooser-cancel | 123 | PASS;PASS;PASS | 1939.65816666667 | 1939.65816666667 |
| editor-print-chooser-cancel | 124 | PASS;PASS;PASS | 1933.66853333333 | 1933.66853333333 |
| properties-read-cancel | 37317 | PASS;PASS;PASS | 1921.91536666667 | 1921.91536666667 |
| document-reopen-after-cancel | 124 | PASS;PASS;PASS | 1917.07993333333 | 1917.07993333333 |
| editor-flip-undo-redo | 37316 | PASS;PASS;PASS | 1903.3096 | 1903.3096 |
| editor-download-chooser-cancel | 124 | PASS;PASS;PASS | 1890.67756666667 | 1890.67756666667 |
| editor-download-chooser-cancel | 37314 | PASS;PASS;PASS | 1876.90646666667 | 1876.90646666667 |
| window-size | 37315 | PASS;PASS;PASS | 1844.50286666667 | 1844.50286666667 |
| settings-read-cancel | Menu.Language | PASS;PASS;PASS | 1843.2502 | 1843.2502 |
| window-size | 37314 | PASS;PASS;PASS | 1829.8817 | 1829.8817 |
| window-size | 124 | PASS;PASS;PASS | 1806.08886666667 | 1806.08886666667 |
| properties-read-cancel | 37315 | PASS;PASS;PASS | 1795.72953333333 | 1795.72953333333 |
| open | 37314 | PASS;PASS;PASS | 1794.7599 | 1794.7599 |
| settings-read-cancel | Menu.LinkSettings | PASS;PASS;PASS | 1791.54286666667 | 1791.54286666667 |
| open | 124 | PASS;PASS;PASS | 1776.40546666667 | 1776.40546666667 |
| main-panel-width-resize-restore | stand | PASS;PASS;PASS | 1755.2942 | 1755.2942 |
| window-size | 122 | PASS;PASS;PASS | 1753.96933333333 | 1753.96933333333 |
| properties-read-cancel | 122 | PASS;PASS;PASS | 1749.4755 | 1749.4755 |
| properties-read-cancel | 125 | PASS;PASS;PASS | 1736.87813333333 | 1736.87813333333 |
| thumbnails-scroll | 37315 | PASS;PASS;PASS | 1734.10496666667 | 1734.10496666667 |
| properties-read-cancel | 119 | PASS;PASS;PASS | 1731.96483333333 | 1731.96483333333 |
| editor-download-chooser-cancel | 37317 | PASS;PASS;PASS | 1701.20743333333 | 1701.20743333333 |
| window-size | 121 | PASS;PASS;PASS | 1690.50793333333 | 1690.50793333333 |
| editor-download-chooser-cancel | 37316 | PASS;PASS;PASS | 1690.22736666667 | 1690.22736666667 |
| search-open-cancel | stand | PASS;PASS;PASS | 1685.92503333333 | 1685.92503333333 |
| open | 37316 | PASS;PASS;PASS | 1682.93993333333 | 1682.93993333333 |
| properties-read-cancel | 37316 | PASS;PASS;PASS | 1663.8478 | 1663.8478 |
| editor-open | 37315 | PASS;PASS;PASS | 1663.40906666667 | 1663.40906666667 |
| open | 125 | PASS;PASS;PASS | 1660.78663333333 | 1660.78663333333 |
| window-size | 125 | PASS;PASS;PASS | 1650.4485 | 1650.4485 |
| properties-read-cancel | 124 | PASS;PASS;PASS | 1615.63813333333 | 1615.63813333333 |
| window-size | 123 | PASS;PASS;PASS | 1608.47776666667 | 1608.47776666667 |
| invalid-source-refusal | 120 | PASS;PASS;PASS | 1566.57253333333 | 1566.57253333333 |
| editor-open | 119 | PASS;PASS;PASS | 1565.4967 | 1565.4967 |
| main-drag-reopen-owned-document | stand | PASS;PASS;PASS | 1564.6937 | 1564.6937 |
| zoom-in | 37315 | PASS;PASS;PASS | 1557.51536666667 | 1557.51536666667 |
| folder-navigation | Folder.4.0 | PASS;PASS;PASS | 1525.15636666667 | 1525.15636666667 |
| properties-read-cancel | 121 | PASS;PASS;PASS | 1480.62176666667 | 1480.62176666667 |
| open | 123 | PASS;PASS;PASS | 1464.92126666667 | 1464.92126666667 |
| editor-download-chooser-cancel | 121 | PASS;PASS;PASS | 1419.8453 | 1419.8453 |
| zoom-in | 37317 | PASS;PASS;PASS | 1385.1348 | 1385.1348 |
| middle-page | 37315 | PASS;PASS;PASS | 1345.54386666667 | 1345.54386666667 |
| rotate-restore | 123 | PASS;PASS;PASS | 1340.39546666667 | 1340.39546666667 |
| main-panel-height-resize-restore | stand | PASS;PASS;PASS | 1338.81803333333 | 1338.81803333333 |
| rotate-restore | 119 | PASS;PASS;PASS | 1333.41893333333 | 1333.41893333333 |
| properties-read-cancel | 123 | PASS;PASS;PASS | 1332.40103333333 | 1332.40103333333 |
| rotate-restore | 37314 | PASS;PASS;PASS | 1325.47256666667 | 1325.47256666667 |
| rotate-restore | 121 | PASS;PASS;PASS | 1304.52876666667 | 1304.52876666667 |
| thumbnails-scroll | 119 | PASS;PASS;PASS | 1293.09443333333 | 1293.09443333333 |
| middle-page | 37317 | PASS;PASS;PASS | 1261.23956666667 | 1261.23956666667 |
| rotate-restore | 37316 | PASS;PASS;PASS | 1192.19973333333 | 1192.19973333333 |
| startup-news-close | stand | PASS;PASS;PASS | 1165.7806 | 1165.7806 |
| rotate-restore | 124 | PASS;PASS;PASS | 1134.5633 | 1134.5633 |
| first-page | 37315 | PASS;PASS;PASS | 1021.86456666667 | 1021.86456666667 |
| thumbnails-scroll | 37316 | PASS;PASS;PASS | 1017.26086666667 | 1017.26086666667 |
| last-page | 37317 | PASS;PASS;PASS | 1016.035 | 1016.035 |
| zoom-out | 37315 | PASS;PASS;PASS | 1007.14836666667 | 1007.14836666667 |
| folder-navigation | Folder.4.4665 | PASS;PASS;PASS | 997.661533333333 | 997.661533333333 |
| last-page | 37315 | PASS;PASS;PASS | 980.2501 | 980.2501 |
| thumbnails-scroll | 37314 | PASS;PASS;PASS | 974.4961 | 974.4961 |
| first-page | 37317 | PASS;PASS;PASS | 946.340533333333 | 946.340533333333 |
| rotate-restore | 125 | PASS;PASS;PASS | 945.577966666667 | 945.577966666667 |
| thumbnail-grid-width-reflow-scroll-restore | 37315 | PASS;PASS;PASS | 898.007033333333 | 898.007033333333 |
| editor-open | 125 | PASS;PASS;PASS | 887.2824 | 887.2824 |
| zoom-out | 37317 | PASS;PASS;PASS | 872.393866666667 | 872.393866666667 |
| thumbnail-grid-width-reflow-scroll-restore | 37317 | PASS;PASS;PASS | 849.366166666667 | 849.366166666667 |
| editor-open | 122 | PASS;PASS;PASS | 849.312866666667 | 849.312866666667 |
| zoom-in | 122 | PASS;PASS;PASS | 749.075 | 749.075 |
| editor-open | 123 | PASS;PASS;PASS | 696.684866666667 | 696.684866666667 |
| editor-open | 124 | PASS;PASS;PASS | 684.7796 | 684.7796 |
| editor-open | 121 | PASS;PASS;PASS | 647.615333333333 | 647.615333333333 |
| zoom-out | 122 | PASS;PASS;PASS | 646.831666666667 | 646.831666666667 |
| main-drag-close-owned-document | stand | PASS;PASS;PASS | 619.102966666667 | 619.102966666667 |
| editor-flip-undo-redo | 125 | PASS;PASS;PASS | 469.508866666667 | 469.508866666667 |
| zoom-in | 37314 | PASS;PASS;PASS | 458.250333333333 | 458.250333333333 |
| zoom-in | 119 | PASS;PASS;PASS | 453.018433333333 | 453.018433333333 |
| primary-close | stand | PASS;PASS;PASS | 445.114366666667 | 445.114366666667 |
| last-page | 122 | PASS;PASS;PASS | 400.7753 | 400.7753 |
| middle-page | 119 | PASS;PASS;PASS | 400.646333333333 | 400.646333333333 |
| last-page | 37316 | PASS;PASS;PASS | 397.4006 | 397.4006 |
| zoom-in | 37316 | PASS;PASS;PASS | 388.318433333333 | 388.318433333333 |
| zoom-in | 124 | PASS;PASS;PASS | 368.440066666667 | 368.440066666667 |
| zoom-in | 121 | PASS;PASS;PASS | 362.700166666667 | 362.700166666667 |
| editor-flip-undo-redo | 119 | PASS;PASS;PASS | 361.777666666667 | 361.777666666667 |
| zoom-in | 123 | PASS;PASS;PASS | 353.6093 | 353.6093 |
| zoom-out | 121 | PASS;PASS;PASS | 334.272533333333 | 334.272533333333 |
| zoom-out | 37314 | PASS;PASS;PASS | 333.816566666667 | 333.816566666667 |
| zoom-in | 125 | PASS;PASS;PASS | 332.4339 | 332.4339 |
| zoom-out | 119 | PASS;PASS;PASS | 330.362933333333 | 330.362933333333 |
| zoom-out | 123 | PASS;PASS;PASS | 328.637 | 328.637 |
| middle-page | 37314 | PASS;PASS;PASS | 323.3041 | 323.3041 |
| middle-page | 121 | PASS;PASS;PASS | 317.1259 | 317.1259 |
| middle-page | 37316 | PASS;PASS;PASS | 315.322133333333 | 315.322133333333 |
| editor-flip-undo-redo | 123 | PASS;PASS;PASS | 313.587166666667 | 313.587166666667 |
| middle-page | 123 | PASS;PASS;PASS | 311.038066666667 | 311.038066666667 |
| editor-color-change-undo | 125 | PASS;PASS;PASS | 310.4299 | 310.4299 |
| first-page | 119 | PASS;PASS;PASS | 309.964833333333 | 309.964833333333 |
| zoom-out | 125 | PASS;PASS;PASS | 305.415 | 305.415 |
| editor-flip-undo-redo | 37314 | PASS;PASS;PASS | 303.764833333333 | 303.764833333333 |
| editor-flip-undo-redo | 122 | PASS;PASS;PASS | 299.724666666667 | 299.724666666667 |
| thumbnails-scroll | 125 | PASS;PASS;PASS | 295.7248 | 295.7248 |
| last-page | 121 | PASS;PASS;PASS | 295.2648 | 295.2648 |
| editor-flip-undo-redo | 37315 | PASS;PASS;PASS | 290.505833333333 | 290.505833333333 |
| editor-flip-undo-redo | 124 | PASS;PASS;PASS | 287.278066666667 | 287.278066666667 |
| first-page | 37316 | PASS;PASS;PASS | 285.336933333333 | 285.336933333333 |
| thumbnail-grid-width-reflow-scroll-restore | 125 | PASS;PASS;PASS | 283.2099 | 283.2099 |
| zoom-out | 124 | PASS;PASS;PASS | 282.802666666667 | 282.802666666667 |
| middle-page | 125 | PASS;PASS;PASS | 281.3866 | 281.3866 |
| editor-flip-undo-redo | 37317 | PASS;PASS;PASS | 280.122466666667 | 280.122466666667 |
| viewport-resize-restore | 37315 | PASS;PASS;PASS | 277.1456 | 277.1456 |
| editor-color-change-undo | 37315 | PASS;PASS;PASS | 276.778566666667 | 276.778566666667 |
| zoom-out | 37316 | PASS;PASS;PASS | 273.4622 | 273.4622 |
| last-page | 123 | PASS;PASS;PASS | 270.8078 | 270.8078 |
| first-page | 37314 | PASS;PASS;PASS | 264.1403 | 264.1403 |
| viewport-resize-restore | 37317 | PASS;PASS;PASS | 263.342666666667 | 263.342666666667 |
| last-page | 119 | PASS;PASS;PASS | 255.233866666667 | 255.233866666667 |
| editor-color-change-undo | 122 | PASS;PASS;PASS | 254.753033333333 | 254.753033333333 |
| editor-flip-undo-redo | 121 | PASS;PASS;PASS | 253.497133333333 | 253.497133333333 |
| editor-color-change-undo | 37316 | PASS;PASS;PASS | 251.010066666667 | 251.010066666667 |
| last-page | 37314 | PASS;PASS;PASS | 248.094 | 248.094 |
| editor-color-change-undo | 123 | PASS;PASS;PASS | 245.1612 | 245.1612 |
| editor-color-change-undo | 119 | PASS;PASS;PASS | 244.8185 | 244.8185 |
| editor-color-change-undo | 37314 | PASS;PASS;PASS | 241.7711 | 241.7711 |
| editor-color-change-undo | 124 | PASS;PASS;PASS | 238.7922 | 238.7922 |
| middle-page | 124 | PASS;PASS;PASS | 235.0333 | 235.0333 |
| thumbnail-grid-width-reflow-scroll-restore | 122 | PASS;PASS;PASS | 234.342166666667 | 234.342166666667 |
| thumbnail-grid-width-reflow-scroll-restore | 124 | PASS;PASS;PASS | 224.2113 | 224.2113 |
| last-page | 125 | PASS;PASS;PASS | 223.2141 | 223.2141 |
| thumbnail-grid-width-reflow-scroll-restore | 123 | PASS;PASS;PASS | 215.9229 | 215.9229 |
| editor-color-change-undo | 37317 | PASS;PASS;PASS | 212.758166666667 | 212.758166666667 |
| editor-color-change-undo | 121 | PASS;PASS;PASS | 210.483033333333 | 210.483033333333 |
| last-page | 124 | PASS;PASS;PASS | 203.0878 | 203.0878 |
| viewport-resize-restore | 119 | PASS;PASS;PASS | 201.752133333333 | 201.752133333333 |
| viewport-resize-restore | 37316 | PASS;PASS;PASS | 200.247733333333 | 200.247733333333 |
| thumbnail-grid-width-reflow-scroll-restore | 121 | PASS;PASS;PASS | 199.9699 | 199.9699 |
| viewport-resize-restore | 37314 | PASS;PASS;PASS | 188.671 | 188.671 |
| viewport-resize-restore | 125 | PASS;PASS;PASS | 183.9963 | 183.9963 |
| viewport-resize-restore | 122 | PASS;PASS;PASS | 180.9875 | 180.9875 |
| thumbnails-scroll | 122 | PASS;PASS;PASS | 180.708166666667 | 180.708166666667 |
| viewport-resize-restore | 123 | PASS;PASS;PASS | 174.3173 | 174.3173 |
| viewport-resize-restore | 124 | PASS;PASS;PASS | 173.793133333333 | 173.793133333333 |
| viewport-resize-restore | 121 | PASS;PASS;PASS | 168.412366666667 | 168.412366666667 |
| thumbnails-scroll | 124 | PASS;PASS;PASS | 124.146333333333 | 124.146333333333 |
| thumbnails-scroll | 121 | PASS;PASS;PASS | 122.6197 | 122.6197 |
| thumbnails-scroll | 123 | PASS;PASS;PASS | 122.353766666667 | 122.353766666667 |
| close-during-page-load | 37317 | PASS;PASS;PASS | 95.6509 | 95.6509 |
| first-page | 125 | PASS;PASS;PASS | 89.5652 | 89.5652 |
| first-page | 122 | PASS;PASS;PASS | 87.5875666666667 | 87.5875666666667 |
| close-during-page-load | 121 | PASS;PASS;PASS | 85.8609666666667 | 85.8609666666667 |
| close-during-page-load | 119 | PASS;PASS;PASS | 82.3378666666667 | 82.3378666666667 |
| close-during-page-load | 37316 | PASS;PASS;PASS | 80.1718666666667 | 80.1718666666667 |
| close-during-page-load | 122 | PASS;PASS;PASS | 80.1063333333333 | 80.1063333333333 |
| close-during-page-load | 37315 | PASS;PASS;PASS | 79.1115 | 79.1115 |
| first-page | 124 | PASS;PASS;PASS | 77.4919666666667 | 77.4919666666667 |
| close-during-page-load | 124 | PASS;PASS;PASS | 75.8445 | 75.8445 |
| close-during-page-load | 123 | PASS;PASS;PASS | 75.1791 | 75.1791 |
| close-during-page-load | 125 | PASS;PASS;PASS | 74.9686666666667 | 74.9686666666667 |
| first-page | 121 | PASS;PASS;PASS | 74.9640666666667 | 74.9640666666667 |
| first-page | 123 | PASS;PASS;PASS | 73.9928666666667 | 73.9928666666667 |
| close-during-page-load | 37314 | PASS;PASS;PASS | 73.9021666666667 | 73.9021666666667 |
| document-close | 119 | PASS;PASS;PASS | 67.6061 | 67.6061 |
| editor-page-selection | 125 | PASS;PASS;PASS | 67.1113666666667 | 67.1113666666667 |
| editor-page-selection | 119 | PASS;PASS;PASS | 56.418 | 56.418 |
| document-close | 125 | PASS;PASS;PASS | 52.1601 | 52.1601 |
| editor-page-selection | 37315 | PASS;PASS;PASS | 51.4674666666667 | 51.4674666666667 |
| document-close | 121 | PASS;PASS;PASS | 50.3426333333333 | 50.3426333333333 |
| document-close | 37315 | PASS;PASS;PASS | 49.5272 | 49.5272 |
| document-close | 123 | PASS;PASS;PASS | 49.4118 | 49.4118 |
| document-close | 124 | PASS;PASS;PASS | 49.3117333333333 | 49.3117333333333 |
| document-close | 37316 | PASS;PASS;PASS | 49.0796333333333 | 49.0796333333333 |
| document-close | 37317 | PASS;PASS;PASS | 48.7423333333333 | 48.7423333333333 |
| document-close | 37314 | PASS;PASS;PASS | 47.9568 | 47.9568 |
| editor-page-selection | 122 | PASS;PASS;PASS | 47.7568 | 47.7568 |
| document-close | 122 | PASS;PASS;PASS | 47.6759333333333 | 47.6759333333333 |
| editor-page-selection | 123 | PASS;PASS;PASS | 45.8581333333333 | 45.8581333333333 |
| editor-page-selection | 37317 | PASS;PASS;PASS | 43.7253 | 43.7253 |
| editor-page-selection | 37314 | PASS;PASS;PASS | 43.628 | 43.628 |
| editor-page-selection | 124 | PASS;PASS;PASS | 43.0508333333333 | 43.0508333333333 |
| editor-page-selection | 37316 | PASS;PASS;PASS | 42.4115333333333 | 42.4115333333333 |
| editor-page-selection | 121 | PASS;PASS;PASS | 39.5371 | 39.5371 |
