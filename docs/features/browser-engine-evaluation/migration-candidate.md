# WEB-EVAL-01 — migration candidate, not production authorization

Research outcome: WebView2 Evergreen is a strong **application payload** candidate and ran static/interactive synthetic fixtures. It does **not pass the strict application-settings-only privacy requirement** described in [options-and-privacy](options-and-privacy.md). Real server forms remain UNKNOWN. Therefore retain current CEF in production; consider separate versioned CEF distribution for app-update savings under a new assignment. Do not silently change the user's privacy condition.

## Proposed future owner/whitelist

Only after coordinator/user decision on the privacy blocker and an explicit new task, propose A-owned production files:

- `src/DocView.Browser.Host/DocView.Browser.Host.csproj`: dependency change, exact notices, x64 loader/runtime detection.
- `src/DocView.Browser.Host/Program.cs`: asynchronous environment creation on owned STA, pre-creation options, same private stdio and bounded writer/commands, finite failure without silent installer.
- `src/DocView.Browser.Host/Hosting/BrowserOwnerWindow.cs`: retain owner PID/HWND validation, native embedding, command acknowledgements, current bootstrap and terminal session barriers.
- `src/DocView.Browser.Host/Hosting/RestrictedHandlers.cs` or newly assigned `Hosting/WebView2RestrictedHandlers.cs`: origin/frame/resource/permission/popup/download/certificate handlers and process-failure notices.
- Explicitly assigned browser adapter/IPC tests and docs (`docs/adr/0004-chromium-adapter.md`, integration protocol, deployment, source notices); shared DIV only if behavior actually changes, under its single owner.

Conditional, only if actual compatibility tests require it: `src/DocView.Infrastructure/Browser/OwnedBrowserProcess.cs`/`BrowserProcessJob.cs` for profile/crash retention and runtime subprocess/job interaction; `src/DocView.Browser.Wpf/Controls/NativeBrowserView.cs` for proven native airspace/focus/DPI changes. Application/Domain, B13/SQL/imaging/B14 roots and selector authorization broker should not need an engine dependency or altered DB access pattern. This is a proposed review scope, **not the current whitelist**; exact test file names and ownership must be supplied in the new task.

## Mapping to preserve

| Current CEF point | WebView2 candidate | Acceptance gap |
| --- | --- | --- |
| Cef.Initialize / Cef.Shutdown in owned host | CoreWebView2Environment + controller disposal only inside same separate host | Native creation is not cooperatively cancellable; parent 40/20/65/5 s deadlines, job tree termination and all IPC task drains must remain proved. In-process harness does not prove this. |
| ChromiumWebBrowser HWND embedded into desktop parent | WPF WebView2 native controller inside the owned child window | Parent owner validation, physical Resize/Focus commands, native airspace, DPI and keyboard matrix must be verified in actual separate-process composition. |
| RequestHandler/ResourceRequestHandler | NavigationStarting, FrameNavigationStarting, WebResourceRequested | Exact configured origin/current callback exceptions, redirect identity, permitted data/blob semantics must be preserved or recorded in shared DIV before change. Prototype intentionally restricts to numeric loopback HTTP. |
| LifeSpanHandler/DownloadHandler/auth/cert defaults | NewWindowRequested.Handled, DownloadStarting.Cancel, permission/certificate refusal | Actual callback timing/reentrancy, renderer failure and external-scheme blocking require production-host tests. |
| CefSharp.PostMessage + actual main frame | Core top-level WebMessageReceived, not frame event; same strict EmbeddedSelectionProposal parser | Existing pages may call CefSharp.PostMessage and listen to window.postMessage. Prototype uses chrome.webview message event. A carefully origin-scoped compatibility bridge or negotiated page change is required; do not inject privileged objects into every future frame. |
| Fixed window.postMessage bootstrap/reply | Preserve existing wire and target origin; WebView2's PostWebMessageAsJson is a different page event transport | Prototype tests neutral envelope shape, not unchanged server-page bridge compatibility. Capabilities must never enter URL/logs. Session, main frame, bounded pending IDs and stale-reply barriers must survive. |
| Application broker and HTTP transport | Unchanged captured authority, ID validation, idempotence and server ownership | No synthetic “save” or Loaded notice substitutes for authoritative server re-read/B13 workflow. |

## Deployment, compatibility and rollback

Evergreen presence/API version must be detected on each client and checked against supported Windows/.NET10/desktop prerequisites; Edge Stable executable is not the production Runtime. Missing Runtime is a named unavailable result, not a silent downgrade or installation. Shared private .NET runtime contract (ADR 0010), .NET/imaging workers, native notices and clean-machine verification remain separate. Security updates must stay enabled and responsibility be documented.

Before switching: exact Runtime terms/notices approval; privacy requirement resolution; actual authorized production form/cookie/SSO/redirect/frame/save validation; separate owned host job/IPC and cancellation tests; keyboard/IME/accessibility/mixed DPI; cold/warm/per-view process memory; profile/dump retention and scoped cleanup; safe return/cancel for selectors; supported runtime upgrade test. None is proven by payload ZIP or synthetic HTML.

Rollback should select the previously verified complete CEF dependency/host package before creating a view, with matching version/notices and no in-flight page/session reuse. Close/kill/drain the failed owned host, invalidate its capabilities, then recreate an explicitly chosen engine; do not replay a form POST/save or silently fall back during a live transaction. No mixed CEF/WebView2 in main DocView or changed server-visible workflow. Rollback loader/config implementation itself needs its own authorized task.
