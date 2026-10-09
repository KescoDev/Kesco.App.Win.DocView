# Required test-domain inputs — B19/B20

Preparation only. No real domain deployment or native production acceptance is
claimed. Keep credentials, operator names/SIDs, cookies, document paths/content
and detailed traces out of Git. Record actual values in an operator-owned private
configuration; this checklist records status and purpose only.

| Input / owner | Status | What must be supplied or verified |
| --- | --- | --- |
| Test DNS/domain, Windows x64 host/OS and ordinary operator | REQUIRED | Dedicated test host, interactive RDP context and non-admin launch; administrator VM result is insufficient |
| Operator Windows SID mapping | REQUIRED | Exactly one `Инвентаризация.dbo.Сотрудники` mapping, valid language RU/EN/ET and original application rights; no account creation/grant in preflight |
| SQL DNS/instance/version | REQUIRED | Independent full `DS_user`/`DS_doc`/`DS_person` values; per-key HKCU SOFTWARE Kesco then same process env if absent. Original cross-database contexts/rights preserved; actual SQL2008R2 10.50 test endpoint |
| SQL provider/TLS | UNVERIFIED for domain; local stand smoke passed3 roles | Published Microsoft.Data.SqlClient version and negotiated compatibility under ordinary identity. Per user, absent TrustServerCertificate defaults true; explicit false and Encrypt retained, no server option changes |
| Accounting directory | REQUIRED if used | Independent full `DS_buh` value; no derivation from DS_doc, no authentication/TLS override |
| Archive/SMB paths and read fixture | REQUIRED | Existing archive catalogs/replicas, a permitted TIFF and PDF fixture, ordinary read ACL, mapping/rights revocation scenarios; keep raw paths in private input |
| Native save fixtures and rollback owner | REQUIRED, later phase | Dedicated mutable documents/work/fax records, approved original master/WSC/Kesco_XP endpoint and rollback owner; local installed dependencies are not domain acceptance |
| Web origins/engine selection/session | REQUIRED | `DOCVIEW_WEB_ALLOWED_ORIGINS`, `DOCVIEW_WEB_FORM_FALLBACK`, `DOCVIEW_WEB_FORM_ENGINES`; permitted selectors and existing cookies; real navigation/rights prerequisites. Existing IE POC is not a completed adapter |
| UDP / IPC / notification addressing | REQUIRED | Existing `DOCVIEW_WEB_SELECTION_PORT`, employee/person selectors, `DOCVIEW_NOTIFICATION_LOCAL_IPV4` and `DOCVIEW_NOTIFICATION_SERVER_IPV4`; test ports/free binds verified by later owned app, no automatic firewall changes |
| Incoming fixture root | REQUIRED if used | `DOCVIEW_INCOMING_ROOT`, test-only read files and authorized work destination; no general-directory cleanup |
| Print / UDC / scanner / fax | USER_DEFERRED | Actual approved printer (`DOCVIEW_NATIVE_PRINTER`), existing drivers/devices, UDC destination, fax folder IDs and mutable fixtures; no installation or send in preparation |
| EWS / recipients | USER_DEFERRED | Dedicated mailbox/test recipients/transport credentials through approved private mechanism; no automatic enablement or real mail |
| Legacy coexistence and clean machine | UNVERIFIED | Independently installed old/new clients, ordinary rights and no SDK/global .NET10 dependency; test domain rather than dev VM |
| B01–B18 remediation | OPEN | 21 findings in accepted pinned audit `e3bfce70ab8c48a91ce42d3784cf5acfb919ba3d`; reviewed implementing SHA + evidence or concrete gates required |

Current local inputs do not authorize substituting production servers or admin
credentials. Supply the missing inputs together after reviewing the scoped release
receipt/runbook. Package hashes must come from a trusted handoff independently of
the downloaded ZIP; matching a ZIP to its own adjacent hash is not a trust chain.
