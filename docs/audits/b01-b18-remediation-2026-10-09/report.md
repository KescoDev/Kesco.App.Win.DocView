# B01–B18 remediation — working checkpoints

**STOPPED_BY_USER 09.10.2026 ~19:13 MSK.** The overall task is incomplete:
11 findings FIXED_SCOPED,10 PARTIAL. The authoritative stop disposition and
unfinished build-only R08 checkpoint are in [stop-handoff](stop-handoff-2026-10-09.md).
Historical instructions to continue below do not authorize work after this stop.

Task B-B01-B18-REMEDIATE-01 (`84e57208b21db48de9a852f0d91bf5bf59939c67`) is **IN_PROGRESS**, not final acceptance. The accepted audit at `e3bfce70ab8c48a91ce42d3784cf5acfb919ba3d` remains immutable. R04a is the first implementation checkpoint; R01–R09 continue in the prescribed order.

## R04a / BGA-017

Implementation commit `b49acf19c5541a1eb195d1ca48516b4c11235857`, tree `5f9353d3fa16bd41738bdcd856098391a6d7a43c`.

Native Save no longer enumerates Type/Person/Storage catalogs before opening. New, Rendition, Acquisition, Fax and UDC consumers share the existing paged type/person and lazy storage chooser contracts. Display reads resolve the captured selected type and at most100 visible person names; unresolved and nonvisible selected identities remain explicit. No first directory row is silently chosen. A remembered template still supplies its original selected type/persons.

The source baseline is `Kesco.Lib.Win.Document/Dialogs/AddDBDocDialog.cs` constructor, lines165–191 at legacy `cda8bc4eb27e7c72189ed40781b1d10cbebf1537`: template IDs are restored through original name resolution, not an arbitrary first type. This restores that behavior; no new behavioral DIV is introduced. Fixed1024 arrays/refusal are removed rather than raised or truncated. UI events operate only on detached input; authoritative save admission remains unchanged.

WPF Save owns its picker cancellation and awaits actual child closure before closing its own HWND. Failed cleanup retains the child owner for a subsequent observed close. Late initial name resolution cannot overwrite a newer type/person selection. Existing simulator arrays retain their explicit provenance checks.

Validation: managed WPF build0 warnings/0 errors;42 focused lookup/storage/save-directory tests passed, no skips. Six new tests cover1500 entries, selected IDs1498/1499, eleventh page/search, missing ID9999,100-name observation limit, storage route offset1400, cancellation/drain. Another17 existing acquisition/fax/UDC composition/recovery checks passed,0 failed/0 skipped (2m42s); these are synthetic actual-worker regressions, not native SQL evidence.

Actual HWND proof `Invoke-SaveDirectoryProof.ps1` opens the real native-shaped Save window with explicitly synthetic ports and performs8 assertions: selected IDs after1024, owned type/person/storage selection, cancel without mutation, parent close while child open. No native SQL/save/delivery was invoked. Receipt SHA256 `C766851BEED43D7D01E094726AE71D49F4963349A7EA121A91DCE64CE99AB396`; WPF assembly SHA256 `34B7DD519356F7E050E84E74413C634975D53083DF22A3C3EE0D956806647441`. All4 invocation processes in Session3 exited, own windows0, unique Local mutex returned. Private first screenshot/receipt retained; final screenshot explicitly waits a Render observation before capture. This is not native SQL or full-route runtime acceptance.

Private evidence: `%TEMP%\DocView-R04a-ba7e6fa8bed1444eaa353b508cabe033`; first run `%TEMP%\DocView-R04a-4f6db25b0a1c43e38e84dbf150518987`. These contain only owned synthetic fixtures. Logs/screenshots are not added to Git.

## R01 / BGA-001 checkpoint

Implementation `1ad5d31b2803deedbd8bdadb3c28732246b71101`, tree `29a6e62745c65b9c3c7c9cb38533acabd8cfff46`. **PARTIAL**, with connected portable command processing and remaining consumers tracked independently.

