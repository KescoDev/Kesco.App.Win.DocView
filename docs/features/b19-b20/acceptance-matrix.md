# B20 acceptance matrix

Pinned starting product0c9df0a/tree1a48d800; task aa25842. This is a working
evidence matrix, not a Complete claim. Current productc71fa52; private package4fdb22f; separate user
self-contained packagebb2640f. See [checkpoint report](../../audits/agent-a-b19-b20-domain-2026-10-09.md)
and adjacent JSON for exact trees/hashes/commands/first errors. Neither is full acceptance.

| Mandatory area | Source / contract | Implementation / tests | Runtime evidence and gate |
|---|---|---|---|
| B01–B18 workflows and commands | migration-progress.csv; migration-agent-plan §§1–23 | Audit accepted scoped at e3bfce70ab8c48a91ce42d3784cf5acfb919ba3d; 21 findings, 4P1/15P2/2P3 | Revision27 assigns remediation to B; all 21 remain gates until reviewed implementing pins/evidence. This audit does not cover new A code |
| Last merge ownership/close/render context | MERGE-VAL-05 product0c9df0a | Pinned source review +22 focused tests | Accepted scoped report aa528f26;35 native HWND96DPI, keyboard11 +20thumbnail phases; not production acceptance |
| B19 storage/default/cancel/malformed | settings-inventory.md; original SettingsDALC and registry | Latest150 targeted tests PASS/0FAIL/0SKIP on dbb95e5; WPF build PASS. Load order/defaults, web/note toolbar, last viewport, fax/workflow original-column ports implemented | Actual controlled Load/Fax windows included in19 GUI PASS. Main load GUI43 checks then child-isolation assertion; foreground retries refused. Full child/toolbar/native GUI remains gate |
| Locale / SQL captions | LanguageDALC, existing SQL fallback | SID-only language update; owned model and culture/caption adapter; strict live typed-header locale | a338468 actual developer-build RU→EN→ET→RU and EN/RU sorted-title priority/Columns Escape pass; complete formatting/native SQL Apply and domain SID remain gates |
| Unified commands and contexts | command-ui-matrix.md; ArchiveShellViewModel | Existing shared capabilities/ICommand; missing workflows disabled | No/single/multi-selection and keyboard checks scoped; complete80-command parity needs source + runtime evidence |
| DPI/high contrast/long texts | Legacy UI composition and UIA contracts | Existing uniform visuals + passive localization | Native96 available;150/200 and paired same-scenario legacy captures unavailable unless actual desktop/context exists |
| DS roles/source precedence | DB-CONNECTIONS-LEGACY-01 / SOURCE-02; user trust default / DIV165 | Independent DS_*; HKCU REG_SZ/REG_EXPAND_SZ wins, env only absent; invalid/type/access fail; absent TrustServerCertificate defaults true, explicit false/Encrypt/auth retained.15 targeted PASS/0SKIP | Actual production resolver/factory SELECT1 succeeded for DS_user/doc/person on current stand. DS_buh user-confirmed unavailable. B actual routing and ordinary domain/full queries still required; sealed packages predate new contract |
| Logs and SQL notification admission | LOG-SQL-NOTIFY-01 | Readable default true; retention1-3/max72h; date/run files; common30s one-log/one-show admission, bounded duplicate cache; actual logging and junction tests pass | Actual nonmodal WPF SQL error and Load/Fax19 GUI checks pass; B boundary publication/shared presenter/outer-log cleanup still gate |
| Legacy startup splash | STARTUP-SPLASH-01 / DIV164 | Exact embedded legacy GIF verified; first-paint/ready/error/cancel/shutdown lifecycle, RU/EN/ET, WPF layout | 29 actual GUI checks PASS, native96; independent cwd and screenshot. B product startup/forwarding, real config/SQL and future package gates open |
| Release distribution | ADR0010, Publish-DocViewStand | Existing clean pinned private-runtime and independent self-contained RCs; manifest/SBOM/licenses/ZIP; further publication USER_DEFERRED | Earlier actual main/static/private runtime, native TIFF/PDF helpers and owner EOF checks passed scoped; current developer build is not a new RC. Cancelled a338468 publication is not deliverable; no clean-machine/engine-navigation/production inference |
| Deployment preflight | Existing config/env contract; read-only metadata SQL | Actual Microsoft.Data.SqlClient probe; no GetIP/settings initializer; finite owned job | 25 actual restore/package/config/readonly/error assertions pass; local SQL major16; ordinary operator/domain validation cannot follow from VM |
| SQL2008R2 provider/TLS/isolation | Original SQL/server-visible patterns | Source-compatible queries/writes; finite cancellation | REQUIRED real10.50 server/provider/auth/TLS and representational data; SQL2022 is insufficient |
| Archives/native save/recovery/coexistence | Installed master/WSC/Kesco_XP; production save ports | Existing native flow, recovery and consumer seams | Scoped local evidence only; real SMB ACL, independent old/new clients, conflicts/rights revoke mandatory |
| Web EForm/IE/Chromium/cookies/UDP | Browser origins/engine mapping and source protocols | Isolated hosts; opt-in IE POC | Test-domain allowed hosts/cookies/selection/notification ports REQUIRED; production endpoints deferred |
| Print/UDC/scanner/fax/EWS | Original adapters and explicit opt-ins | Existing flows; preparation only | USER_DEFERRED real devices/drivers/mailbox/recipients; no send/install authorized by preparation |
| Bounded reliability/performance | Explicit corpus/deadlines and parent+worker metrics | Small synthetic TIFF/PDF IPC, helper EOF, demo settings, 25 restored-copy checks | Private receipts include bounded parent/worker CPU/memory/handles; concurrent timings are not a comparative benchmark; full post-B20 audit stays open |
| Upgrade/rollback | Original person/operator settings and immutable documents | New binary folder, read-only legacy import, Version1 compatibility, ZIP verifier | Own folders/settings fingerprints only; no document rollback or domain backup inferred |

