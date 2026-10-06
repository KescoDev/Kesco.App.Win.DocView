# Desktop/web selection protocol v1

User requirement 02.10.2026. B09 owns external person/employee lookup adapters;
B10/B13 own electronic web forms. Rendering replaces legacy WebControl with a
modern browser adapter, for example Chromium. Engine controls and resources stay
outside Application/Domain. Production selector URLs remain deferred by the user.
This specification authorizes bridge/simulator work without inventing production
HTML. On 02.10.2026 the user selected CefSharp/CEF (BSD), with a separate WPF
browser adapter and application-owned Chromium distribution/update responsibility.
No package/version/runtime or production-page compatibility is yet verified.
The user subsequently allowed Microsoft WebView2 comparison and reaffirmed keeping
CefSharp if no material advantage is established. The retained engine, honest
license distinction and owned-process contract are recorded in
[ADR 0004](../adr/0004-chromium-adapter.md). Fault isolation is not a Chromium sandbox.

## Wire contract

DocView hosts `http://127.0.0.1:{port}/docview/v1/` for a short-lived session.
Controller captures lookup kind (person/employee), single/multiple mode, source
authorization context and exact allowed page origin. Session ID is opaque; a
cryptographically random capability is required in `X-DocView-Session` on requests.
The configured browser adapter delivers callback URL, session ID and capability
to the page; never log the capability or put it in a remote URL query string.
Production bootstrap must be negotiated with the real selector, not guessed.
Lifetime defaults to two minutes; owner close/cancel ends the session.

JSON UTF-8, maximum body 16 KiB. CORS permits only the configured origin, GET/POST,
Content-Type and X-DocView-Session. OPTIONS handles preflight. Capability validation
is independent of CORS. No network-wide binding, wildcard origins, directory dump
or unauthenticated callback.

- GET `sessions/{id}` returns `{version:1,sessionId,kind,multiple,state}`.
  States: pending/completed/cancelled/expired. No document or directory contents.
- POST `sessions/{id}/result`: `{version:1,kind:"person"|"employee",ids:[42,57]}`.
  IDs must be positive, unique and bounded; single mode permits at most one.
  Application resolves/rechecks every ID in the captured context. Web captions
  are not authoritative and are not accepted in v1. Accepting selection returns
  200 `{version:1,state:"completed"}`. Same-result retry is idempotent;
  a different completed result is conflict, never a second mutation.
  Preserve supplied ID order: an idempotent retry repeats the same ordered list.
- POST `sessions/{id}/cancel`: `{version:1}`; cancelled acknowledgement.
  Cancellation cannot replace completed selection.

Errors: bounded `{version:1,code}`. 400 invalid payload/version/IDs, 401 wrong
capability, 403 origin/authorization refusal, 404 unknown route/session, 409
conflicting completion, 410 expired/cancelled, 413 oversized body, 415 content
type, 500 sanitized adapter failure. No SQL, credentials, exception stack or page
content returned. 503 signals the bounded transport queue is full; the caller may
retry reading session state, but must not infer selection completion from overload.
Unknown protocol versions fail explicitly.

## Implementation and acceptance

Application owns neutral models and authorized-ID validation port. Infrastructure
owns HttpListener, loopback routes, protocol bounds and capability/origin checks.
A bounded single consumer serializes callbacks; handlers await validation, apply
deadlines and observe errors. Listener shutdown aborts reads and drains its task.
Presentation applies selection only to a still-current draft/session; closing or
editing invalidates the old session. No database access in HTTP handlers.

Contract tests: person/employee single/multiple, cancellation, denied/invalid IDs,
wrong token/origin, OPTIONS, oversized/malformed JSON, wrong version, duplicate/
conflicting result, expiry, late response and actual listener shutdown. Supervised
GUI: selector return/cancel/close and finite failure for unexpected web state.
Simulator success does not establish compatibility with production pages.

## Два канала результата