Closed typed commands cover every active HideForm.ProcessXML name plus text ID/i/p, DocView URI, file prefix and multiple XML fragments. Bounded parser prohibits DTD/external entities and performs no IO/SQL/send. Image identity overrides a supplied document identity through the original vwИзображенияДокументов read; omitted/default-image and one-based page semantics remain distinct. Search attributes become the original Options schema; parser-time SQL normalization is delegated to the existing search analysis/execution owner. Unconnected downstream consumers explicitly refuse rather than silently succeed. Legacy SendDoc is an original active no-op, not an EWS action.

DIV-200 was recorded before changing routing. Native owner pipe is authenticated with kernel-reported peer process token User SID and SessionId, scoped also to deployment root. There is no shared agent lock. Initial readiness, bounded queue/history, request fingerprint, two-minute expiry, duplicate rejection, shutdown/drain and unknown/no automatic replay are explicit. Existing UDC durable callbacks bypass ordinary launch routing; existing DocumentSessionRegistry and dirty guards remain the actual UI owners.

73 focused tests passed, 0 failures/skips, including existing startup/workspace/viewer regressions. WPF build: 0 warnings/errors. Actual Windows parent/child transport proof performs10 assertions: queued before readiness, exactly one captured image/page execution, duplicate refusal, second route owner refusal, concurrent independent deployment, oversized packet disconnect, actual kernel peer validation and wrong expected SID/session refusal, healthy channel after malformed input, shutdown refusal/drain. These are transport tests with a synthetic consumer, not native SQL/UI or external callback acceptance.

The first actual transport run found acknowledgment loss when Disconnect discarded unread bytes. It is retained at `%TEMP%\DocView-R01-a734bc1d55254019b2f50042f34dc1c1`; server now observes client closure after receipt delivery under the same finite deadline, with no retry. Final proof `%TEMP%\DocView-R01-984293833a1440c9a03cdf2815382d74`, receipt SHA256 `38964B9FDC7F7DC47FC9B7C4B9BE0AE2101FA95415BB1EF7898BDA9F8FEC6B2F`, Infrastructure assembly `EB62A4B2DD358997CD3D4398773C11DC61AC85F452143901A13D03901AD32416`. Five actual client processes exited; owned supervisor confirms all observed processes exited, unique Local mutex returned. No SQL or sending effects.

Remaining consumers: message R02, external file R07, print/eform R08; source callback response and replicate/tray/console capabilities still require their narrow integration. Native read-only requested-page HWND acceptance remains outstanding. This checkpoint does not close BGA-001 or the whole remediation task.

## R03 and R07 scanner slice checkpoint

Code `915da5652f7846333825f29e6f47e728b9e233e1`, tree `49c8fe7d7b64600adffa5953da51f9736112bae6`. BGA-003/011/012/015/021 are FIXED_SCOPED for the connected code/portable UI/source contracts. Real fax-server sending, native SQL ordinary-operator/SQL2008R2 acceptance and common11-context folder discovery are separate scopes, not implied here.

Fax view now exposes original CSID, sender/recipient addresses, modem, Baudrate, Duration, received/sent page counts, editor and edited date. Existing ISearchEmployeeReader resolves at most100 visible editor names. Existing dbo.ErrorMessages.Сообщение/Message supplies status description; missing description retains the actual status code. Dates and boolean labels use human-readable legacy forms. Source evidence: FaxDALC fields19–42, FaxInDALC.GetFaxIn, FaxOutDALC.GetFaxOut, FaxFillClass incoming/outgoing properties, ErrorMessageDALC.

Save/Mail require exactly one selected authorized row and a nonbusy owner; read/unread accepts a captured incoming-folder batch up to100. Each member is reauthorized/revalidated before the original single autocommit `UPDATE vwФаксы SET Прочитан=@Value WHERE КодФакса IN (...)`. No per-row fallback writes, new editor/timestamp/status fields or fake CAS. Original DALC.SetField(int/string ids), lines591–622, and MainFormDialog.On_ReadFax branch2281–2289 define the write target. Unknown/cleanup debt prevents new mutation intents even after refresh/reselection. Refresh clears stale selection.

FaxNotificationSession now accepts the actual numeric `12|FolderId`, not an invented event GUID. Owned subscriptions add original condition12 with SID-visible vwПапкиФаксов authorization, bounded folder registrations and the existing renewal/cleanup pattern. Foreign-folder and stopped-registration callbacks are ignored. NativeFaxDesktop owns the existing source watcher and one NotificationQueue, marshals authoritative reloads to the UI, and drains watchers/subscriptions before resource release. No notification triggers Save/send/read-state mutation.

