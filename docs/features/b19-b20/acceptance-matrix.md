# B20 acceptance matrix

Pinned starting product0c9df0a/tree1a48d800; task aa25842. This is a working
evidence matrix, not a Complete claim. Exact final source/package/test references
are added in the A handoff after the implementation and available runtime checks.

| Mandatory area | Source / contract | Implementation / tests | Runtime evidence and gate |
|---|---|---|---|
| B01–B18 workflows and commands | migration-progress.csv; migration-agent-plan §§1–23 | Existing consumer/ports, per-feature tests and DIV | B independent audit pending exact published SHA; do not infer coverage from moving HEAD |
| Last merge ownership/close/render context | MERGE-VAL-05 product0c9df0a | Pinned source review +22 focused tests | Accepted scoped report aa528f26;35 native HWND96DPI, keyboard11 +20thumbnail phases; not production acceptance |
| B19 storage/default/cancel/malformed | settings-inventory.md; original options + SettingsDALC | WorkspaceDisplay tests, catalog boundary tests, language/legacy layout tests | Available targeted runtime pending current exact source; unresolved inventory items remain visible |
| Locale / SQL captions | LanguageDALC, existing SQL fallback | SID-only language update; owned model and culture/caption adapter | RU/EN/ET native GUI, formatting/edit input coverage pending; real domain SID gate |
| Unified commands and contexts | command-ui-matrix.md; ArchiveShellViewModel | Existing shared capabilities/ICommand; missing workflows disabled | No/single/multi-selection and keyboard checks scoped; complete80-command parity needs source + runtime evidence |
| DPI/high contrast/long texts | Legacy UI composition and UIA contracts | Existing uniform visuals + passive localization | Native96 available;150/200 and paired same-scenario legacy captures unavailable unless actual desktop/context exists |
| Release distribution | ADR0010, Publish-DocViewStand | Private runtime / main / imaging / Chromium / opt-in IE / read-only probe; manifest/SBOM/licenses/ZIP | Actual clean-source RC and SDKless main/helper checks pending; no self-contained-parity inference |
| Deployment preflight | Existing config/env contract; read-only metadata SQL | Actual Microsoft.Data.SqlClient probe; no GetIP/settings initializer; finite owned job | Local metadata/archive check only; ordinary operator/environment validation cannot follow from admin VM |
| SQL2008R2 provider/TLS/isolation | Original SQL/server-visible patterns | Source-compatible queries/writes; finite cancellation | REQUIRED real10.50 server/provider/auth/TLS and representational data; SQL2022 is insufficient |
| Archives/native save/recovery/coexistence | Installed master/WSC/Kesco_XP; production save ports | Existing native flow, recovery and consumer seams | Scoped local evidence only; real SMB ACL, independent old/new clients, conflicts/rights revoke mandatory |
| Web EForm/IE/Chromium/cookies/UDP | Browser origins/engine mapping and source protocols | Isolated hosts; opt-in IE POC | Test-domain allowed hosts/cookies/selection/notification ports REQUIRED; production endpoints deferred |
| Print/UDC/scanner/fax/EWS | Original adapters and explicit opt-ins | Existing flows; preparation only | USER_DEFERRED real devices/drivers/mailbox/recipients; no send/install authorized by preparation |
| Bounded reliability/performance | Explicit corpus/deadlines and parent+worker metrics | Risk-specific local checks | Current package/close/worker restart checks pending; mandatory full post-B20 UI/perf audit stays open |
| Upgrade/rollback | Original person/operator settings and immutable documents | New binary folder, read-only legacy import, Version1 compatibility, ZIP verifier | Own folders/settings fingerprints only; no document rollback or domain backup inferred |

B20 remains InProgress until mandatory dependencies and external gates are
closed with exact evidence or scope is explicitly changed by the user.
