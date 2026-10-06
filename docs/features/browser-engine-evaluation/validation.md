# WEB-EVAL-01 — validation and limits

Task `docs/tasks/agent-b-browser-engine-evaluation.md`, assignment `6151b50d305dda97fa9d57c314c2fe2943da3183`, starting checkout `416a31360218c9f3bbd8035f140e0b6a2e8d913a`. Logic and C# visual were implemented before new Checks/scenario matrix. Only two assigned roots changed. Existing production solution/tests/projects, B14 and coordinator files remain untouched.

**NOT REVIEWED preserved checkpoint:** coordinator update `8da6d3a18045e0b3f805866e83f8a917b9a61bd9` subsequently paused WEB-EVAL-01. All runtime results below executed before that update, on the assignment snapshot plus local experimental files. Its 113 incoming consolidation/coordination files are coordinator work, not this executor's diff. Source-linked browser host/contracts were not changed by that update. No combined-source/production verification is claimed and no further GUI run was started after learning of the hold.

## Executed automated checks

`dotnet run --project experiments/browser-engine-evaluation/Checks/Evaluation.Checks.csproj -c Release --no-restore`: **29 executed / 29 PASS / 0 FAIL / 0 SKIP, native exit 0**. Each case has 10 s bound; network client budgets 5 s, stalled-read/disposal assertions 1 s. This executable references only Core, not WPF/WebView2, and never starts Runtime. Coverage:

- Actual neutral bounded binary protocol roundtrip and oversize header rejection.
- Current trusted main document/session/capability, one current reply, independent well-shaped wrong capability rejection.
- Main frame/foreign origin/same-origin different document refusal; stale navigation/session/reply/closed-owner rejection.
- 16-pending bound, duplicate message refusal and capacity release on reply.
- Malformed/duplicate/unknown/version/action/kind/ID/UTF8 payload refusal without outward exception.
- file/javascript/data/HTTPS/credentials/other loopback origin denial.
- Real TCP fixture static/form/POST-save/redirect, actual server save count.
- Active stalled read/accept cancelled and drained on owner dispose; oversize body rejected before body allocation.

Five explicit experimental projects (Core/Harness/CefBaseline/Supervisor/Checks) built in Release with **0 warnings/errors** immediately before the coordinator update. Harness/CEF publishes succeeded without Runtime/schema hooks. Framework-dependent x64 no-symbol publications and inventories are documented in [measurements](measurements.md).

Focused `dotnet format` then `--verify-no-changes --no-restore` passed for own files: Core BridgePolicy/FixtureServer; Harness Program/EvaluationView/NativeInput; Supervisor Program; Checks Program. CEF/BrowserProtocol source links were **excluded** from formatting. No wholesale formatting or production source rebuild was performed.

## Explicit finite Runtime/GUI matrix

`& experiments/browser-engine-evaluation/RunMatrix.ps1 -Prefix final`: **13 scenarios completed with expected supervisor results, script exit 0**. This does not mean every optional GUI assertion passed; physical keyboard is explicitly blocked. Actual [sanitized records](probe-results.csv) and deadlines/metrics are retained.

| Scenario | Expected | Actual |
| --- | --- | --- |
| Three cold/three warm single view | Static DOM, redirect, JS form validation, fetch POST/save and neutral reply, cookie; popup/download/foreign navigation denied; finite exit | 6 completed, child exit 0, one server save/accepted proposal per run; cleanup zero members |
| Three-view cold/warm | Same fixture/workflow in each native view, bounded shared environment | 2 completed, child exit 0, 3 server saves/accepted proposals per run; maximum 10 job processes; cleanup zero |
| Runtime absent | Finite Unavailable, no installer/profile/meaningful navigation | Injected detection-unavailable branch, child exit 0, Unavailable; real Runtime remains installed. No uninstall/clean-machine proof |
| Initialization unavailable | Actual API failure for missing experiment Runtime directory, observed typed error | WebView2RuntimeNotFoundException → InitializationUnavailable, child exit 0; no installation attempted |
| Cancel initialization | Caller cancellation after native view creation starts, dispose/drain or supervisor bound | Cancelled, child exit 0, ownerReleased true, cleanup zero members |
| Owner close during pending navigation | Observe pending task, invalidate owner, close/dispose | OwnerClosed, pendingNavigationObserved true, child exit 0, cleanup zero members |
| Deliberate harness hang | External supervisor terminates only owned job by 8 s, drain at most 5 s | Child exit 1 expected, deadline true, clean true, supervisor exit 0, 8,014.43 ms. Hang precedes Runtime initialization; not native Chromium hang parity |

