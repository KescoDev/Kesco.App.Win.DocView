# A-SINGLE-INSTANCE-01 — implemented startup, scoped runtime; console integration pending

Final product/tree and exact runtime manifests are pinned in the sibling [R2 report](../agent-a-non-fax-completion-r2-2026-10-10/report.md) and this report.json. No integration/moving-ref import or publication. This addendum does not close the unavailable matrix entries.

Legacy startup/launch anchors: `Kesco.App.Win.DocView/Program.cs::Main`, `Forms/MainFormDialog.cs` open-document/search/UDC callbacks; current decoder/dispatcher retain original supported XML fields and callback ownership. New identity/foreground behavior follows [DOCVIEW-SINGLE-INSTANCE-01](../../features/single-instance-requirements.md), rather than an inferred legacy deployment-root identity.

WindowsLaunchIpc production route is current Windows SID + SessionId + stable Kesco.DocView product. Paths/versions/working directory/log directory do not change owner identity. Election occurs before splash/configuration/SQL; peer SID/session is checked against the authenticated pipe peer. Existing bounded packet/queue/timeout/Unknown semantics are retained. Explicit synthetic invocation is a separate owned test namespace; --demo alone does not bypass election. This is product single-instance identity, not an agent stand lock.

Actual DocView.exe two-process proof checks actual HWND/count/foreground: visible secondary; minimized restore; tray restore; copied exe root forwarding; suspended primary timeout refuses duplicate UI/no retry; resume retains usable pipe; normal listener/queue drain; restart; simultaneous early starts elect one primary and queue until ready; owned crash releases kernel route. Eleven checks pass. Original broken pipe remained Broken when IsConnected=false and spun refusals; unconditional Disconnect resets it while retaining first-instance ownership. Actual forwarding proof separately checks no config/splash/SQL/UI before readiness, exact image121/page3 preservation and one execution/drain, using a controlled resident consumer and real copied executable entry.

Native owned popup activation now checks Win32 disabled-owner state as well as WPF ownership. Only visible/enabled popup in bounded actual owner chain and current PID can be activated/restored; return success requires actual foreground HWND. This covers IFileDialog, whose disabled owner is absent from WPF OwnedWindows/IsEnabled state. No title/process-name guessing, global input hook or foreign HWND input. Runtime native-modal foreground proof remains unavailable: controlled owned main cannot meet initial foreground precondition in this session. Source implementation is not a native-modal PASS.

| Matrix item | Disposition |
| --- | --- |
| Empty/default secondary activates actual visible/minimized/tray owner | PASS actual entry |
| Same SID/session, different copied deployment roots | PASS actual entry |
| Startup/race, live hung owner, normal drain, crash/restart | PASS actual entry |
| Original opendoc fields/readiness/one consumer execution | PASS actual entry; controlled resident consumer |
| Native/modal owned dialog actual foreground | NOT_RUN_FOCUS_PRECONDITION; native branch implemented |
| Actual different SID/session | BLOCKED_ENV; pure route identity regressions pass |
| Search/UDC callback full GUI with active real primary | NOT_RERUN; inherited contracts, separate permitted callback fixture still required |
| --console before forwarding/WPF/SQL; parser/help | INTEGRATION_PENDING_B_TYPED_CONTRACT |
| One owned diagnostic host/transport/heartbeat/drain | INTEGRATION_PENDING_B_TYPED_CONTRACT |
| Typed document/page/save queue-I/O-render hooks | INTEGRATION_PENDING_B_TYPED_CONTRACT; protected host unchanged |
| Existing DataAccess all execution start/end records and original parameters | INTEGRATION_PENDING_B_TYPED_CONTRACT; no new SQL/replay |
| Console configuration adapter/explicit HKCU save; full file-level stream | INTEGRATION_PENDING_B_TYPED_CONTRACT; ordinary startup stays read-only |
| Actual --console parallel launch/exit/version refusal | NOT_RUN until assembled typed host/protocol |

No B console files/ABI are present in this separate A branch. Do not invent reflection ABI/stubs or interpret empty launch as console. Narrow pinned handoff/transfer is required by ownership38. CONSOLE-RAW-01 ordinary console projection must receive raw source SQL/parameters/configuration data when integrated; file/export/email/Git stay protected. Current report contains no source credentials or production data. B translations/electronic-form UI are separate ownership gates.

All final successful invocations have normal exit, whole owned tree/pipes drain and unique Local mutex return; no foreign cleanup or global lease. Explicit synthetic actual-entry tests do not prove live domain SQL. R2 independent menu/stamp/retention/imageless source work is complete; console assembled implementation is honestly pending, and full single-instance acceptance awaits the matrix gates above.
