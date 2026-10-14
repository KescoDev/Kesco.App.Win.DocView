# B60 registry mail connector handoff

Supplemental user assignment, after mail-storage-failure: real connector using legacy registry configuration, error-class eligibility and legacy repeat suppression. No real mail test on this stand.

Default `ProcessPageRenderer` now creates and owns `FilePageCountMismatchOutbox.CreateRegistryConnected(logger)`. Existing explicit outbox injection remains passive unless a delivery factory is supplied. No Program/composition handoff patch is needed. Renderer shutdown drains its default outbox; injected ownership remains unchanged. Common JsonFileLoggerProvider uses registry fallback when no explicit validated SMTP options/injected transport exist.

Source changes are exclusively Infrastructure and focused tests. Atomic durable archive claim and single consumer prevent duplicate delivery of one record across renderers. Pending records without registry settings are retained; ambiguous delivery is not retried automatically. Common eligibility and 20-minute case-insensitive dedup replace old ten-minute category/event/type key. Existing three/minute common queue bound remains.

Detailed source/class matrix: `docs/audits/agent-b-menus-signalr-60-2026-10-14/legacy-error-mail-policy.md`.

Validation: 46 focused fake-transport tests passed, including prior renderer storage-failure tests; WPF Native Release build passed (one existing LegacyOwnerWindow nullable warning). Local evidence: `artifacts/mail-connector-60/mail-connector-60.trx`, `artifacts/mail-connector-build.txt`, `artifacts/mail-connector-wpf-build.txt`. Real registry configuration and SMTP delivery were intentionally not tested. No distribution, integration merge, GUI or SQL mutation performed.
