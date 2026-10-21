# R63-02: Phase1 history and measured cancellation residual

Current follow-up: [Phase2 final report](r63-02-final-report.md) resolves the reproducible navigation slowdown; the OPEN statements and measurements below describe the earlier Phase1 state and are retained as history.

2026-10-21. Product base `2000524806666ec5258631fa6bda2407371e6357`; this commit contains the UI fix. **The UI125 cause/fix is accepted scoped. The overall R63-02 baseline-performance goal remains OPEN** because the extended concurrent workload exposes a separate cancellation/worker-restart cost. Phase2 continues under the same assignment; a good median does not close that residual.

## Cause and implementation

An isolated `dfe308155c203fe637a5e64188318820c3ef56d9` plus diagnostic patch reproduced a125.28ms child hop: `IsBusy=true -> CommandStateChanged -> IsImageReady -> DocumentContentSurface.Render` consumed102.50ms before calling the renderer. Another133.86ms child hop spent105.95ms synchronizing the editable page-number ComboBox. Main hops showed the same114-121ms path. This reproduces the original outside-renderer class; historical A62 traces lack enough phases to attribute every old sample independently.

Twelve isolated `TextBox.SelectAll()` calls on that child each took47.37-47.80ms; preceding `Select(0,0)` added approximately47ms each. In a slow run UIA peer/listener were absent. EventPipe identified `TextSelection.NotifyChanged -> TextStore.OnSelectionChanged -> TSF RequestLock/GrantLock -> ITfTextEditSink.OnEndEdit -> DispatcherSynchronizationContext.Wait`. Other states take less than0.1ms per call. Profiling changes the delay; those probes are not performance-series samples.

