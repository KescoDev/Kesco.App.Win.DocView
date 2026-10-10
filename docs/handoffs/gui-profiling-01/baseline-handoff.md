# B-GUI-PROFILING-01 handoff — three-run baseline

User reduced repetition count to three. Executed product 538610d1e42a8366bf166190b6a40bef83f10aec, unchanged GUI runner/route across three sequential runs, 233 steps each. All routes reached primary-close; failed actions remain explicit. GUI route times 407233.0924 / 303820.9591 / 365645.2893 ms; arithmetic mean 358899.78026666673 ms. No full successful scenario mean.

[Report and final implementation-review request](../../audits/agent-b-gui-profiling-01-2026-10-10/report.md), [machine report](../../audits/agent-b-gui-profiling-01-2026-10-10/report.json), [artifact pins](../../audits/agent-b-gui-profiling-01-2026-10-10/artifacts.json).

[Sorted observed calls](../../performance/gui-profiling-01/observed-calls.csv), [three action values and means](../../performance/gui-profiling-01/averages.csv), [per-boundary totals](../../performance/gui-profiling-01/operation-means.csv), [failures and long-action priorities](../../performance/gui-profiling-01/weakness-register.csv), [coverage gates](../../performance/gui-profiling-01/operation-coverage.csv).

Highest long successful actions: preview thumbnail width/reflow/scroll/restore (12.402 s PDF1000; 10.240 s TIFF1000; 10.038 s TIFF200), editor opening PDF1000 (9.520 s), four restored rotations mega TIFF (8.921 s). Main splitter keyboard routes and ID-search timed out; print chooser preparation refused. Inspect UIA/admission correctness before inferring product hangs or rights/driver causes.

[Additional resize task proposal](resize-commit-task-proposal.md): defer expensive resize-driven work during mouse hold and perform one latest-state commit on release, especially editor thumbnails; Preview already has ShowsPreview. Current UIA/keyboard routes do not test physical hold. Three actual gesture measurements requested for its acceptance.

367 original process receipts, one metadata-unreadable result preserved. Separate read-only CIM postmortem confirms PID reuse; no owned process remains unverified. STAND_RELEASED only for these invocations; no shared guard, foreign cleanup or moving A imports.

Four script regressions PASS, runner cleanup self-test exit 0, PowerShell parser errors 0. Protected product file unchanged; all product source read-only; user experiments preserved. Source-integrity check: 11 files unchanged. Private raw evidence persists outside TEMP under C:\docView_migration\artifacts\AgentB-GuiProfile\Evidence. Self-contained automation ZIP C:\docView_migration\DocView-GuiProfile-Automation-3runs-20261011.zip; no SDK required, no product/corpus/credentials included.

Baseline delivered with explicit remaining coverage/telemetry gates; not exhaustive method, pixel, domain or production acceptance. Pure-library shares UNKNOWN without correlated spans. Real SQL/SMB domain run and user-deferred hardware/EWS endpoints are not claimed. Coordinator: review the report, assign corrective product work and the next pinned Managed/Native LibTiff comparison separately.