NativeIncomingDesktop carries Scanner kind into both local and isolated UNC sources, preserving existing ScanReader/ParseScanInfo time/description and PDF/TIF-only semantics. Explicit SystemFolder remains a distinct kind for later R07 projection. WIA/DIV141 is unchanged.

50 affected tests passed, no failures/skips; the new numeric-subscription test passed again after its analyzer-only cleanup, with0 warnings. Actual FaxWindow proof performs10 assertions covering real HWND, empty/single/multiple/denied/busy states, displayed CSID, captured batch read/unread, selection clear and actual close. Fake compose opens no external transport and synthetic read-state writes do not touch SQL. Private evidence `%TEMP%\DocView-R03-c88a4dcd6d0d42acb38387206e5638a9`, receipt SHA256 `53C14B0A2705C417CD57C6E106B685F21E70A3CAF161289F14C30E0594F03924`, WPF assembly `DCE875641E4350F05085F07D0689FC6F31CF5A8D9A224B0F0D6DB337BC9A158A`. Screenshot inspected; owned windows0/processes exited/unique mutex returned.

Scanner proof uses an invocation-specific child directory of the already existing authorized DocViewMigration_SaveSim share.9 assertions compare actual local and SMB sources, embedded/fallback metadata, exclusion of JPG/TIFF from Scanner, actual isolated worker watcher, authoritative file-arrival reread and worker drain. Synthetic file bytes are metadata fixtures, not validated rendered PDF/TIFF. No import/native Save/SQL occurs. Private evidence `%TEMP%\DocView-R03-scan-cbcfa3afbd6c4202a8d13a08db01f2b4`, receipt SHA256 `BC778B59346D46E6DF1E50FD4C4701A2EB7EFBBA96D6B6EFCC4731BAE562854E`, Infrastructure `E4045092F6CF18F7BFA93BCADF46795BA666A370907DA128ECCF47907CBD2D58`. Own files retained under `agent-b-scan-7e8936e482354710a31c4892763004e3`; no other fixture cleanup. All observed processes exited, own guard released.

R02/R05–R09 and remaining R01 consumers continue. Common folder discovery is still BGA-013 PARTIAL.

## R02/R00 captured internal-message checkpoint

Code `31253afc9295c4acbe166ccaec5ec66351b5f02d`, tree `79a4b98229873cca7e84098f9757e0b23ea6473c`. BGA-002 is FIXED_SCOPED for source-neutral contracts and actual Main/child Document wiring. Legacy MainFormDialog.On_SendMessage1727–1766 admits all database grids with the100-document limit; non-Work SendMessage8465–8477 uses the actual operator. Internal Reply/ReplyAll remain inactive.

CapturedMessageDocumentSelection retains ordered IDs, immutable Work/Found/Catalog/DocumentNode/Shared origin, actor and acting-for. MessageDocumentSelectionController rechecks every ID in its actual origin and compares current compose identity to captured actor before admission/load/Send. Only explicitly manageable actual Work permits removal. Main snapshots rows before async authority lookup, preserves original Work pre-compose read/history/successor, and uses captured-ID read marks for other database contexts. Shutdown cancels pending marks before joining preparation; child Document closes/drains its composer before releasing controller/action resources.

SqlMessageSendStore only adds captured-actor comparison against original SID-resolved operator inside its existing transaction. Message/recipient-queue INSERT fields, triggers, separate original SqlMessageDispatcher and Work-removal pattern remain unchanged. Acting-for never becomes sender. Known pre-write denial remains editable; confirmed/uncertain sends retain receipts and prohibit resend. No new field writes/schema/procedures/grants or lookup SQL changes.

R01 ComposeMessageLaunch now connects to an owned real composer, optional original OpenDocument and body/checkall/employee-ID draft. Existing CatalogBrowser.SearchEmployeeNamesAsync resolves only100-ID pages under an overall30-second deadline. Missing names refuse initialization; parser does not access SQL or send. Other documented R01 consumers remain partial.

