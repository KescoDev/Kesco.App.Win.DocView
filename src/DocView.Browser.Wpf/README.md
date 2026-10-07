# DocView.Browser.Wpf

C# WPF presentation adapter for electronic forms and embedded selectors. Creates
a native placeholder and owns `OwnedBrowserProcess`; no CEF/native decoder is
loaded into main DocView. Domain/Application remain UI-neutral. Requires its owner
to attach before ShowAsync and await DisposeAsync on the Dispatcher before close.
Viewport/focus use a coalescing capacity-one queue. Selection endpoint is borrowed;
its draft owner invalidates it on edit/close. HTTP and embedded stdio proposals call
the same Application session, not different permission logic. Uses Infrastructure
and Browser.Contracts, no direct SQL or production-page configuration. Native
HWND attachment, actual loopback HTML rendering and owner shutdown are GUI-verified.
Full airspace/DPI/focus matrix and production pages remain deployment/parity gates.
See [protocol](../../docs/integrations/desktop-web-selection.md) and
[ADR 0004](../../docs/adr/0004-chromium-adapter.md).

ElectronicFormDisplay may choose the separately installed LegacyHost through a
startup-captured exact-origin configuration; constructor compatibility and this
engine-neutral adapter are unchanged. Selectors still use Chromium. The Legacy
POC currently rejects navigation explicitly; its runtime/network/lifecycle evidence
and remaining gates are in [ADR0011](../../docs/adr/0011-temporary-legacy-ie-adapter.md).
