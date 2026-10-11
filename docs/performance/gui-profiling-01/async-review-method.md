# Async/UI audit method and authoritative references

The deliverable is a text report, not a chart. Five identical complete scenario runs; arithmetic mean `(t1+t2+t3+t4+t5)/5`. All raw times and outcomes remain available. No successful mean from fewer than five comparable successful observations. Main focus: application/UI orchestration outside image-library internals. Codec/worker boundaries stay visible separately.

## Patterns to investigate

| Pattern | Evidence required in DocView | Important distinction |
| --- | --- | --- |
| Sync-over-async (`Result`, `Wait`, `GetResult`) | Reachable call on a live UI Dispatcher, blocked message response, continuation waiting for that Dispatcher | Completed task access or isolated worker entry point is not automatically a UI defect |
| Synchronous SQL or SMB metadata/open/list work before the first await | Caller thread plus correlated operation and UI response samples | An `Async` method name does not guarantee that its synchronous prefix is cheap |
| Independent requests awaited serially; N+1 per-row queries/probes | Dependency review, repeated operation count, correlated timings on a real network | Do not parallelize dependent work or a shared non-thread-safe connection |
| UI continuations perform large mapping/sorting/collection replacement | UI samples and source route; size and repeated layout/change notifications | Awaiting slow I/O can leave UI responsive; continuation work can still block it |
| Unbounded fire-and-forget work or redundant refresh/selection loads | Overlapping operation IDs, growing backlog, repeated identical work and actual lifetime | Task.Run is not proof of isolation or bounded concurrency |
| Cancellation cannot interrupt the provider; new work queues behind obsolete work | Switch/cancel/close reproduction, queue wait, late result and cleanup observations | Correct stale-result rejection can coexist with long waits for obsolete I/O |
| Dispatcher re-entry or long callbacks/lock-held state publication | Live UI-response stalls and specific callback path | A gate or dispatcher call alone does not demonstrate a deadlock |
| Repeated SMB Exists/metadata/enumeration, per-item synchronous probes | Real authorized share, item count, file-boundary spans and repetition | SQL/SMB client elapsed does not isolate server CPU or network RTT |
| Synchronous logging/high-frequency diagnostics on UI path | Matched diagnostic run with explicit observer/logging overhead | Keep baseline policy identical; do not silently disable logs for a faster result |

References used, researched 2026-10-10:

- [Microsoft: WPF threading model](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/advanced/threading-model): UI work cannot be interrupted by input; dispatcher work must stay small.
- [Microsoft: asynchronous programming scenarios](https://learn.microsoft.com/en-us/dotnet/csharp/asynchronous-programming/async-scenarios): asynchronous I/O, CPU work and independent task composition have different requirements.
- [Microsoft: async and UI deadlocks](https://devblogs.microsoft.com/dotnet/await-and-ui-and-deadlocks-oh-my/): blocking the synchronization context can prevent a required continuation.
- [Microsoft: asynchronous file I/O](https://learn.microsoft.com/en-us/dotnet/standard/io/asynchronous-file-i-o): use asynchronous stream operations for I/O; metadata/open/enumeration still need separate scrutiny.

## Source candidates, not established performance defects

- `LatestOperation.RunAsync` serializes adapter loads behind one gate and cancels superseded work. Review whether the concrete SQL/SMB providers promptly observe cancellation. A cancellation-ignoring old load can delay the new selection despite correct revision guards. `DisposeAsync` also waits for that provider; measure cancel/close independently.
- `DirectoryIncomingFileSource.ListAsync` enumerates a directory and probes each supported entry for every keyset page (bounded at 50,000). The local implementation runs off UI; remote calls are isolated. Nevertheless repeated pages may repeat network enumeration/probes. Establish route/call counts on actual SMB before recommending changes.
- `DocumentStampOverlayService.ReadPageCoreAsync` performs Signature.Read **before and after** Stamp.Page and validates exact revision/rows. `DocumentContentCatalog.RevalidatePageAsync` also deliberately checks live page authorization/revision before cached pixels. High signature/stamp/page SQL counts therefore include required correctness checks, not automatically duplicate work. Review potential batching/coalescing only with an explicit fresh-authorization, rotation/revision and stale-result contract; do not remove these checks, enable caches, or change server-visible SQL patterns to improve a benchmark.
- `Program.Startup` checks completion before its final GetResult after application.Run. This is not evidence of a live UI deadlock. Worker entry-point GetResult calls are likewise distinct from a live WPF event handler.

## Interpretation

External action elapsed, SQL client time, file boundary time, worker roundtrip and nested spans overlap. Never sum them into a fabricated total or infer codec blame by subtracting incompatible clocks. Each operation group reports its five per-run observed totals, counts and mean separately. Not all methods have telemetry: executed instrumented calls are measurable, uninstrumented methods and missing spans are explicitly UNKNOWN.

External WM_NULL response probes run every 100ms with a 250ms deadline against the owned main window. They measure message-pump response including scheduling/probe overhead, not actual pixel paint or input handling, and can miss shorter stalls. Correlate with action Stopwatch ticks and inspect source before attributing a UI block. Raw logs are private; exported data allowlists timing/correlation fields only.

Every final report must end with the agent's assessment of suspiciously long UI operations and this request: **Coordinator, analyze the correctness of the implementation of each flagged operation, including dependencies, cancellation, queue lifetime and Dispatcher work, before assigning optimizations.** Distinguish measured defects from source-review hypotheses.

PreviewViewModel.RotateAsync reloads the current page through LoadAsync with a new quarter-turn and clears Frame before awaiting the pipeline. Zoom likewise changes requested resolution and reloads. The rotate-restore route measures four quarter-turns together, not one rotation. Review repeated decode/metadata publication and cancellation before optimizing; preserve fresh authorization/revision checks and cache OFF.
