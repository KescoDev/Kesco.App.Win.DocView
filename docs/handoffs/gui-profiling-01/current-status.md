# Latest revision44 targeted published-main results

Status: **PHYSICAL_PILOTS_PASS_OUTPUT_REVISION_GATE_OPEN**. [Exact pair, four physical PASS pilots and output gate](revision44-targeted-results.md). A new pair arrived after the preparation entry below. Preview/editor physical Escape and following normal drag passed on both backends. Managed output: eight menu routes, empty selection and Selected/All PDF checks passed; two stale-revision observations failed because the mutation closed the menu. Overall acceptance is false; new three-run Core/Full matrix is held at this required gate. Historical observations retain original pins.

---
# Current revision44 preparation

Status: **TOOLS_PREPARED_WAITING_R44_IMMUTABLE_PAIR**. [R44-2 implementation and fresh checks](revision44-preparation.md). New owned menu route, four no-SDK smokes and normal parent build passed; actual new-product output/physical pilots are pending A's new clean immutable pair. Overall task acceptance remains false. The revision43 evidence below retains its original source/package pins.

---
# Agent B — canonical revision43 status, 2026-10-11

Status: **SCOPED_HANDOFF_WITH_FAILED_ACCEPTANCE_GATES**. This index supersedes historical progress statuses; immutable raw observations remain evidence only of their original pins. Product source remains read-only. No whole-scenario or production PASS is claimed.

## Delivered scope

- Separate declared Full/CoreGui/PhysicalResize manifests and invocations. Full cannot silently omit physical resize. Missing/failed required steps never become a global PASS.
- Input receipts bind PID/start/session/HWND, foreground, focus, initial actual splitter hit, capture, monitor/DPI and geometry at admission/pressed/delta/Escape/release. Temporary own topmost is restored; foreign windows/processes are untouched.
- Thumbnail correctness uses selected identities plus stable first-visible item and pixel offset (2 physical pixels predetermined tolerance); scroll percent is diagnostic. Snapshots precede compensation and include commit/cancel/cleanup. Bounded virtualization restoration selects the original first item before adding others and preserves required selection. Primary/state/cleanup failures remain distinct.
- Exact-area and mode-specific independent geometry oracle. PixelPercent/Fit do not invent physical DPI; PhysicalSize requires real source/screen density. PDF reference-grid conversion remains explicit, matching A's versioned mode contract.
- Standalone mathematical compatibility fixtures: RGB chunky/planar/palette TIFF, both PackBits gray polarities and known vector/text PDF, with preset interior mask/tolerances. They are not new performance corpus or archive rows.

## Current evidence

Core runner source **0965e7a0**, automation ZIP SHA256 **2D8B7CCF9007D61F60C6833E240A04A22270B409068AE9B9CE114547F379ABD8**. Frozen product **8ddc8aa09a3b87a355f65acb995b1d7df30431ee**, tree **4d8e3d180ad6918e867795586703248431570fb4**, A final handoff **54ea74b7573c39a4e3fd9f3bb3cab57951eb71d2**. This resolves WAITING_PINNED_PACKAGES_REVISION41.

CoreGui uses existing archive PDF125 and color TIFF124; real SQL/read path, editor/navigation/search/settings, temporary export/reopen and print chooser/cancel, with printing submission disabled. Both backends: **3/3 complete, comparable, all required actions PASS**. This is exclusively the declared CoreGui module; global Full acceptance remains false.

| Backend | Scenario observations ms | Arithmetic mean ms |
|---|---|---:|
| Managed | 75078.1512; 74404.7155; 67684.7713 | 72389.2127 |
| Native | 71584.0903; 72613.0455; 71435.2813 | 71877.4724 |

Scenario includes cleanup; monotonic GUI-route intervals and sorted individual-action CSV are separately supplied in [Managed](../../audits/agent-b-gui-profiling-corrections-02-2026-10-11/revision43-core-managed/report.md) and [Native](../../audits/agent-b-gui-profiling-corrections-02-2026-10-11/revision43-core-native/report.md). Six runs establish own GUI backend identity; invalid/malformed events zero. This small route does not establish heavy-document backend superiority.

Physical preview pilot: source **55482b50**, bundle SHA256 **707533D387B311D55EC0D193E6395AD1BB2AC530BB503ED8211F84B9C1E08B3C**. Single existing PDF125, 21503.6328 ms, complete/comparable but required Escape assertion FAIL. Own PID4116/HWND19464582, DPI96, monitor1920×1080; foreground/focus remained owned throughout. BeforeEscape capture was owned; AfterEscape capture=0 but splitter X changed154→214. Cleanup restored original width124; 3/3 cleanup receipts verified. This supports an Escape/cancel lifecycle investigation, not a foreign-window blocker or an automatic finding against codec libraries. Raw: `C:\docView_migration\artifacts\AgentB-GuiProfile\Revision43\PhysicalPreviewPilot\DocView-GuiProfile-aea320c5c9df4402aaa2b993032ad9db`.

Targeted final recheck: runner **d4fbcad1**, product **9b7e14a5**, own PID14052/HWND22414056, same DPI96 and owned foreground/focus/capture. Again AfterEscape released capture and moved splitter154→214; original width124 restored by cleanup. 24751.159ms, complete/comparable, required Escape FAIL, primary exited, 3/3 cleanup verified. No further long series was started. Raw: `C:\docView_migration\artifacts\AgentB-GuiProfile\Revision43\FinalPhysicalPreviewPilot\DocView-GuiProfile-98ea0ed7d3674c76b7cd9b1a6e879e0f`.

