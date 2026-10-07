# DocView.Browser.LegacyHost

Temporary .NET10 Windows x64 MSHTML/WebOC owned process; C# WinForms/STA only here.
Default electronic forms and all selectors retain Chromium. Private stdio protocol,
job/deadlines and the engine-neutral WPF adapter are reused unchanged.

**Controlled POC, real navigation BLOCKED.** Native child/resize/focus/Close/EOF and
explicit denial are implemented. Every allowed Navigate returns
`LegacyResourcePolicyUnverified`; disallowed origins return `OriginDenied`.
No page is loaded, no Loaded event is manufactured and no selector authority is
granted. The separate runtime proof demonstrated working x64 WebOC/JS but four
cross-origin resource GETs escaped managed Navigating. Removing this gate requires
proven native resource interception and the full negative matrix.

There is no script bridge, environment/page-controlled executable, registry setup,
global IE policy change or cache/cookie clearing. WinINet user state can be shared.
One owned STA disposes COM/events; matching the verified parent's thread DPI context
precedes child creation. TopLevel=false and post-Show attachment checks preserve
WS_CHILD ownership. Ready also requires completion of the fixed internal about:blank;
its narrowly scoped initialization exception grants no IPC navigation permission.
This is fault/lifetime isolation, not a sandbox.

Configuration/removal/gates: [ADR0011](../../docs/adr/0011-temporary-legacy-ie-adapter.md).
Evidence: [A handoff](../../docs/features/legacy-ie-adapter/agent-a-handoff.md).
