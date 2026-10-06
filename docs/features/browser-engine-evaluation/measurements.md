# WEB-EVAL-01 — measurements

Measured 2026-10-06 on this Windows x64 stand, .NET SDK **10.0.401**, installed .NET/WindowsDesktop **10.0.12**, WebView2 SDK **1.0.4258.31**, observed Evergreen Runtime **154.0.4258.53**, CefSharp.Wpf.HwndHost **152.0.100**. Measurements are executor evidence, not independently reviewed production parity. No Runtime installation, machine settings, full solution build, SQL/schema checks or production navigation.

## Payload inventory

Bytes are logical file lengths, MiB = bytes / 1,048,576. ZIP uses .NET ZipFile/CreateFromDirectory Optimal, not a published installer download. Assets are complete: no native DLL/locales removed, no PDB, no trimming/AOT/single-file compression. SDK XML documentation and unused SDK assemblies/duplicated loader remain in the measured WebView2 output. Matching experimental publish mode: Release, win-x64, framework-dependent, PublishSingleFile=false, DebugType=None, DebugSymbols=false, GenerateDocumentationFile=false. Existing production publication uses its own documented single-file/shared-private-runtime mode and is therefore a separate inventory, not a byte-for-byte packaging comparison.

| Artifact | Files | Bytes / MiB | ZIP bytes / MiB | Provenance |
| --- | ---: | ---: | ---: | --- |
| Current accessible full publication directory | 773 | 653,639,087 / 623.359 | 279,142,214 / 266.211 | Read-only inventory; includes 1,182,259 bytes operational files; historical report was 652,454,913 bytes |
| WebView2 evaluation app, no installed Runtime/.NET | 15 | 2,277,985 / 2.172 | 643,536 / 0.614 | Final isolated Harness publish, all SDK assets/notices retained |
| CEF host baseline, no .NET | 249 | 419,964,792 / 400.510 | 183,502,547 / 175.002 | Read-only linked current host source, same shared Evaluation.Core source link, complete native dependency assets |
| Installed WebView2 one-version directory | 917 | 903,021,261 / 861.188 | UNKNOWN | `EdgeWebView/Application/154.0.4258.53`, read-only logical inventory, includes ResiliencyLinks/hardlinked copies; NOT allocated physical bytes, initial download or Fixed package size |
| Existing private .NET/WindowsDesktop runtime | 481 | 179,599,379 / 171.279 | Not separately measured | Category within existing publication; not included in experimental FDD payloads |
| Existing `BrowserHost/libcef.dll` | 1 | 285,143,040 / 271.934 | Not separately measured | Actual file, not the user's approximate 400 MB figure |

No complete legacy release artifact found: “55 MB legacy” remains user-reported. Installed Runtime's other retained version/updater, device eligibility/hardlink savings and physical allocated size were not measured. Runtime first-install/download and subsequent Runtime update sizes are UNKNOWN; SDK restore and installed directory size cannot substitute for those values. Fixed Version was not downloaded. HTML Renderer/litehtml complete .NET10 adapter byte/ZIP/memory counts UNKNOWN.

Full current publication categories after correcting notices/operational classification:

| Category | Files | Bytes |
| --- | ---: | ---: |
| CEF dependency assets | 242 | 419,708,760 |
| Private .NET runtime | 481 | 179,599,379 |
| Managed application/host | 2 | 27,746,306 |
| Imaging worker | 1 | 24,851,659 |
| Notices (including worker notices) | 42 | 548,313 |
| Operational data (hash/size only, no content copied) | 2 | 1,182,259 |
| Configuration/resources/receipt | 3 | 2,411 |

WebView2 final categories: own managed app 260,367 bytes; browser adapter/loader 1,214,688; vendor XML docs 797,549; notices 5,381. CEF final categories: dependency assets 419,708,760; own managed app 252,647; notices 3,385. The current host source is unchanged; its linked Core also contains experiment helpers, so this is a controlled engine-packaging baseline, not the original production binary identity.

Application-only adapter payload is **99.46% smaller** in this isolated comparison. It does not establish smaller total installed browser footprint or faster rendering. Removing only the existing CEF category still leaves **233,930,327 bytes** in the measured directory before any replacement. This arithmetic includes logs and existing .NET/imaging/bundles, not a built migrated DocView. No 55 MB complete-client promise.

## Per-file and aggregate checksums

[Publication inventory](inventory-publication.csv), [WebView2 inventory](inventory-webview.csv), [CEF inventory](inventory-cef.csv) contain relative path, bytes, category and SHA256 only. Hash algorithm: sort `relative-path<TAB>length<TAB>lowercase-file-sha256` records by StringComparer.Ordinal, append LF after each, UTF8 encode, SHA256. Categories are not included in the aggregate; changing classification cannot change the artifact identity.

| Inventory | Aggregate SHA256 |
| --- | --- |
| Publication directory | `92bd5717135573b39eda2aab2b743ef20622e9400a25856dc9672e686a69a773` |
| Final WebView2 app | `c5847ba4276bdd496d2196aa9c10e2ca4e5e96171f672d2c86d75e84ad86e0dd` |
| Final CEF baseline | `bf069752ec95cbfd49d0eb83d6a35787c4dca6ed612c334153e8a436436574e6` |
| Installed Runtime directory, local inventory only | `96d58931c1f29fd2912d1898154a63435654b424ca391c56aff3a695eae6de1a` |