Initialization/environment creation use 40 s owner budget with bounded observation of noncancellable native creation; external bound 60 s, 32-process/1 GiB job, scoped final cleanup. No foreign process termination, schema/registry/GPO/firewall changes or no-sandbox/certificate bypass. GUI automation is confined to this synthetic DocView harness. Probes defer on active DocView GUI processes. No screenshot/profile/cookie/dump/trace committed; checked CleanupProfiles removed own profiles after final cold/warm runs and no Evaluation process remained.

## Debugging and regression evidence

First three exploratory normal runs were killed at ~60 s by their independent supervisor and cleaned up. Diagnosis: querying WebView2.CoreWebView2 after Dispose from IsReady/final result path could throw, leaving explicit-shutdown WPF alive. Fix checks disposed **before** touching the native property and guarantees app.Shutdown in finally even if report/cleanup fails. Fixture networking additionally avoids capturing WPF synchronization context; no measurement attributes that independent improvement as the sole cause. Final ownerReleased result and all 13 actual terminal exits exercise this disposal regression. Earlier exploratory failures were not erased or counted as PASS; their ignored local artifacts are not completion evidence.

The physical keyboard attempt initially failed the scenario; it now reports the exact unmet prerequisite independently: the own-window foreground guard rejected input, so no key was injected into other applications. Final records show `KeyboardInput=false`, `KeyboardBlocker=OwnWindowNotForeground`. DOM focus remains a separately checked result; this change did not declare keyboard support verified.

Exporter initially matched extra earlier `final-cold-01/02` exploratory directories. It now selects the exact 13 scenario names, formats numeric CSV fields with invariant culture, and rejects incomplete matrices. Export ran successfully; full inventory aggregates and byte totals are reproducible from the declared algorithm. No raw runtime logs/exceptions/documents were exported.

## Named gates

| Gate | Status |
| --- | --- |
| WebView2 synthetic static/interactive functionality and app payload | Measured/verified within this harness |
| Strict full diagnostic collection/transmission disable through application settings | **FAILED** per primary source analysis; no privacy requirement change authorized |
| Actual production form CSS/JS/POST/SSO/redirect/frames/save validation | **UNKNOWN**, page sources/URLs deferred; simulator is not evidence |
| Physical keyboard/IME/accessibility/mixed-monitor DPI | **BLOCKED/UNKNOWN**, current actual DPI 96 and DOM focus/resize only |
| Production separate host HWND/IPC/job/fault/deadline equivalence | **UNKNOWN**, harness deliberately in-process |
| CEF versus WebView2 matched live timing/memory | **NOT MEASURED**, current unchanged host profile scope incompatible; package comparison only |
| Real absent-Runtime clean client and initial Runtime download/allocated disk | **UNKNOWN**, no Runtime install/uninstall authorization |
| Exact Runtime redistribution agreement/full native notice obligations | **UNKNOWN**, SDK license is separately verified, Runtime not redistributed |
| Network isolation, telemetry classification/zero diagnostics | **NOT CLAIMED**, short IPv4 own-job metadata cannot prove these |
| B14 production integration | **HELD**, this task does not activate it |

These limits permit an honest completed research recommendation; they do not permit a production switch. Read [candidate](migration-candidate.md) for required next task/whitelist and rollback requirements. No next implementation starts until coordinator review/assignment.
