# Runtime/settings acceptance matrix

All gates start OPEN at activation410b6e2; no old PASS is transferred to changed code.

| Gate | Scope | Required evidence |
| --- | --- | --- |
| A1 | Independent DS roles, optional roles, HKCU/env/TLS | Routing regression, actual safe configuration provenance |
| A2 | Actual producer/session/log/UI | Provider errors, cancellation/timeout, concurrent dedup, hidden-owner delivery and cleanup |
| A3 | Actual startup splash and logs | Actual entry process first paint/ready/close/failed startup, partition/retention regression |
| A4 | Non-Work ordering and window isolation | Current/stale phase barriers, owned HWND main/child proof |
| A5 | Settings consumers | Named consumer/handler, detached cancel/apply, original changed fields, uncertain reread |
| A6 | RU/EN/ET and accessible UI | Named surfaces/captions/keyboard, captured draft culture, available native DPI |
| A7 | Legacy IPC/runtime failures | Source contract, authenticated bounded transport, requested page, cold-worker/reproduction |
| A8 | Handoff/readiness | Own changed-scope build/regressions, source/tree/binary identity, owned cleanup |

USER_DEFERRED: publication, real domain and external endpoint tests. DS_buh is
confirmed unavailable and will not be retried. No ordinary operator/native-domain
or full B20/post-B20 acceptance is implied by controlled checks.