B20 remains InProgress until mandatory dependencies and external gates are
closed with exact evidence or scope is explicitly changed by the user.

## Pinned B remediation gates

Source: e3bfce70ab8c48a91ce42d3784cf5acfb919ba3d findings.json; original product0c9df0a. Current A code was not audited there. Historical/suspected failures remain diagnoses, not newly reproduced defects.

| ID | Priority | Finding | Evidence kind at base | Current acceptance gate |
| --- | --- | --- | --- | --- |
| BGA-001 | P1 | Legacy launch/IPC dispatch is absent | SOURCE_CONFIRMED | OPEN: B exact implementation pin + scoped evidence or specific remaining gate |
| BGA-002 | P2 | Internal message send is limited to Work; Document child lacks the entry | SOURCE_CONFIRMED | OPEN: B exact implementation pin + scoped evidence or specific remaining gate |
| BGA-003 | P2 | Fax UDP/file invalidation has no native desktop consumer | SOURCE_CONFIRMED | OPEN: B exact implementation pin + scoped evidence or specific remaining gate |
| BGA-004 | P2 | Current editor Mail and crop/subset Print are not composed | SOURCE_CONFIRMED | OPEN: B exact implementation pin + scoped evidence or specific remaining gate |
| BGA-005 | P1 | Native replace/copy and previous printed rendition replacement remain gated | SOURCE_CONFIRMED | OPEN: B exact implementation pin + scoped evidence or specific remaining gate |
| BGA-006 | P1 | Native merge and image/document/eform delete lack full-facts mutation adapter | SOURCE_CONFIRMED | OPEN: B exact implementation pin + scoped evidence or specific remaining gate |
| BGA-007 | P2 | Selected native Save does not implement remainder replacement | SOURCE_CONFIRMED | OPEN: B exact implementation pin + scoped evidence or specific remaining gate |
| BGA-008 | P2 | Native missing-group completion is not implemented | SOURCE_CONFIRMED | OPEN: B exact implementation pin + scoped evidence or specific remaining gate |
| BGA-009 | P2 | UNC Download publishing is unavailable | SOURCE_CONFIRMED | OPEN: B exact implementation pin + scoped evidence or specific remaining gate |
| BGA-010 | P2 | PDF archive release-mark output remains bounded to 64 MiB/1024 pages | SOURCE_CONFIRMED | OPEN: B exact implementation pin + scoped evidence or specific remaining gate |
| BGA-011 | P2 | Fax properties are incomplete and raw status/date/bool are displayed | SOURCE_CONFIRMED | OPEN: B exact implementation pin + scoped evidence or specific remaining gate |
| BGA-012 | P3 | Fax Save/Mail stay enabled on empty/no-selection state | RUNTIME_CONFIRMED | OPEN: B exact implementation pin + scoped evidence or specific remaining gate |
| BGA-013 | P2 | Mails/Fax/SystemFolder/Scaner are not common workspace contexts | SOURCE_CONFIRMED | OPEN: B exact implementation pin + scoped evidence or specific remaining gate |
| BGA-014 | P2 | Native PrintDoc/eform-only print preparation is absent | SOURCE_CONFIRMED | OPEN: B exact implementation pin + scoped evidence or specific remaining gate |
| BGA-015 | P2 | Native scan-file folder uses SystemFolder metadata/format semantics | SOURCE_CONFIRMED | OPEN: B exact implementation pin + scoped evidence or specific remaining gate |
| BGA-016 | P2 | Native post-save OpenForm/SlaveForm callback is a fixed refusal | SOURCE_CONFIRMED | OPEN: B exact implementation pin + scoped evidence or specific remaining gate |
| BGA-017 | P1 | Native Save materializes entire directories and refuses above 1024 choices | SOURCE_CONFIRMED | OPEN: B exact implementation pin + scoped evidence or specific remaining gate |
| BGA-018 | P2 | BUI-F06 remains an unresolved intermittent readiness failure | SUSPECTED_UNVERIFIED | OPEN: B exact implementation pin + scoped evidence or specific remaining gate |
| BGA-019 | P2 | catalog-worker-startup-read-flakiness remains unrooted | SUSPECTED_UNVERIFIED | OPEN: B exact implementation pin + scoped evidence or specific remaining gate |
| BGA-020 | P3 | BUI-S04 repeated maximize/restore remains unverified | SUSPECTED_UNVERIFIED | OPEN: B exact implementation pin + scoped evidence or specific remaining gate |
| BGA-021 | P2 | Fax read/unread toggle and batch read mutation are absent from the desktop | SOURCE_CONFIRMED | OPEN: B exact implementation pin + scoped evidence or specific remaining gate |
