# A-COMPLETE-1518 — матрица завершения 08.10.2026

ACTIVE. Source start: 6760f89 (coordinator task commit), product 614c811; общая база 832a782. Ветка А: codex/agent-a-b15-b18-completion-2026-10-08. Пользовательский untracked DocumentEditingHostService.cs сохранён. Б первым использует общий стенд; до STAND_RELEASED здесь только source work, без builds/tests/GUI/SQL/hardware diagnostics.

Матрица соответствует пунктам 20–23 migration-agent-plan (5/6/5/5), а не количеству окон. Existing означает проверенную исходную реализацию, не native/production acceptance. А не заменяет B13/B14 или shared startup; точный запрос — integration-request.md, раздел completion.

| Пункт | Existing source/UI | Остаток реализации / подключения | Runtime gate |
| --- | --- | --- | --- |
| B15.1 sender | MailDraft, sender choices; legacy primary-address helper изучается | configured authorized mailbox binding, no account mutation | разрешённый mailbox/send-as; административная подмена отдельно |
| B15.2 compose/transport | IMailTransport, immutable all-attachment capture, passive composer | EWS 2010 SP1 SOAP/native transport, bounded streamed attachments; HTML formatting | endpoint + Windows-auth identity + test recipients |
| B15.3 audit/send/correlation | DeliveryCoordinator durable no-replay, SqlMailBusinessAudit | SaveOnly/CreateItem+SendItem, UID SentItems reconciliation, original audit correlation from producer | B archive Email preparation; actual EWS |
| B15.4 correspondence | catalog membership, lazy session, owned reconnect | native EWS bounded page/body/attachment read + streaming subscription | configured folders and authorized mailbox |
| B15.5 entry/resend | composer/history factories; no native reply/forward/IPC route | source-backed reply/forward context, shared SendDocs/Mails wiring request; DIV proposal resend/cleanup | B shared wiring/DIV; EWS |
| B16.1 captured render | PrintRequest, page/layout/crop/form capture | actual pixels/layout/prepared output pipeline | B renderer/finished holds |
| B16.2 native adapter | IPrintAdapter and durable Unknown | isolated finite Windows printer/job adapter, status/cancel | permitted printer/driver; DIV no uncertain retry |
| B16.3 preview/settings | lazy preview and modeless window | native enumeration/settings, snapshot-equivalent output/preview | configured printer capabilities |
| B16.4 forms | PrintFormSelection; explicit unavailable | actual template routing contract; no IE POC activation | genuine EForm renderer/template service |
| B16.5 UDC/Return | UdcReturnWorkflow + B HeldUdcSaveRequestFactory | native job/file/callback correlation and fresh-process ownership | configured UDC driver/profile + B native save |
| B16.6 PDF24 | SyntheticPrintPdf only | genuine adapter only with established installed driver/profile contract | PDF24 installation/capability inspection after stand handoff |
| B17.1 folder provider | DirectoryIncomingFileSource fixed local, paging/date/version | supervised UNC provider; real node/factory wiring | authorized root; B node composition |
| B17.2 readiness/events | lock/stability, bounded watcher overflow | source-backed cancel/drain for network I/O, targeted edge regressions | local/UNC fixture availability |
| B17.3 list/preview/import | actual window and ordered held streams; B13 bridge | valid mixed format native new/add route through B producer | B native save/requisites binding |
| B17.4 scanner | legacy device handlers empty; simulated scanner | inspect real environment/API first; replacement spec/DIV | device/API not established; no guessed WIA/TWAIN |
| B17.5 new/add/order | captured mode/target and signed refusal | exact native target/rights/source lifecycle wiring | B fresh target/readiness/archive authority |
| B18.1 state/rights | SqlFaxWorkspaceStore, direction/raw status/unsaved separation | native configured operator policy | authorized actual policy/settings |
| B18.2 list/file | lazy store + DirectoryFaxFileLocator | configured path/network lookup, late-file edges | FaxPath/share and B composition |
| B18.3 mutations | captured fields/rights and UDP invalidation | actual configured use cases; resend established-outcome DIV | synthetic-row stand after handoff |
| B18.4 save/mail | FaxSaveWorkflow and actual demo B13; optional composer | native save receipt/association and mail-resend | B native save/contact; EWS |
| B18.5 sender | IFaxSender/IFaxSendPreparation, simulator | investigate original sp_SendFax parameters/outcome; implement only proven contract | procedure/server config/test number not implied by master installation |

## Source/protocol findings

Legacy CreateEmailControl.cs: Exchange2010_SP1 + UseDefaultCredentials, ExtendedPropertyDefinition(1, String), all attachments before SendAndSaveCopy, SentItems Created subscription followed by ItemId/ConversationId audit update. The current adapter must retain this sequence/identity and never issue an uncertain resend. Direct EWS SaveOnly CreateItem with attachment streams followed by SendItem is documented as the SDK sequence: https://learn.microsoft.com/en-us/exchange/client-developer/exchange-web-services/how-to-add-attachments-by-using-ews-in-exchange . No Graph/SMTP replacement. Legacy primary-address mutation remains disabled until separately authorized; configured already-authorized sender only.

MERGE-VAL-04 report stays on d2ae453 as coordinator requested; prior 148 tests / 44 recovery checks are baseline evidence, not new-package execution. Four old harness failures remain recorded there. Initial test status here: NOT_RUN (source work).
