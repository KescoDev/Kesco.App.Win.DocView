# Browser engine evaluation — coordinator assessment, 06.10.2026

User requests review of CEF footprint and an alternative, including WebView2 only
with attention to disabling telemetry. This is an assessment and experimental
assignment, not approval of a production engine switch.

## Verified repository evidence

Read at B `a3ab6145f55707af61c564f5ec096527e3ee6609`:
- Host csproj: CefSharp.Wpf.HwndHost 152.0.100, .NET10 WPF x64.
- BrowserOwnerWindow enables JavaScript and handles CefSharp.PostMessage;
  source requires an interactive bridge, not merely text layout.
- ADR 0004 records the earlier CEF choice and separate owned-process contract.
- deployment-stand.md reports 652454913 bytes (~622 MiB), ZIP 266.1 MiB,
  with a shared private .NET/WindowsDesktop runtime. These are executor-reported
  artifact measurements, not independently reproduced in this review.
- User-reported legacy 55 MB and libcef nearly 400 MB were not independently
  measured here.
- B's latest code correction remains accepted; B14 production integration is held.
- A remains on B14-IG2 at `39a7770b43dedf6590a831acd3b094f4eaa0b55b`.

## Provisional technical conclusion

WebView2 Evergreen can remove bundled Chromium from each DocView distribution:
the Runtime is installed separately and shared on the client. This shifts the
runtime cost; it does not remove disk/memory cost or first-install/update traffic.
Fixed Version brings back an app-owned runtime. Do not promise 55 MB total.

Microsoft's privacy documentation says required diagnostics remain independent
of the optional Windows diagnostics setting. App APIs control SmartScreen and
custom crash reporting, not an overall zero-data mode. Browser policies do not
generally apply to WebView2. Therefore WebView2 is a size candidate but is NOT
approved as satisfying a strict no-telemetry requirement. Runtime/SDK licenses
must be evaluated separately. No production data or URLs are needed for the probe.

litehtml and HTML Renderer are candidates for restricted HTML/CSS display.
They must pass actual form requirements before being proposed as replacement
for the current interactive browser; synthetic rendering alone proves no parity.
Another distribution option is a separately installed versioned CEF dependency:
it reduces repeated app-update transfer while retaining initial engine footprint.

Sources read on 06.10.2026:
- https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/data-privacy
- https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/distribution
- https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/evergreen-vs-fixed-version
- https://learn.microsoft.com/en-us/deployedge/webview2-enterprise
- https://learn.microsoft.com/en-us/deployedge/microsoft-edge-webview-policies
- https://github.com/litehtml/litehtml
- https://github.com/ArthurHub/HTML-Renderer

## Coordination

Activate only WEB-EVAL-01 in `docs/tasks/agent-b-browser-engine-evaluation.md`.
Exclusive executor roots:
`docs/features/browser-engine-evaluation/` and
`experiments/browser-engine-evaluation/`.
All production browser code, shared projects/config, B13, SQL and B14 wiring
remain unchanged. This independent task supersedes B's global wait within those
two roots only. It neither activates B14 nor accepts a production migration.
Review the published handoff before assigning implementation or further work.
