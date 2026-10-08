# A-COMPLETE-1518 — матрица завершения 08.10.2026

ACTIVE. Source start: 6760f89 (coordinator task commit), product 614c811; общая база 832a782. Ветка А: codex/agent-a-b15-b18-completion-2026-10-08. Пользовательский untracked DocumentEditingHostService.cs сохранён. Б первым использует общий стенд; до STAND_RELEASED здесь только source work, без builds/tests/GUI/SQL/hardware diagnostics.

Матрица соответствует пунктам 20–23 migration-agent-plan (5/6/5/5), а не количеству окон. Ниже состояние написанных исходников; новый пакет ещё не собирался и не тестировался. А не заменяет B13/B14 или shared startup; точный запрос — integration-request.md, раздел completion. Для последовательной передачи стенда создан [запрос Б #3](https://github.com/KescoDev/Kesco.App.Win.DocView/issues/3); последняя прочитанная публикация Б f36cf94 не содержит STAND_RELEASED.

| Пункт | Existing source/UI | Остаток реализации / подключения | Runtime gate |
| --- | --- | --- | --- |
| B15.1 sender | EwsMailboxOptions: Windows credentials, configured allowed senders; composer selection | B binds authorized mailbox/options; no account mutation implemented | разрешённый mailbox/send-as; административная подмена отдельно |
| B15.2 compose/transport | EwsMailboxClient streams all finished attachments; composer HTML markup buttons | B finished archive Email preparation; basic markup editing is not WYSIWYG | endpoint + Windows-auth identity + test recipients |
| B15.3 audit/send/correlation | SaveOnly/CreateItem → one SendItem; UID SentItems lookup; callback for original audit rows; durable no-replay | B persists intent-to-original-LogEmail mapping and supplies fresh Email/audit/mark holds | B archive Email preparation; actual EWS |
| B15.4 correspondence | Bounded FindItem/GetItem/GetAttachment, atomic no-overwrite local download, one streaming subscription, reconnect/late-selection protection | B configures folders and owns borrowed HttpClient/EWS lifetime | configured folders and authorized mailbox |
| B15.5 entry/resend | Captured Reply/Forward context and response-draft protocol; explicit original forward attachments; gated MarkResend | B SendDocs/Mails routing, response membership callback and DIV activation | B shared wiring/DIV; EWS |
| B16.1 captured render | IPreparedRasterPrint, exact order/physical-size checks; real XPS raster writer and shared fit/original/hard-margin layout | B actual crop/transform/annotation/stamp producer and held finished source | B renderer/finished holds |
| B16.2 native adapter | IsolatedWindowsPrintAdapter/NativePrintProcess/STA worker: actual job ID, status/cancel; no retry; retained staging cleanup | B worker startup/deployment and configured queue; Accepted survives staging cleanup failure | permitted printer/driver; DIV no uncertain retry |
| B16.3 preview/settings | Lazy queue choices; RasterPrintPreview; all changed settings clear stale preview; explicit job cancel/cleanup | B preview calls same layout with actual captured rendered pixels | configured printer capabilities |
| B16.4 forms | PrintFormSelection; explicit unavailable | actual template routing contract; no IE POC activation | genuine EForm renderer/template service |
| B16.5 UDC/Return | UdcReturnWorkflow + B HeldUdcSaveRequestFactory; isolated read-only UDC v6 profile inspection | Actual native job/file/callback inspector and matching original target remain required; profile alone is not completion proof | configured UDC driver/profile + B native save |
| B16.6 PDF24 | SyntheticPrintPdf only | genuine adapter only with established installed driver/profile contract | PDF24 installation/capability inspection after stand handoff |
| B17.1 folder provider | DirectoryIncomingFileSource fixed local; IsolatedNetworkIncomingFileSource + async helper for UNC | B dedicated worker deployment and actual node/factory wiring | authorized root; B node composition |
| B17.2 readiness/events | Original remote read hold + bounded immutable local copy; job deadline; coalesced watcher refresh; selection-version preview guard | Run targeted local/UNC readiness/replacement/cancel/drain regressions | local/UNC fixture availability |
| B17.3 list/preview/import | actual window and ordered held streams; B13 bridge | valid mixed format native new/add route through B producer | B native save/requisites binding |
| B17.4 scanner | legacy device handlers empty; simulated scanner | inspect real environment/API first; replacement spec/DIV | device/API not established; no guessed WIA/TWAIN |
| B17.5 new/add/order | captured mode/target and signed refusal | exact native target/rights/source lifecycle wiring | B fresh target/readiness/archive authority |
| B18.1 state/rights | SqlFaxWorkspaceStore, direction/raw status/unsaved separation | native configured operator policy | authorized actual policy/settings |
| B18.2 list/file | Lazy store + bounded late-file retry in DirectoryFaxFileLocator; UNC source can be supplied | B configured FaxPath and current operator policy | FaxPath/share and B composition |
| B18.3 mutations | Captured original fields/rights, UDP invalidation, gated exact MarkResend UPDATE | Real configured use cases; B records established-outcome DIV | synthetic-row stand after handoff |
| B18.4 save/mail | FaxSaveWorkflow; FaxMailResendCapture + accepted receipt gate | B native requisites/save/association and persisted original fax-mail binding | B native save/contact; EWS |
| B18.5 sender | SqlLegacyFaxSender exact nonquery RPC/ADO types/optional Code; status-only return remains Unknown; no guessed cancel | Actual server identity/status contract before native activation | procedure/server config/test number not implied by master installation |

## Source/protocol findings

Legacy CreateEmailControl.cs: Exchange2010_SP1 + UseDefaultCredentials, ExtendedPropertyDefinition(1, String), all attachments before SendAndSaveCopy, SentItems Created subscription followed by ItemId/ConversationId audit update. The current adapter must retain this sequence/identity and never issue an uncertain resend. Direct EWS SaveOnly CreateItem with attachment streams followed by SendItem is documented as the SDK sequence: https://learn.microsoft.com/en-us/exchange/client-developer/exchange-web-services/how-to-add-attachments-by-using-ews-in-exchange . No Graph/SMTP replacement. Legacy primary-address mutation remains disabled until separately authorized; configured already-authorized sender only.

MERGE-VAL-04 report stays on d2ae453 as coordinator requested; prior 148 tests / 44 recovery checks are baseline evidence, not new-package execution. Four old harness failures remain recorded there. Initial test status here: NOT_RUN (source work).

## Prepared focused verification (NOT_RUN)

New test sources cover EWS request bytes/order/UID, response draft/attachment/update protocol, lost-send reconciliation, foreign-folder and attachment rejection, subscription replacement, atomic partial-download failure, UI reentrancy, actual raster layout pixels and original fax RPC types/optional parameters. The existing supervised GUI harness has a separate `-CompletionNative` case: the real isolated XPS writer, independent XPS reopen/raster sampling, captured order and Auto orientation, driver-DPI transfer and stale preview invalidation. It submits no spooler job. Synthetic raster producer evidence cannot establish B's archive renderer, annotations or physical printing. A dedicated async incoming-worker validation entry is provided under tools/validation/completion-a-2026-10-08/IncomingHost; actual UNC fixtures still need sequential stand access.

Remaining source/runtime investigation after stand handoff: installed scanner API/device, UDC/PDF24 capabilities and permitted synthetic fax rows. No unsupported device protocol or electronic-form renderer is invented to make the matrix appear complete. Final handoff/source SHA will follow focused builds/tests and available corrections; this document is not that final handoff.
