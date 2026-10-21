# R63-02 final: UI synchronization and background cancellation

Follow-up executor: **Astra medium**, assigned once by the user; independent source/evidence reviewer: **Astra high**. Integration product pin: `668e46a6` in `codex/docview-rewrite`, with a tree identical to executor pin `b52fcb2c`.

2026-10-21. **READY_FOR_COORDINATOR_REVIEW: the reproducible R63-02 navigation slowdown is resolved in the measured scope.** Product/tests pin: `b52fcb2c3a66d70db5ea1fd68d38c93a1efcef3f`, following UI pin `b4328ba13bba97e74fa3e79bab817b47dd3147e5`. The investigation, unsuccessful controls and Phase1 residual are preserved in [the earlier report](r63-02-report.md); their OPEN status is historical. This does not close A61 gaps or live production SQL/SMB acceptance, and does not claim that every operation is faster or worker restart is impossible.

## Mechanisms and fix

Two mechanisms were demonstrated, rather than assuming that memory mapping or PDFium caused every old sample:

1. Editable page-number synchronization invoked redundant text selection and synchronous TSF work. A reproduced child hop spent approximately 105 ms in the selector before renderer dispatch. Publishing text before selection, grouping the edit, and coalescing reentrant Render after the outer transaction removes that redundant work. The history report retains the isolated SelectAll and EventPipe evidence.
2. Obsolete thumbnail/ROI requests killed a shared warm worker, making the next foreground page pay another worker startup/document-open cost. An additional race killed a worker when a canceled background request acquired the gate but had not touched transport. Both appeared in actual main/CtrlW traces, including the extended queued-dispatcher workload.

An additive background-rendering port now carries supersession separately from required owner/source/deadline cancellation. Only immutable snapshot-backed thumbnails and ROI opt in. Admission, queued requests and sending retain immediate cancellation. After a complete request flush, a superseded background operation may finish reading and validating its existing response within **50 ms**, while holding the serialized gate and source borrow. A successful fully drained result is discarded with cancellation before cache, overlay, metadata-notice or UI publication, and the synchronized worker remains available. No read is restarted after partial consumption and no stream read is detached from its owner.

Required owner/source cancellation, renderer disposal and deadlines remain hard. Invalid/error replies, wrong generation, partial send, transferred-but-unsent handles, or an expired grace still require the existing worker teardown/quarantine. An obsolete request canceled before any handle transfer or stream write can leave an existing idle worker intact. Foreground and private/editor cancellation retain their hard contract. The renderer allocation bound, native serialization, exact source bytes, quality, ROI/thumbnails, SQL0 and cacheOFF remain unchanged.

Source authority is published before cancellation callbacks can resume a pump inline. Owner cancellation terminates the thumbnail pump even when its captured demand token is default or an older link was disposed. These boundaries were exercised by deterministic regressions, not only by timing samples.

## Exact pinned comparison

[Complete final data](r63-02-final-performance.json) contains all 15 raw timing rows, mean/median/min/max/sample standard deviation, source counters, transport observations, geometry and functional checks. Sources: before `511691af`, reviewed `46e2c908`, final `b52fcb2c`. The same committed helper was rebuilt sequentially for all three sources; runs interleaved before/reviewed/final five times. No builds, compression, tests or other agent GUI runs overlapped the timed batch. OS cache was not controlled. Pixel digests for initial/main-last/child-random frames match across all 15 runs.

Native Release, PDF1000, source 50,829,781 bytes. Main was actually **2576x1408 Maximized**, child **1000x700**. Original pacing omits MemorySample and has no ContextIdle drains between initial/CtrlW/main-last/child499/main-return. Eight additional alternating hops follow; only those have a ContextIdle sentinel. The sentinel drains queued higher-priority dispatcher work, not all asynchronous thumbnails/ROI, and is not paint latency. One baseline run needed explicit page1 recovery; reviewed/final needed none. Natural-open checks are separate.

| Operation median, ms | before | reviewed | final |
|---|---:|---:|---:|
| Initial image | 566.52 | 986.75 | 1123.74 |
| CtrlW | 350.69 | 382.56 | 143.88 |
| Main last page | 63.23 | 53.67 | 55.32 |
| Original child499 | 62.53 | 25.20 | 29.21 |
| Main return | 138.56 | 35.55 | 32.38 |
| Close after extended workload | 244.51 | 254.72 | 305.40 |
| Extended repeat2 | 296.98 | 279.42 | 21.77 |
| Extended repeat3 | 279.50 | 294.40 | 27.41 |

Mean sum of all eight extended frame-ready hops: **1159.68 / 1675.80 / 386.86 ms**. Including each queued-dispatcher sentinel: **1234.79 / 1777.18 / 459.45 ms**. Thus the navigation cost was not merely deferred until after the awaited operation. Original child mean is **109.28 / 26.74 / 36.76 ms**; final is slightly higher than reviewed by median and higher by mean, and that difference is retained. Final original child range is **19.33-77.38 ms**, with no 125/250 ms sample in that step of this series. This is a finite comparison, not a universal tail-latency guarantee.