The fresh publication aggregate stayed identical across two reads. The 1,182,259 log bytes explain most of the historical/fresh delta; the remaining 1,915-byte difference is UNKNOWN without the historical snapshot. Logs were never opened for content, copied or included in Git.

## Real Runtime timing/memory

Final explicit matrix prefix `final`, [sanitized results](probe-results.csv): 3 fresh-profile/process runs and 3 new-process retained-profile runs at one view; one fresh/warm pair at three views. Cold does not clear OS file cache. Warm is not an already-running view. All views share one environment/profile in this experiment; production owns a separate host per view. No simultaneous GUI/profiling with another DocView process was observed by Probe's desktop guard; this guard cannot establish all other-agent activity outside named GUI processes.

First-static milestone is after initialization, real loopback navigation and DOM-presence assertion. Whole-workflow milestone includes static → same-origin redirect → interactive form → DOM validation → AJAX POST → neutral selection/reply → cookie → denied popup/download/foreign navigation → resize/focus/input attempt. Timing includes synthetic test and small metadata-write overhead; neither metric is compositor first-paint latency.

| Run | Environment ms | First static ms | Whole workflow ms | Peak sum working MiB | Peak sum private MiB | Max processes |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Cold 1 | 259.65 | 787.97 | 1,019.26 | 382.70 | 124.68 | 9 |
| Warm 1 | 270.17 | 713.92 | 920.97 | 377.07 | 121.38 | 8 |
| Cold 2 | 290.69 | 739.44 | 942.86 | 375.03 | 121.15 | 8 |
| Warm 2 | 335.23 | 783.67 | 999.61 | 385.91 | 121.16 | 8 |
| Cold 3 | 266.71 | 693.61 | 903.92 | 379.27 | 122.34 | 8 |
| Warm 3 | 251.33 | 654.91 | 866.98 | 383.60 | 121.32 | 8 |
| Three views cold | 321.53 | 914.97 | 1,578.49 | 525.16 | 186.39 | 10 |
| Three views warm | 303.93 | 866.66 | 1,551.16 | 520.32 | 182.29 | 10 |

Median one-view first-static: cold **739.44 ms**, warm **713.92 ms**. Small sample on one stand, not a performance claim for real forms. Supervisor samples simultaneous job-member working/private bytes at ~100 ms; short peaks can be missed. Summed working sets double-count shared pages and are not physical machine RAM consumption. Child process count includes native helper/crash/renderer processes, not the supervisor.

All completed scenarios exited and cleanup found **zero job members**. One final cold run's actual supervisor completion was **19,394.94 ms** despite a 3,074.53 ms harness measurement; retained shutdown/runtime finalization overhead was not hidden or assigned to page startup. Other normal final runs finished around 3.24–3.99 s. Owner-close observed pending navigation; cancellation observed native initialization. Forced harness hang before Runtime initialization was killed at **8,014.43 ms**; this is supervisor evidence, not an injected Chromium native hang.

Physical SendInput was **BLOCKED**: `OwnWindowNotForeground`, native error 0, all final normal runs. The guard refused input to another window. DOM focus was observed; 96 DPI and real WPF extent measured; IME, actual keyboard events and mixed-monitor DPI remain UNKNOWN.

Short own-tree IPv4 TCP metadata sampling observed non-loopback rows (17–21 repeated row samples in normal final runs). Only current job members were counted; no IP/user content, TLS interception, ETW, packet capture or payload was saved. UDP/IPv6, queued later traffic, updater/service traffic outside the job and connection purpose are UNKNOWN. No isolation, zero-telemetry or “these rows are telemetry” inference.

CEF timing/memory with the same fixture is **not measured**: the unchanged current host writes its profile under production LocalAppData, outside this assignment's roots. It was compiled/published only. A runtime comparison requires a separately authorized/implemented owned CEF fixture harness/profile override. No performance superiority is claimed. This limitation does not block the distinct measured packaging comparison or strict privacy conclusion.

## Reproduction commands

```powershell
dotnet --version
dotnet --list-runtimes
& experiments/browser-engine-evaluation/Publish.ps1
& experiments/browser-engine-evaluation/RunMatrix.ps1 -Prefix final
& experiments/browser-engine-evaluation/Inventory.ps1 -Source C:\docView_migration\publish\DocView-win-x64-20261005-000508 -Label publication-final
& experiments/browser-engine-evaluation/Inventory.ps1 -Source experiments/browser-engine-evaluation/.local/publish-webview -Label webview-final -Zip
& experiments/browser-engine-evaluation/Inventory.ps1 -Source experiments/browser-engine-evaluation/.local/publish-cef -Label cef-final -Zip
& experiments/browser-engine-evaluation/Summarize.ps1 -Prefix final
& experiments/browser-engine-evaluation/CleanupProfiles.ps1
```

Existing labels are intentionally refused; use fresh labels/output for repetition. Initial publication-directory ZIP was produced with Inventory.ps1 `-Label published-20261005 -Zip`; its content aggregate matches publication-final. Later focused rebuilds used explicit experimental project paths/output with the exact matching properties above, never the main solution/publish script. Final profiles (including synthetic cookies/crash locations) were removed by checked scoped cleanup; no evaluation process remained. Only sanitized feature CSV/docs, source/scripts and SDK notices are committed.
