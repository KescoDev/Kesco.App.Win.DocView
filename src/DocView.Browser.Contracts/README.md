# DocView.Browser.Contracts

Framework-neutral private stdio contract between the owned Chromium host and its
desktop adapter. Depends only on .NET; contains bounded framing, DTO validation and
exact origin policy. No WPF/CefSharp/DB references. Application business contracts
remain separate. Bootstrap capabilities must never enter logs or URL queries.
Only the browser host and Infrastructure transport use this protocol. Tests belong
to B10's verification phase after its complete logic/visual work; none added yet.
See [ADR 0004](../../docs/adr/0004-chromium-adapter.md).