57 affected send/read/history tests passed,0 failures/skips; WPF and MessageDesktopProof build with0 warnings/errors. Actual Main Work/Catalog and child Document pass15 HWND/UI assertions: empty selection, Work removal, Catalog ordinary Send with removal disabled, correct authority origin, one synthetic confirmed send/no-repeat, child ownership and parent-close drain. This proof does not perform native SQL dispatch. Private evidence `%TEMP%\DocView-R02-da1f918a09c84c0abcbd673d5db1c164`, receipt SHA256 `ECD260EB10E4575704E7DA044A4B925DB3F4D6784D640ED05C9D6142758F7C25`, WPF assembly `76B1A745655D78A5BDB6D9F2F87B8F601547BA2875B0DF664870176E05E22D90`. Screenshot inspected; own windows0/processes exited/unique Local mutex returned.

First unsuccessful proof `%TEMP%\DocView-R02-6fb589857f9545d28a1471607201a44b` retained: probe raised Click for Main's ICommand button. Corrected probe invokes/awaits actual AsyncUiCommand; no product retry/sleep. Ordinary-operator SQL2008R2/live dispatcher remains a domain gate. R05–R09 and other R01 consumers continue; this checkpoint does not finish the task.

## R05 UNC publisher and bounded PDF mark checkpoint

Code `3b0255ea010d3ebb2f684b5243524f0b6155ae85`, tree `61c19ceadf17fb7e8ca1a72cbcd3e989e2c74550`. BGA-009/010 are FIXED_SCOPED for the verified destination/metadata profiles. R06/R07/R08/R04b/R09 and ordinary-operator native SQL release acceptance remain separate.

UNC uses a separate approved registration, two-pump bounded publisher and finite owned job helper via private CurrentUserOnly pipe. Local fixed NTFS checks stay unchanged. Captured finished-source bytes stream in64KiB blocks and are digest-checked before freshly authorized commit. Explicit collision outcomes distinguish32/33 sharing admission from5 ACL denial. Staging files have owned Windows identity. Unknown refuses publication replay and normal release; explicit reconcile checks the still-held pin, reopened identity and streamed digest, never another Move. Lost helper/identity retains Unknown/CleanupRequired rather than deleting a target or guessing success. Maximum helper lifetime is finite, with visible cleanup debt.

The actual Download window adds independent UNC approval, resets both declarations on directory changes, freezes a running capture and preserves Unknown/no-replay. Actual UI regression exposed reentrant Close after synchronous cleanup inside OnClosing, leaving its closed receipt pending. Close now queues through Dispatcher after the cancelled event unwinds. The own diagnostic supervisor pins query-only Windows process handles and an observation failure cannot skip cleanup of proven owners; shared Guard is untouched. No new permissions were required.

