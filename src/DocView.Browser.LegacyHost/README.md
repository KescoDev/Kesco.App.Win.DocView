# DocView.Browser.LegacyHost

Temporary .NET10 Windows x64 MSHTML/WebOC owned process; C# WinForms/STA only here.
Electronic forms and selectors default to this Legacy host. Private stdio protocol,
job/deadlines and the engine-neutral WPF adapter are reused unchanged.

**User-authorized domain-stand compatibility mode (12.10.2026).** Native HTTP(S)
navigation is enabled; managed allow-list enforcement is OFF by default.
`DOCVIEW_BROWSER_ENFORCE_ORIGINS=true` restores managed navigation checks.
Cross-origin resources are handled by native MSHTML/WinINet; this is not a sandbox.
TLS and Windows authentication keep their native behavior. Loaded is published
after native main-document completion, rather than immediately after Navigate.

There is no script bridge, environment/page-controlled executable, registry setup,
global IE policy change or cache/cookie clearing. WinINet user state can be shared.
One owned STA disposes COM/events; matching the verified parent's thread DPI context
precedes child creation. TopLevel=false and post-Show attachment checks preserve
WS_CHILD ownership. Ready also requires completion of the fixed internal about:blank;
its narrowly scoped initialization exception grants no IPC navigation permission.
This is fault/lifetime isolation, not a sandbox.

Selector answers in this host use only the original `Document.Cookie` contract:
native page-close → `DlgRez`/`RetVal` → encoded `%1E` records / `%1F` fields.
The host-private captured selector context supplies session/origin/capability;
none is injected into the page. Only selected IDs or cancellation cross stdio,
through the existing Application reauthorization pipeline. Captions and unrelated
cookies are not transmitted. HTTP and JavaScript callbacks are not alternative
answer sources in LegacyHost. Cookie replies retain exact session correlation and
actual main-document origin checks independently of the optional navigation list.

Configuration/removal/gates: [ADR0011](../../docs/adr/0011-temporary-legacy-ie-adapter.md).
Evidence: [A handoff](../../docs/features/legacy-ie-adapter/agent-a-handoff.md).
