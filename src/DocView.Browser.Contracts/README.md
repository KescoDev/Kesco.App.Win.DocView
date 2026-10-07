# DocView.Browser.Contracts

Framework-neutral private stdio contract between owned native browser hosts and their
desktop adapter. Depends only on .NET; contains bounded framing, DTO validation and
exact origin policy. No WPF/CefSharp/DB references. Application business contracts
remain separate. Bootstrap capabilities must never enter logs or URL queries.
Only browser hosts and Infrastructure transport use this protocol. Existing
DesktopWebSelectionTests cover strict framing/duplicate/unknown/partial input.
The temporary Legacy POC reuses v1 without eval/DOM or new command kinds and denies
selector bootstrap/replies. Chromium remains default; Legacy navigation is gated.
See [ADR0004](../../docs/adr/0004-chromium-adapter.md) and
[ADR0011](../../docs/adr/0011-temporary-legacy-ie-adapter.md).