PDF marking appends an Info object and incremental xref/trailer. Every original byte, including fonts/vectors/annotations/custom Info and original trailer IDs, remains a verified prefix. Only metadata is parsed:256KiB dictionaries,256 sections,2million xref rows,32MiB bounded metadata expansion/spool. Classic/hybrid/Flate xref, PNG predictors, compressed Info and incremental chains are supported. Encryption/signatures/forms and unsupported metadata profiles refuse before append. Native readback checks all pages, keywords plus actual release mark, geometry/layers and final byte receipt. [ISO32000-1 section7.5.6](https://opensource.adobe.com/dc-acrobat-sdk-docs/standards/pdfstandards/pdf/PDF32000_2008.pdf) defines incremental updates. The [pinned PDFsharp6.2.4 reader](https://raw.githubusercontent.com/empira/PDFsharp/v6.2.4/src/foundation/src/PDFsharp/src/PdfSharp/Pdf.IO/PdfReader.cs) eagerly reads object streams and indirect objects even in InformationOnly mode; it is no longer used for this mark.

146 affected tests passed (`agent-b-r05-final.trx`),0 failures/skips. Six final PDF boundary/refusal cases passed (`agent-b-r05-pdf-refusal.trx`, four overlapping and two new):148 distinct passing cases, not one148-case invocation. WPF/three proof builds have0 warnings/errors. Physical SMB performs16 assertions through the real DocView.exe helper: locked target, actual restored own-file delete ACL denial, pinned-source path replacement, cancel/cleanup, collision exhaustion, commit-before-ack Unknown, second-Publish refusal and identity/digest reconciliation. Actual Download HWND performs12 assertions including synchronous and active-operation close, using an explicit synthetic port with0 SQL writes. Physical SMB is independent.

Actual output worker performs27 assertions across71,501,306-byte classic PDF,1025-page PDF and71,501,823-byte compressed-Info PDF. Peak committed bytes83,968,000 /20,246,528 /83,378,176 are below the unchanged536,870,912-byte job limit. Native render/notes, all-page geometry, complete original prefix, unchanged source and drained artifacts passed. No raster rewrite is used for the mark.

Final receipts: UNC `%TEMP%\DocView-R05-UNC-b43f7d7e593643a8b1b83e6f0b8abf14`, SHA256 `641D95D78720279E1020B59D67E6D02A61BEE299DD564D0B705D2420B5BB035A`; PDF `%TEMP%\DocView-R05-PDF-5ba2d50c046045849b6b5cb37b56d9c4`, SHA256 `96B31E710A998D3B5575404C467569E0D6D76C1069711AFA16CC2A8634DEBC6D`; HWND `%TEMP%\DocView-R05-UNC-UI-61839e2bef75400bb627fd6dc10acad6`, SHA256 `BFBFE208564AC09F759562DF79B5C3E0AAAA081566ED8D7A46E62E259BEA6527`. Infrastructure physical hash `4DA056B74018117F47BB66C22EB347B963D076DC1B6E50387A4E942AFFB4C774`; Imaging physical hash `0C6CD0FC44F09067FA877DE4FF018EC3AB665BC98317FB6BE8418E1A10B63203`. Final supervisors prove owned exit and unique Local mutex return. Own SMB fixture folders retained; shared ACL/account/schema/procedures unchanged.

Retained first failures: UNC `5fe2f9adb16542d7a333cf226fb82de1` (replacement lock reported5; corrected by nonmutating delete-access admission), `345c4537d5ec4d589e542a22004f9eb8` (supervisor exit-time race), `33163441f79848cd8a9470c9f7dc6317` (probe unnecessarily requested all ACL sections; corrected to Access, no grant). UI `699f5eeee11248b79864fdf1172569a1`, `87fb0a6eec4f4ff99c4bbd3ac68e2b89`, `327371b0bcff4a66ac40a6d94e18bdb4` retain failed supervisors plus separate post-run PID/birth/session exit proof. UI `64dee4809d1240ed814463a330df6c01`, `93a985f43cbe4e06b30f2d1638ec93f9`, `ac528045e59d4007b9578d078301fbc2`, `9cbff4d5024641dd8179bec36baf1fe6`, `a3627a98c7c94465afc7e2bea87b5fb6` retain identity diagnostics and proven final cleanup. `04dc2d89da9d4b55aa450e81ae3f0738` records eight successful UI assertions followed by the close timeout before the Dispatcher fix. Final success does not erase these failures.

## R06 / BGA-004 — current edited Mail/Print and R00 wiring

Code `f515c9712ae251bf8f705cab3bd146c615f5ceab`, tree `9d1f82c07f27a1c99ea9436ea85ca11a96008ae2`. BGA-004 is FIXED_SCOPED for an authorized editable archive draft. R07/R08/R04b/R09 continue; this checkpoint is not a completed overall task.

One Email/Print capture owns the existing editor preparation queue, exact revision observer and independent finished artifact. It retains the captured graph order, subset/crop/rotation and authored/native layers without reacquiring original archive bytes, changing history or establishing a dirty checkpoint. Mutation, freeze, close, metadata/stamp change or transport-right revocation invalidates release. Original ImageID remains solely for the existing original LogEmail image/recipient matrix and single-image LogPrint; no Download admission or audit is called. Last-recipient LogEmailID supplies #E marking. Current facts are rechecked before/after preparation and before actual dispatch/render. Lost audit cannot repeat the same intent. Mail holds drain before marked output/capture; Print refuses capture disposal while delivery borrows remain.

Program composes these native producers with the existing EWS client, printer/UDC adapters, journals and feature factories. Actual separate editor and embedded surface receive All/Selected actions. No included pages disables all four actions; selected actions require included selection. Missing native configuration still refuses safely. User interaction has no artificial two-minute cancellation; preparation/drain keep their own finite limits. Cleanup ownership transfers to the child and is not bypassed by an outer capture Dispose after a failed close. The actual busy Mail test found that Send stayed enabled while inputs were disabled; its existing window now disables Send during the same operation, without changing captured-send semantics or shared Controls.

70 focused cases passed, 0 failures/skips (`TestResults/agent-b-r06/agent-b-r06-final-facts-logging.trx`): new transport capture/producers, existing Download/Mail/Print and stamp-reservation regressions. Includes independent rights, subset geometry, original audits, current revision/freeze/close, substituted actor/page/artifact/revision, post-render revocation, lost audit/no replay, late cancellation and retained cleanup. Fresh DB stamp appearance refuses before audit/output; it is not silently dropped. Existing source-edit authorization makes DB-stamped/signed images read-only, and is retained rather than changed by this package. Positive DB-stamp appearance outside the editable-draft path and actual SQL/EWS/driver acceptance are not claimed.

Final actual HWND + real imaging-worker proof performs 34 assertions, with explicit fake business audit/transport and zero SQL/EWS/printer effects. Editor toolbar opens real Mail/Print factories; actual child inputs/buttons drive submission. Reopened Mail attachment preserves reordered subset, cropped/rotated geometry, appearance and authored note after #E marking. Actual raster Print preserves page IDs/order/pixels/physical width; preview makes no audit/job. Accepted Mail cannot replay; active Mail disables editing and second send, and close cancels/joins its transport and drains holds. All-page entry, dirty revision, original checksum, one original source acquisition and empty final artifact directory are asserted. Supervisor proves every own process exit and unique Local mutex return: STAND_RELEASED.

Final evidence `%TEMP%\DocView-R06-Editor-434bbea9b35f48a5b777f8c89f37e5a5`, receipt SHA256 `BF383DC392F7F3F1363D20CF731D38512D7DD61018DA1BF535F79BDC09DD4A2E`; Infrastructure `D14D80B8AC03DD1A9752EBC1DC6E1B164156E1381320A72EFEC92EBEAE2C6F15`, WPF `836C5C7C9A769B0A97A779FE1D196CEA93EFA2A8E2BCB3A7F21E6B95CE54402E`, actual worker `4B7ED0B7F0B55FFB4E984EB4B559AC1127028B23B611BCBBE14DEB9A8EEE30C1`. WPF/proof builds have 0 warnings/errors. Common safe ILogger scope adds transport/document/image/draft/revision/current-graph/permission fields, with no raw path/body/token/error message.

Retained first failures: first 26-case TRX had fixture cleanup failing to explicitly discard its own dirty drafts; second had three incorrect test expectations (ImmutableArray value equality and typed cancellation). Neither required production rollback. GUI `cbbef7db0d0742d3b83afd7a6d02e20d` had mismatched synthetic persisted/property dates; `98735454c9f14198b3dc24cd1fc69e4e` / `49cd0451c65c4168865c59756b6e3343` incorrectly assumed an empty selection survived the source-style automatic thumbnail selection. `d2c446dc5fcd48b6a8fef54e036400e6` passed only seven shallow assertions and is explicitly insufficient acceptance. Stronger `a27a4f24e4904ebf92289ec7604bdab0` / `c50b05f7cd124921973cfab1c52d6568` exposed a missing probe-owned precreated journal directory; actual production already creates it. `6c3823d63738426482072996f723e38b` / `0f915a94ce9d487d89fe7e0c38319e24` retain the actual enabled-busy-Send defect before its fix. `6167d4e153694b06823d6094a7adee72` timed out waiting for all-page exclusion after a presentation selection changed; the bounded setup now issues the exact exclusion through the actual owner queue, without retry/sleep or a product workaround. `c9dc1aab8a8649dfab4c36a0edd4a719` is the prior 34-assertion success before final safe fact logging. Final receipt alone pins current acceptance; retained first results are not overwritten.

## R07 / BGA-013 and R01 file consumer

Initial code `c55bf749edfe4301072a6f1cafce297d7a12d2e4`; final product
`d79e2c32eb3ff3e462c679c41f171379f634a5b0`, tree
`df2d3cc30343da22b43f0f70ca767ebae0130944`. DIV-201 preceded behavior.
The common tree/menu now opens owned lazy external navigators and existing
Fax/Incoming windows. The parent archive context/selection remain active;
external files never acquire fabricated DocumentId/WorkItemId authority.

SqlAuthorizedFaxFolderReader pages the original SID-visible vwПапкиФаксов in
both directions, with original localized captions, no configured-folder limit
and per-open rechecks. Relative paths use the original local-server procedure's
five positional columns, verified with the actual Dapper row parser. Effectful
discovery is attempted once per application catalog, including failure; its
initiating owner awaits SQL cancellation/resource drain. Scanner preserves the
first nonempty legacy ScanPath; denial cannot silently choose another server.
Explicit fax ACL denial is not hidden by selecting another replica.

Immediate subdirectories use bounded100-row, source-bound cursors and no recursive
enumeration. Reparse children/escape/Windows path aliases refuse. UNC calls stay
in the existing finite owned helper. Back/F5/next clear stale selection; revoke
cannot open another child. Source-specific width/order/visibility profiles use
validated bounded local JSON, atomic unique temporaries and a drained coalescing
save queue. SystemFolder/Scaner retain distinct source format/date semantics.

All11 ContextMode values preserve source identity. Mails is reserved: full source
search finds only its enum declaration, no active producer. Existing mail/history
workflows remain; no invented mailbox browser. R01 OpenFile now opens an owned
SystemFolder/file view, resolves exact startup selection beyond the first page,
and never imports automatically. Missing source/format or child capacity has an
explicit refusal/busy receipt.

59 focused tests passed,0 failed/skipped; final TRX
`TestResults/agent-b-r07/agent-b-r07-final-drain.trx`. WPF/proof builds0 warnings/errors.
Actual desktop proof passes35 assertions: Main/navigation/Fax/Incoming HWNDs,
both allowed fax folders and revocation, incoming/outgoing separation, actual
common-tree container selection/menu commands, local child/back/empty, real
authorized SMB navigation, scanner formats/timestamps vs ordinary raster,
profile persistence/reopen/separation, exact typed Main file launch, preserved
parent selection with a refusing navigation guard, zero Save/send/SQL effects,
and all own windows/helpers drained. This uses synthetic SQL/business authority;
it does not establish ordinary-operator native SQL or an actual dirty draft.

Final evidence `%TEMP%\DocView-R07-External-ec84bfe1945744c9b7f8a30015508efc`;
receipt SHA256 `D14BC06E9E717D83C4C2DE739E4539EC0868BBCCE5E20B8159DEF8B5067B247B`;
WPF `E97931E5E1E0ED78409CE9A789D3AB375D46F9E5AD845E69D4941781732FF478`,
Infrastructure `42F1C77E82C5C8C26BF40051DC972F1481D4BFB9689055D8E035D0DEA054326F`.
Own exits and unique Local mutex return are proved: STAND_RELEASED.
First GUI `768fc4958d93477b87724f47434c1839` timed out because the probe raised
Click on a command-bound menu; corrected proof invokes its actual ICommand.
Previous28/34-assertion successes are retained, not final acceptance.

STARTUP-SPLASH-01 (`e82f88e`) acknowledged: A owns legacy asset/presenter, B owns
early first-paint/MainReady/error/cancel/IPC wiring. Typed splash, DS_* registry
resolver and common SQL admission contracts were not published at exact A
`f32e6d4` after fetch. Their integration remains mandatory; acknowledgements do
not establish implemented defaults or registry-based SQL access. Independent
R08/R04b/R09 work continues. Overall task remains IN_PROGRESS.

## Preserved boundaries

R04a changes no SQL text; R01 adds only the original image-to-document read against vwИзображенияДокументов (DocImageDALC original tableName/idField). No new column writes, schema, procedures, grants, registry, worker/bootstrap/configuration, shared Controls or Guard edits. Existing lookup/name/tree methods are reused; directory picking makes no write. Cache OFF/schema checks OFF. Protected `DocumentEditingHostService.cs` remains blob `abf9a00dd0f61be53ee2f8530d805368d6b83e76`. User `experiments/` remains untracked and untouched. External EWS/device/fax/renderer/native destructive gates are not implicitly closed by these checkpoints.
