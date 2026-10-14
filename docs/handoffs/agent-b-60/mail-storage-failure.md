# R60-B04 — notification storage failure isolated from display

Final B product/test pin: `4aa24ad1` (includes clipboard `67ff6649`). Owner A should use this B pin in the next combined checkout, not the earlier bbcfd56f or 84dcf00c pin. No new A-owned product patch is required by this fix; previously supplied composition/display/menu artifacts still apply as specified in premerge-fixes-60.

## Reproduced before

At coordinator base f844a744, two real-worker tests inject IOException and UnauthorizedAccessException via IPageCountMismatchOutbox. Both fail at RenderArchiveCompatibleAsync's notification await after the worker produces a valid frame. Before log: `artifacts/mail-failure-before.txt` (2 failures).

## Corrected behavior

ProcessPageRenderer retains the physical page/byte observation independently of notification persistence. Only IOException and UnauthorizedAccessException from notification admission are handled. Event **2119 ArchiveMetadataNotificationWriteFailed** reports failure without raw path/exception message; the recovered frame is returned. Event 2118 is already WorkerBinaryIdentity and is not reused.

A separate notification semaphore admits only one attempt at a time. After storage failure the renderer defers further notification attempts for **one minute**, shared across its images/pages. A later display demand may retry at the boundary; no timer, background queue or retry loop is created. No further file writes or notification-failure logs occur during that cooldown. Deferred notices are not marked persisted, sent or successfully deduplicated. If no later demand occurs, no automatic retry is promised.

The outbox's existing twenty-minute cache is unchanged: only durable admission populates it. Recovery persists PendingConnector, and subsequent successful admissions use the original legacy suppression window. Event 2117 explicitly says accepted by the pending connector or legacy duplicate suppression, **not sent**. It is never emitted for failure, deferred retry or cancellation.

User cancellation and renderer shutdown are linked into notification admission; cancellation wins if an interrupted filesystem operation reports an IOException. Other exceptions propagate. Strict private/import decoding remains separate and rejects mismatched metadata. No SQL writes, dialogs, SMTP, packaging or cursor changes.

## Verification and integration boundary

- Native focused tests: **12 passed**, covering both injected storage errors, four concurrent thumbnail demands without repeated attempts/logs, actual source-current validation, immutable metadata, strict private IntegrityViolation, real filesystem failure followed by persistence at 60 seconds, unchanged twenty-minute durable suppression, cancellation and IO-during-cancellation, and clipboard regression tests.
- Native WPF build: **PASS, 0 warnings, 0 errors**.
- Structured receipt: `docs/audits/agent-b-menus-signalr-60-2026-10-14/mail-failure-receipt.json`.
- TRX: `artifacts/mail-failure-60/mail-failure-verified.trx`. Intermediate test failures are retained: initial assertions used an already occupied telemetry ID and expected the wrong existing private-source exception type. Those assertions were corrected; the private-source behavior was not relaxed.
- No GUI, full corpus, Full/soak or live SQL repetition. A owns final combined navigation/thumbnail bounds and actual input acceptance under R60-I01.

The older final-combined-source.json is explicitly HISTORICAL and excludes this fix and the later clipboard fix. A must publish its new combined pin after applying owned artifacts and selecting this B pin. R60-B04 is submitted for coordinator review; no product integration merge or distribution has been performed.
