# Merge59 — shared-load correction and combined validation

Performed by Agent B on behalf of Agent A, under the user's direct reassignment on 13.10.2026. The user explicitly added actual GUI checks, overriding the earlier NOGUI restriction for this run. No full suite, soak, deployment or production acceptance is claimed.

## Exact source and scope

- Branch: `codex/docview-rewrite`.
- Original merge: `2ac7beeeff43f581cb62dff66932e09aca1ecd42`; coordinator task HEAD: `4be46bb858c1ed6f98bbc00bb43edb5602e0f414`.
- Final source/helper commit: `403f894a74330e45cbf16866bfcf6c358f98cf3e`; tree: `952a756b8b1d537115f842f4e42288c374e95e27`.
- Both accepted histories are ancestors: A `89bee1fa361458502ca10bb87f744473226e5587`, B `a194dd4ab8367ed02e3bcf00b613a179958d6b00`.
- Product fixes: `c045d7d3` and `97576679`; `a0dc1e51` corrects a synchronous test assertion; `403f894a` adds metadata/stamp timing coverage only.
- Protected host blob remains `abf9a00dd0f61be53ee2f8530d805368d6b83e76`, checked using Git metadata only. Its contents were not read, edited or hashed. Untracked `experiments/` remains intact.

## R59-01 — reproduced and corrected

The original merge passed 191 existing focused tests. Six new deterministic tests then produced **4 failures / 2 passes**: cancelling the first consumer cancelled the second consumer in both `DocumentContentCatalog` and compatibility `DocumentPreview`; an early page intent or A→B→A left the viewer without a frame. The baseline TRX is retained in evidence.

Shared preparation now uses the image/session cancellation source. Caller cancellation applies only to its wait and never starts SQL retries. The existing bounded content-load deadline remains in use; compatibility preparation has its own database-aware 30-second non-SQL budget, independent of individual render callers and preserving central SQL timeout 120.

Explicit invalidation and session shutdown still cancel and drain preparation. Retired cancellation sources are disposed only after preparation and the cancellation call both complete. Compatibility publication also verifies that its entry remains current. Its lifetime token is captured before disposal so a late render cannot access a disposed CTS.

Broader regressions exposed a second edge: `Task.WaitAsync` does not check cancellation for an already completed task. An explicit caller check after synchronous startup now rejects that caller while retaining the successful shared result. The existing failing regression was preserved; an additional test proves that another consumer reuses the result without another read.

Final timing coverage includes two consumers cancelling during metadata, rotations and stamp artwork preparation; early page intent; A→B→A; synchronous completion; invalidation of a cancellation-ignoring provider; session shutdown and refusal of subsequent admission. Error retention and explicit-refresh semantics remain covered by existing tests.

## R59-02 — combined validation

Final counts, exact commands, source pins and evidence hashes are recorded in [report.json](report.json). Test receipts preserve case names/outcomes for both backends; they are separate runs of the same suite, not twice as many distinct tests.

- Native WPF Release build **PASS** and Native LegacyBrowserHost Release build **PASS** (one existing CS8600 warning).
- Managed **265 passed / 0 failed / 0 skipped**; Native **265 passed / 0 failed / 0 skipped**. Focused regressions cover ImageDisplay59, Ui59 navigation/grids/browser routing, Preview, ThumbnailSql56/source switch, per-page rotation, display/session/cache/overlay/editor and file/scanner/picker regressions. Eleven new shared-preparation cases are included.
- Strict-origin **10 passed / 0 failed / 0 skipped**, with `DOCVIEW_BROWSER_ENFORCE_ORIGINS=true` in the child PowerShell environment only.
- Actual WPF probe: 26 checks, synthetic archive, routed keyboard/control selection, 96 DPI. Panel height remains 23 pixels before/during/after page or image loading and errors; selection, latest intent, two scanner roots, bounded append and watcher refresh are checked.
- Actual Legacy/MSHTML browser probe: two foreverFrame streaming connections, 12 messages, reconnect, two button actions, five external-link intents, zero unwanted embedded external navigations, ordinary POST retained inside the form. Native COM frame identity and owned process survival are checked.

Recorded SQL adapters assert five initial batches (`Content.Catalog`, `Content.ImagePage`, `Content.Copies`, `Content.ImageRotations`, `Stamp.DisplayImage`) and zero additional batches for never-visited pages, thumbnails, rotation, zoom and ordinary focus. Explicit refresh performs five new batches. These are recording-executor assertions, not a live SQL trace. Both backends also execute the owned imaging worker against synthetic TIFF/PDF files.

Source integration retains B request/completion/publication diagnostics, requested page/variant state and the exact thumbnail demand cancellation handoff. Per-page rotation and source-switch regressions pass. No page/focus SQL retry, second logger, browser redesign or UI feature rewrite was added.

## Remaining acceptance limits

R59-01 and the scoped combined-build/regression part of R59-02 are addressed by this handoff. Coordinator acceptance is pending.

R59-03 remains **OPEN**: the original production SignalR disappearance / `0x8013150A` cause needs a new production log with durable fatal diagnostics. A controlled streaming fixture cannot establish its cause.

R59-04 remains **OPEN**: live SQL traces, real UNC scanner paths/network delays, physical DPI other than 96, all secondary grids, real default-browser launching and domain equipment/endpoints were not validated. GUI checks use actual WPF/MSHTML with synthetic providers and injected external-launch observation; they do not prove full production parity. CEF runtime was not exercised.

No publication, schema/column checks, database mutations or fax tests were performed. SQL120, cache OFF by default, base-only thumbnails, fresh write preflight, SingleInstance and approved publication composition remain unchanged. Existing build/analyzer warnings are recorded; no zero-warning claim is made for the full suite.

Owned GUI processes and their browser descendants exited; finite supervisors released only owned resources. Native build uses the existing 300-second job supervisor. Test runs use a 60-second inactivity/hang watchdog. `STAND_RELEASED` is supported by release receipts and the final owned-process check.