### Initial admission is not hidden

Initial-image means are **577.60 / 1039.75 / 1256.00 ms**, with final maximum **2028.05 ms**. Baseline lacks the mandatory full compressed-source admission introduced by A62. Within the reviewed/final pair, source-admission entry elapsed rows are:

- reviewed: 272.4252, 259.9535, 244.5609, 246.1739, 252.0084 ms;
- final: 1344.8855, 301.1811, 240.8575, 282.8116, 250.3821 ms.

Admission means are **255.02438 -> 484.02356 ms**. The remaining end-to-end initial interval after subtracting that measured admission is **784.72832 -> 771.97480 ms** by mean. That residual is not labeled pure UI or pure decoder time. The one large admission sample occurs before the first decoder request and before the new post-flush drain policy can run. Its exact external cause is not established; no OS/cache explanation is invented and no sample is excluded. The startup cost of complete source admission remains disclosed, rather than claiming all operations improved.

### Remaining conservative restarts

Total decoder worker starts in final rows are **[1, 1, 2, 4, 1]**, including the initial worker. Bounded successful drains are **[6, 5, 6, 4, 5]**. Source opens remain one in every final row and final source reservation is zero.

Final row2 has a fast thumbnail cancellation before PageRequestSent, followed by a replacement worker. Row3 contains two analogous pre-flush cancellations and one post-send cancellation of the resulting cold thumbnail request (66.95 ms elapsed), followed by replacement. The pre-flush trace does not distinguish individual prefix/json/flush substeps; transport or a transferred handle was conservatively treated as touched. The post-send stop is consistent with the bounded grace fallback while a cold worker starts. Required cancellation was not relaxed to suppress these cases. Worker-start observations can include background starts and are not automatically foreground critical-path counts.

Their visible outliers remain in the report: **main-return max314.40 ms, repeat4 max353.77 ms, repeat6 max326.82 ms**. These rare safe fallbacks coexist with the much smaller complete-workload mean. No claim of zero restarts, universal speedup or exact attribution of every historical31.5->124.9 ms sample is made.

## Safety and functional validation

- New background/lifecycle suite: **20 Native PASS**, zero failures/skips. Partial prefix and partial pixels (thumbnail and ROI) preserve the same PID after validated drain and produce a correct next frame; hung/invalid/error/wrong-generation replies terminate the worker. Queued cancellation and cancellation just after gate acquisition do not dispatch or kill another request. A transferred-but-unsent handle still forces teardown. Required/source cancellation and renderer disposal preempt grace. Synthetic mismatch outbox remains empty for canceled error replies.
- Synchronous provider tests cover source replacement/clear ordering, constructor owner cancellation with default caller token, and an adapter ignoring supersession: obsolete pixels do not enter visible rows or cache.
- Existing focused regressions: **152 Native PASS** before the final gate-boundary addition; **27 boundary/legacy renderer PASS** after it. These are overlapping suites, not summed as unique tests. The last20 include the final two error/generation fixture cases. Agent A separately ran **214 Native + 214 Managed PASS** on the final integration product pin; see [integration validation](r63-02-integration-validation.md).
- `a63-astra-final-functional-pdf1000.json` and `a63-astra-final-functional-tif1000.json`: natural main/CtrlW open without forced recovery, typed page/draft/Enter/dropdown/binding, latest navigation, actual nested dispatcher pump, and eight displayed-frame projections all PASS. TIFF is **583,949,642 bytes** under normal snapshot defaults. Each format admits one source and releases reservation to zero. Projection checks compare actual surface frame identity and non-null Image.Source after the sentinel, without CopyPixels in timed pacing.

Fake adapters verify no metadata reads during navigation and fake mismatch notices; this is not a production SQL/SMB trace. Full-page and strict write preflight are untouched. No Full/soak, production writes, real SMTP, print/scan or distribution publication occurred. Protected host was not read/changed/hashed; primary local/untracked work was preserved.

## Reproduction and artifacts

Raw final rows: `C:\docView_migration\artifacts\a63-astra-final-{before,reviewed,background}-{0..4}.json[.trace.txt]`. Build logs: `a63-astra-pinned-build-{before,reviewed,background}.log`. Context: `a63-astra-final-context.json`; helper flags and bounded wrapper are documented in [README](../../../tools/validation/memory-source-63/README.md). The standard helper initial sequence is unchanged; extra diagnostic/functional modes are opt-in.

Before timed runs, free disk was approximately3.56 GB and free RAM is recorded in the context JSON. An attempted deletion of our obsolete build outputs was rejected by automatic policy; no deletion was performed or retried. Only named, non-measured intermediate outputs were subsequently compressed using reversible NTFS compression. Compression completed before measurement; before/reviewed/background output trees and raw evidence were not compressed or removed.

Source/tests are frozen at `b52fcb2c`; this report/data are a separate documentation commit. See agent A's [integration validation](r63-02-integration-validation.md) for actual combined-branch checks. Coordinator acceptance is pending after push. R63-01/03/04 retain their existing accepted scope, while A61 and production gates remain separate.
