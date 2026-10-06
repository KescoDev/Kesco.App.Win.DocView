# DocView browser evaluation (WEB-EVAL-01)

**Paused / NOT REVIEWED checkpoint** under `docs/tasks/agent-b-combined-validation-hold.md` at coordinator update `8da6d3a`. Do not run new probes or continue implementation while A validates the combined source. Commands below describe reproduction for a future authorized evaluation; this local research is not included in the combined merge.

Isolated .NET 10/C# WPF harness, no XAML, no production composition changes. WebView2 SDK **1.0.4258.31**. Read-only source link of `BrowserProtocol.cs` compiles unchanged neutral types without writing production outputs. Core has no browser/WPF dependency; Checks is headless. NuGet may copy unused WinForms SDK assemblies, but the harness uses no WinForms UI/API. No assets are stripped for a size claim.

Run from repository root:

```powershell
dotnet run --project experiments/browser-engine-evaluation/Checks/Evaluation.Checks.csproj -c Release
& experiments/browser-engine-evaluation/Publish.ps1
& experiments/browser-engine-evaluation/RunMatrix.ps1 -Prefix sample1
# Or explicitly one scenario:
& experiments/browser-engine-evaluation/Probe.ps1 -Scenario normal -Run sample-one -Profile sample-profile -Views 1
& experiments/browser-engine-evaluation/Inventory.ps1 -Source experiments/browser-engine-evaluation/.local/publish-webview -Label sample-inventory -Zip
& experiments/browser-engine-evaluation/CleanupProfiles.ps1
```

Use unique run/inventory prefixes; scripts refuse overwriting them. Publish.ps1 also refuses an existing output. For an intentional rebuild of code, explicitly publish the chosen experimental project to its existing `.local/publish-*` path after ensuring its own processes exited; no asset removal is required.

Build/test never starts or installs Runtime. Probe is explicit and uses only synthetic loopback fixtures, numeric temporary ports and its own `.local/profiles`. Runtime detection limits the API to Stable WebView2 Runtime; no Edge Stable browser executable fallback. Machine enterprise overrides are not modified. No real cookies, OS-primary-account SSO, documents or credentials. Pre-environment custom crash reporting and per-view SmartScreen-off settings do **not** promise zero telemetry. Exact SDK license/NOTICE retained; Runtime is not redistributed or relicensed as BSD.

Supervisor owns a kill-on-close Windows job, 32 process / 1 GiB committed bound; harness waits for its admission gate before native creation. Normal scenario 60 s external bound (40 s owner), hang 8 s, drain 5 s. Only job members are terminated. Supervisor samples current job process working/private bytes and IPv4 TCP row counts at ~100 ms; no body capture, TLS interception or traffic classification. Other DocView GUI presence defers Probe. A process launch or Loaded event alone is never success: scenario assertions and actual finite exit are required.

The native character test refuses SendInput if this harness window is not foreground; a blocked physical keyboard check is reported explicitly. DOM validation/fetch POST/save/bridge/cookie/redirect/resource/popup/download/navigation/resize/focus checks are independent. `absent` is injected unavailable detection, `init-failure` is a real missing Runtime directory call, `cancel` cancels native view initialization, `owner-close` observes pending navigation, `hang` deliberately stalls the harness before Runtime init to test supervisor. No production native hang equivalence claim.

`.local`, bin/obj/packages/profiles/traces/screenshots/dumps are not committed. CleanupProfiles deletes only the verified experiment-local ordinary directory after owners exit; rejects reparse roots/descendants. Temporary profiles intentionally survive adjacent cold/warm measurement runs and are then deleted. Cold is fresh profile/process, not purged OS cache. CEF baseline is a separate source-linked packaging comparison, **not** executed: its current host would write outside these two roots to the production browser profile location. No CEF performance claim is inferred from WebView2 measurements.

See [plan](../../docs/features/browser-engine-evaluation/implementation-plan.md), [measurements](../../docs/features/browser-engine-evaluation/measurements.md), [validation](../../docs/features/browser-engine-evaluation/validation.md) and [candidate](../../docs/features/browser-engine-evaluation/migration-candidate.md). The in-process harness is not the production HWND/IPC/job isolation contract. Actual forms/auth/save and strict privacy remain gates.