Source-supported mechanism at exact9b7e14a5: `Content/ImageResizeGesture.cs`, Track, owner's PreviewKeyDown calls `thumb.CancelDrag()` and handles Escape before GridSplitter receives its own KeyDown. Preview uses ordinary GridSplitter with ShowsPreview=true. The [official WPF GridSplitter implementation](https://github.com/dotnet/wpf/blob/main/src/Microsoft.DotNet.Wpf/src/PresentationFramework/System/Windows/Controls/GridSplitter.cs) commits preview offsets in OnDragCompleted while Escape normally clears resize data via CancelResize in OnKeyDown. Thus cancelling the underlying Thumb is not equivalent to cancelling GridSplitter resize. This is a source-supported explanation consistent with both physical receipts; product-handler instrumentation/patched recheck is still required for final causality acceptance. Suggested A correction: let the actual GridSplitter handle Escape and complete deferred lifecycle from its drag completion; reserve custom Thumb cancellation for the custom splitter. Verify preview/editor cancel, unloaded/close and focus-loss paths. B has not changed this product code.

Final automation ZIP: `C:\docView_migration\artifacts\AgentB-GuiProfile\Revision43\DocView-GuiProfile-Automation-7f4c2c361360426ea9ca2104b1b05abb.zip`, SHA256 **307567D505516467F42D9738C024644390DA651E71FF9B88D9929F9F1C035402**, source d4fbcad1. Acceptance/anchor/virtualized-own-WPF/injected-three-failure receipt smokes passed; final physical runtime identity confirmed Managed with seven own GUI events and zero invalid/malformed events. Its failed assertion remains failed.

Focused oracle/manifest/anchor checks and actual own-WPF offscreen virtualized selection restoration passed. That regression verifies no empty selection transition; it does not claim every custom UIA provider enforces IsSelectionRequired. Latest GUI source was executed from its own self-contained bundle. Older pinned-product source-build smoke is evidence of its older runner only.

Runner0965e7a0 was also built under normal Directory.Build.props in the detached exact8ddc8aa0 source checkout; acceptance smoke PASS. Independently injected primary/state/cleanup errors survive the additive failure receipt and serialization; this is a receipt-channel regression, not a physical GUI cleanup-failure experiment. The final additive receipt change has its own newer source/bundle smoke in current-status.json; the six CoreGui runs stay pinned to0965e7a0.

Independent final quality: **324/324 area requests and 66/66 small structural compatibility requests PASS**, three observations per declared case, on A product **9b7e14a5768efcaa57d393d8d9bfe3477ef27c29**, tree **13821a8df6d1859e6e9dade59f1bf531c4b91122**, handoff **22800f7af13ede7ee2331a6eaa10014e73cf0bed**. Both immutable inventories verified; exact own worker hashes are recorded. No own GUI overlapped the worker measurements. Known RGB positive control passed; changed color/nonopaque alpha were rejected; known PDF MediaBox/text/vector/xref verified. Actual workers exited before each successful frame receipt; all390 observed worker identities were absent or PID-reused at the read-only postmortem. Original time/mean/resource CSV and exact package/tool pins: [quality report](../../audits/agent-b-image-quality-03-2026-10-11/revision43/report.md).

Quality ZIP: `C:\docView_migration\artifacts\AgentB-GuiProfile\Revision43\DocView-QualityToolkit-5c728632ac0748ed929355c39f0eb6a3.zip`, SHA256 **6EC9CF2D453523FA1DDE4694D3E18FE0046BF0ECF4F384DD440A40E934FED3BD**. It was built from0965e7a0 plus then-uncommitted compatibility files, subsequently committed unchanged as e5d05856. This provenance is explicit; it is not repinned as a clean earlier build. Domain execution needs no SDK.

## Historical errata

- Old runner6a8d6395: six incomplete attempts, 0/3+0/3 comparable, no successful backend mean.
- Later af307e0a: Managed2/3 complete/comparable; Native3/3 complete/comparable, but required assertions failed in every run. Retained diagnostic means are not successful whole-scenario comparison.
- WindowsTerminal topmost cause is withdrawn: measured flag false. It was a hypothesis, not established product causality.
- Old quality538610d/bilinear162 observations do not validate new CoverageGrayV1. New area/package validation is indexed in the paired quality status below.
- Prior fetch missed coordinator revision43 because branch refspec did not track this branch. Tracking is now corrected; original local history is preserved in a backup ref. Historical raw files were not repinned.

## Acceptance and handoff

1. Coordinator/A: analyze correctness of Escape/cancel ordering and state restoration in preview/editor; reproduce from short physical route before another full 3×2 mega series. Inspect own drag/capture events, deferred commit and completion/cancel handlers. Do not weaken initial owner hit checks.
2. Coordinator: review long compound UI steps in historical CSV (PDF1000 export/reopen18.17s, editor open9.50s, thumbnail reflow8.33s; TIFF200 reflow10.61s, all Native diagnostics). These include await/poll/cleanup/SQL/SMB/render work and do not establish exclusive WPF or codec time.
3. Final displayed-WPF independent PDF/overlay/stale/latest-request acceptance and full heavy archive route remain open. Worker oracle results cannot substitute for displayed bitmap/authority evidence. A's published contract is now available at final handoff22800f7a, product9b7e14a5; independent package results are recorded separately, without repinning CoreGui.
4. Real domain EWS/equipment/SQL-SMB latency and physical DPI acceptance remain USER_DEFERRED. Missing library attribution stays UNKNOWN, not zero or success.

No remaining background GUI series or shared stand lock is required. Each invocation owns only its processes and fixture files; final cleanup evidence is recorded in current-status.json.