Пользователь 02.10.2026 потребовал оба варианта. Обычный внешний браузер не имеет
доступа к stdio процесса DocView. Он использует описанный HTTP listener, с exact
Origin, capability, CORS и проверкой ID. HTTPS/mixed-content/local-network policy
конкретного браузера проверяется при интеграции; не обходить её отключением защиты.

Встроенная CefSharp-страница может использовать `CefSharp.PostMessage` с JSON
строкой. Это сообщение в browser adapter, а не непосредственный доступ к stdio.
Host проверяет actual main-frame origin/capability и передаёт ограниченный proposal
по private stdio в DocView. Оба канала вызывают тот же WebSelectionSession/broker,
с тем же захваченным context, сроком жизни, ID-validation и единственным terminal
result. HTTP остаётся доступным встроенной странице, никакого DB/desktop API в JS.

Bootstrap: `window.postMessage` от адаптера содержит `type:"docview-bootstrap"`,
`version:1`, `sessionId`, `callbackUrl`, `capability`, `transports:["http","embedded-stdio"]`.
Передаётся только в exact origin текущего main frame; ни в URL query, ни в logs.
Production HTML должен поддержать этот контракт; его внедрение пока не проверено.

Embedded JSON: `{type:"docview-selection",version:1,messageId:"<guid>",
sessionId:"<guid>",capability:"<64 hex>",action:"result"|"cancel",
kind:"person"|"employee",ids:[42,57]}`. Размер до 16 KiB, максимум 100 unique positive
ID; cancel требует пустой ids. Host принимает только actual main frame,
не доверяет origin из JSON и не принимает неизвестные/дублированные fields.
До 16 pending messages, serial bounded parent consumer. Reply через exact-origin
postMessage: `{type:"docview-selection-reply",version:1,messageId,state,code}`.
Те же terminal/idempotent/conflict правила, что в HTTP. Late owner-close reply не
применяется к изменённому draft. Page-owned response deadline обязателен; пример
симулятора добавляется в фазе тестирования B10, а не вместо production страниц.
Current status: application sessions/validation broker, loopback transport and
SQL/simulation validation ports implemented in B10's logic phase; build verified
only. DesktopWebSelectionRuntime owns the broker/listener at application lifetime.
`DOCVIEW_WEB_SELECTION_PORT` explicitly enables a high loopback port (1024–65535);
missing configuration leaves selectors unavailable, binding failure is reported
without URL ACL/firewall changes or a silent retry. Trusted origins come from
`DOCVIEW_WEB_ALLOWED_ORIGINS`; form fallback is `DOCVIEW_WEB_FORM_FALLBACK`.
Listener startup occurs off the Dispatcher on one owned Task, drained on close.
Ordinary browser bootstrap/production page URLs remain deferred; no capability
is put in query/history and no replacement production HTML is invented.
Owned selector-View/draft wiring, new tests/GUI and production validation remain
pending under the mandatory stage sequence.

Private stdio is this application's choice for a directly owned parent/child host,
not a browser default. Named pipes would also be suitable for process IPC; they
would add endpoint discovery/access/lifetime contracts that this single owned host
does not need. Page → CefSharp JS bridge and host → DocView stdio are separate
steps. External pages always use the HTTP contract. Neither transport bypasses
the common captured Application session/ID validation. Private envelopes reject
duplicate members at every level in addition to unknown members, size/depth bounds.

### Combined-branch selector registration regression

DesktopWebSelectionRuntime.Register accepts the configured full selector page.
It first checks HTTP(S), absence of embedded credentials, and the exact allowed
scheme/host/port; only then it derives the authority for the strict listener.
Paths and query strings remain in browser navigation but never in Origin/CORS.
DesktopWebSelectionTests covers this boundary. Combined GUI validation uses an
owned synthetic page and actual CefSharp JavaScript for both return transports;
production HTML adoption remains a separate deferred gate.