The [WPF ComboBox source](https://raw.githubusercontent.com/dotnet/wpf/main/src/Microsoft.DotNet.Wpf/src/PresentationFramework/System/Windows/Controls/ComboBox.cs) confirms that changing selection updates editable text and then invokes SelectAll. Switching only SelectedItem to SelectedIndex, a diagnostic IME-disabled control, and suppressing only PageNumber notification fan-out did not remove the spike. None of those failed policy changes remains in the product.

The surface now publishes text before selection using `SetCurrentValue` to retain its binding, and groups the edit with public `TextBox.BeginChange/EndChange`. This avoids the redundant programmatic SelectAll. Unchanged target indices and focused input preserve the user's draft. Dropdown and Enter retain their existing commands and indexed page choices.

Reentrant Render marks dirty state. Only the outer finally, after leaving the edit transaction, schedules one owned DataBind callback to project latest state. A nested TSF dispatcher pump therefore cannot create a self-requeue chain. Close aborts the pending callback. Core command guards, native serialization, ROI/thumbnails, SQL0, quality, cacheOFF, and source lifetime are unchanged. A Debug busy-callback measurement covers the synchronous tail after the existing UI-apply measurement.

## Complete measurements, no trimmed samples

All15 rows and mean/median/min/max/sample stddev are in [r63-02-performance.json](r63-02-performance.json). Five reviewed/final pairs alternated, followed by a separate baseline build and five baseline runs. Builds did not overlap timed processes; OS cache was uncontrolled. Refs: before511691af, reviewed46e2c908, final20005248 plus this WPF patch. Native Release, same PDF1000/helper workload, matching pixel digests across all15 runs.

The original initial/CtrlW/main-last/child499/main-return sequence has **no MemorySample and no inter-operation ContextIdle drains**. Eight additional alternating main/child hops follow it. Only those extra hops have a ContextIdle sentinel. That sentinel drains queued higher-priority dispatcher work; it does not wait for asynchronous thumbnail/ROI completion or measure paint latency.

| Original operation median, ms | before | reviewed | final |
|---|---:|---:|---:|
| Initial | 742.01 | 998.06 | 938.95 |
| CtrlW | 382.62 | 356.97 | 353.04 |
| Main last | 62.70 | 50.00 | 47.13 |
| Child499 | 43.18 | 28.73 | 23.60 |
| Main return | 149.05 | 33.83 | 33.33 |
| Close after extended workload | 257.42 | 256.82 | 241.99 |

Original child means: before133.58 / reviewed29.88 / final75.74ms. Final is worse than reviewed by mean because of one285.96ms cold restart. Complete child rows: before43.18/34.01/260.31/288.54/41.89; reviewed28.73/32.57/45.91/18.13/24.06; final27.48/285.96/23.60/22.09/19.56. Baseline needed explicit page1 recovery in2/5; natural-open baseline is not claimed.

The first additional CHILD hop reliably exposes the UI regression: reviewed123.05-390.64ms, median135.94; final17.01-32.58ms, median28.41. After ContextIdle the respective medians are145.57 and38.24ms. The removed100ms was not moved behind awaited frame-ready. This does not improve every operation: mean sum of eight extended frame-ready hops is before1094.31 / reviewed1503.73 / final1482.48ms; including queued-dispatcher sentinels1163.28 /1593.14 /1571.33ms. Overall baseline parity remains OPEN.

The separate250+ms class is visible directly: active thumbnail cancellation, a new worker PID, subsequent page header around250ms, PDF document opens1. Example `a63-astra-settle2-final2-0` repeat2: worker11004, renderer263.89ms, provider264.48ms, UI apply2.66ms. Original child cold cases: before2/5, reviewed0/5, final1/5. These are not dismissed as external noise or removed. Source opens remains1: a replacement worker reconnects to an admitted snapshot rather than rereading the source file. JSON `WorkerStartsDuringHop` includes background starts and is **not** the count of critical-path restarts; full-page renderer events are preserved beside it. Cancellation/QoS changes are not part of this commit and remain Phase2.

Methodology correction: MainWindow's constructor sets Maximized, so assigning Width1200/Height800 did not normalize it. Actual series geometry is **main2576x1408 Maximized, child1000x700**, recorded per JSON. `DOCVIEW_A63_NORMAL_GEOMETRY=1` is a separate normalized control, not a rewrite of old measurements.

## Validation and artifacts

- Native focused tests:46 PASS,0 failed/skipped; PreviewTests, PreviewNavigation57Tests, PreviewDetailTests, ImageDisplay59Tests, DocumentSessionBudgetTests. TRX `a63-astra-focused.trx`.
- `a63-astra-selector-validation4.json`: draft321 survives Render; Enter commits321; dropdown17; binding retained; latest12->13; an actual nested dispatcher pump within PageNumber notification queues no callback until outer unwind and eventually projects the latest frame.
- `a63-astra-projection-validation3.json`: all eight extra hops have `surface.displayed == Preview.Frame` and non-null Image.Source after ContextIdle. No CopyPixels was added to timing/pacing.
- Successful actual runs release source reservation to0. Synthetic metadata reads do not increase during navigation. Mismatch outbox is fake; no real SQL/SMTP/printing/scanning. Quality/pixels/thumbnails/ROI remain enabled.

Raw artifacts stay outside Git in `C:\docView_migration\artifacts\a63-astra-*`. Final performance series: `a63-astra-settle2-{before,reviewed,final2}-{0..4}.json[.trace.txt]`. Diagnostic dfe patch: `a63-astra-dfe-diagnostics.patch`, SHA256 in JSON. TSF profile: `a63-astra-selectall-child-cpu.nettrace/.speedscope.json`; isolated selection trace: `a63-astra-selectall-child.json.trace.txt`; early cause traces: `a63-astra-repeat-0/1.json.trace.txt`. No document/bitmap bytes were added to Git.

Failed helper probes are separate and excluded from successful performance series: the first EventPipe launch inherited diagnostic suspend into the worker (fixed only in helper process environment); the first reflection probe selected an ambiguous Render overload; the dropdown probe needed actual focus; a helper-only build after switching references left an unusable output. A full build into a fresh output and subsequent UI controls passed. These failures are not claimed as product regressions or successful measurements.

Protected host was not read/modified/hashed. The primary working copy and untracked work were untouched. No distribution was published. Integration checks and coordinator review follow this source pin; R63-01/03/04 are not reopened, A61 gaps remain separately OPEN.
