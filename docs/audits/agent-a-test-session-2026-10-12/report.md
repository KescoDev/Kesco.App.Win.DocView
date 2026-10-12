# Agent A — INCIDENT-48 and DB-WAIT-CURSOR-01, 12.10.2026

Status: scoped implementation and controlled/native-host checks; real remote
domain acceptance remains open. Source/tree/build pins and safe artifact hashes
are in report.json. The original user deployment identity remains UNKNOWN.
No claim that the original crash or PDF-save failure was reproduced.

| Item | Implemented / observed | Remaining acceptance gate |
| --- | --- | --- |
| INC48-1 | Standard DataGrid peers retained; read-only status uses a glyph instead of the bound ToggleButton implicated in the supplied stack. Actual main-window owned UIA run: 611 seconds, 944 cycles, 500 selections, 81 read-command attempts, no crash, normal exit. | Original intermittent null-item race was not reproduced; attempts are not proof of server-side read-state changes. |
| INC48-8 | Archive-save versus local-export captions distinguished; physical PDF preparation/staging handles Unicode/spaced names and preserves source; distinct geometry/rotation and malformed-PDF cleanup regressions pass. | Actual disposable native archive RPC plus UI reopen, encrypted PDF and original deployed failure remain unverified. Controlled SQL ports are not production save proof. |
| INC48-5 | Actual database type URI and original dbo.URLs keys 11/21/22 used on demand. Production ignores environment URI/port overrides. Legacy host default; managed allow-list OFF per explicit user instruction, optional strict restoration. Actual MSHTML loaded, followed an unlisted redirect and returned selector IDs through page-close cookies over private stdio. | Local registry DS_doc has zero populated type URIs and no URLs rows for 11/21/22. No real remote domain navigation, IWA authentication or form persistence proof. |
| INC48-9 | Owned source-search close captures foreground/input/focus and returns focus once after drain; avoids foreign foreground takeover. Actual SourceSearchWindow positive foreground restoration passed. | Native Alt-Tab, Esc, successful search and owner-shutdown negative matrix not fully verified. |
| INC48-6 | All 18 legacy tree resource icons exported and packaged; real header composition rendered at 100/150/200% raster scales without overlap. | Raster scale is not actual per-monitor DPI proof. |
| INC48-7 | Compact previous/current/total/next pager; first/last on context menu; editor page numbers remain lazy. | Full actual viewer/editor boundary-navigation GUI matrix remains open. |
| DB-WAIT-CURSOR-01 | Process-local counted activity acknowledged on UI dispatcher before connection work; released after reader/transaction/connection disposal. Shared adapter covers main/child WPF windows; entry paths cover read/write/autocommit/bounded RPC/stamp batch/workstation discovery/connection test. | See exact native read outcomes in report.json; no production write performed for cursor acceptance. Full representative mutation/compound workflow acceptance remains open. |

Legacy selection transport was verified against UrlBrowseDialog, PersonDialog,
UserDialog, CookieCollection and ExtendedBrowserControl. Exact DlgRez/RetVal names
and encoded %1E/%1F splitting are preserved. Only IDs cross the private pipe;
Application rereads directory captions/rights. No HTTP listener, URL ACL,
JavaScript bridge or HTTP callback is used by the desktop Legacy selection route.
New-form save observation retains its separate existing URL/DB confirmation;
selection cookies are not presented as proof of document persistence.

The original FileDownload→Stop handler prevented even ordinary native HTML loads;
it was removed. Ready, actual DocumentCompleted, page-close cookie capture,
session correlation and owned process drain remain separate checks. Default
navigation compatibility does not claim a sandbox. TLS/IWA remain native.

Failures were retained: initial sealed DataGridAutomationPeer build; temporary
proof build ambiguities; standalone top-level cookie-close tests; native browser
load timeouts before FileDownload fix; Main2 read-action route failure and Main3
focus harness failure; Focus1 foreground acquisition failure. Cookies1 exceeded
its deadline and required forced cleanup of its two owned processes; whole-tree
cleanup and mutex return were proven. Later passing runs exited normally.
Visuals1 ran an obsolete generic mode and is not accepted visual evidence.
Final Focus3 could not acquire native foreground (GetForegroundWindow returned
zero), so it did not exercise closing/restoration. Earlier Focus2 is a scoped
positive result, not a claim of final full foreground acceptance. No focus-lock
override or foreign-window activation was added to conceal that limitation.

Focused regressions: 165 passed, zero failed/skipped. Native cursor proof includes
actual registry-connected read-only SQL success/error/timeout/cancel, plus counted
parallel scopes in both completion orders and real owned main/child windows.
No real mutation was dispatched for cursor testing.

All execution uses finite owned-process supervision and a unique Local mutex.
Each run owns private TEMP/evidence and releases its mutex in finally. No foreign
processes/files were cleaned. No user document mutations, DDL, registry changes,
mail/print/fax sends or protected host edits. Existing user untracked files remain.
Private artifacts are kept outside Git; report.json records only safe metadata/hashes.

No publication performed in this package. Coordinator must build paired browser
components: the private cookie-only bootstrap is a protocol change, so replacing
only LegacyHost in an older publication is unsupported.

Separate previous logging handoff: codex/rewrite 7bec2b23 (raw file logging default,
logs subfolder) and 274cbefe (report) are not in this assignment baseline and were
not automatically merged. Existing publication remains unchanged.
