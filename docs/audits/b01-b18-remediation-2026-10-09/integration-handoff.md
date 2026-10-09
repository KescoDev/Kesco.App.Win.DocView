# Integration handoff — work in progress

**STOPPED_BY_USER 09.10.2026 ~19:13 MSK; not a completed integration candidate.**
See [stop-handoff](stop-handoff-2026-10-09.md) for completed pins, all remaining
packages/shared requirements and unfinished build-only R08 `f17d0f2`.

R05 code `3b0255ea010d3ebb2f684b5243524f0b6155ae85`, tree `61c19ceadf17fb7e8ca1a72cbcd3e989e2c74550`: new NetworkDiskOutputPublisher/Worker/WindowsNetworkOutputTargetGuard; independent ConfirmedNetwork in archive input/model/window; owned-network registration and explicit Unknown reconciliation in ArchiveImageDiskOutput. Program adds only the early private `--native-network-output-worker` mode before ordinary UI/SQL composition. No new helper binary/config/package requirement: the installed DocView.exe serves this mode, with optional explicit worker executable at the existing archive owner constructor. Preserve this functional branch when integrating A's bootstrap additions. Local NTFS publisher and its authority checks stay unchanged.

PDF release writer replaces eager metadata rewrite with bounded PdfIncrementalMetadataAppender. No product package/project edits. Original audit acquisition/LogID and Download rights stay in existing ports/workflow; no SQL text/DDL/grant/server changes. Keep the archive window's deferred Dispatcher Close fix: synchronous cleanup otherwise leaves its closed receipt pending. Three owned proof tools and the improved own supervisor are validation-only, not shared Guard.146 affected tests plus two additional refusal cases,16 actual SMB assertions,27 real output-worker assertions and12 real Download-window assertions pass; report/closure retain physical hashes, scope and first failures. Protected editor host blob still `abf9a00dd0f61be53ee2f8530d805368d6b83e76`; experiments untouched. This remains an intermediate checkpoint, not the final merge-validation candidate.

R02 code `31253afc9295c4acbe166ccaec5ec66351b5f02d`, tree `79a4b98229873cca7e84098f9757e0b23ea6473c`: new CapturedMessageDocumentSelection and MessageDocumentSelectionController, source-neutral service/model overloads, MainWindow.Messages partial, child Document.SendMessage and ComposeMessageLaunch consumer. MainWindow constructor adds optional contextSendFactory/authority; DocumentWindow adds optional owned composer factory. Program supplies existing ReadContentDetails, original Message services and bounded CatalogBrowser.SearchEmployeeNamesAsync. Preserve these functional injections when integrating A's separate B19 composition; no new shared Controls/config dependency.

SQL boundary adds only ActorId comparison with original SID-resolved sender before existing message/queue inserts. No acting-for sender override, fake Work membership, new columns/DDL, or dispatcher substitution. Native MessageSend SQL2008R2/ordinary-operator acceptance remains separate.57 affected tests and15 actual Main/child-composer assertions pass; report retains exact evidence and first failed probe. BGA-002 FIXED_SCOPED; R01 remains PARTIAL with its message consumer now connected. Protected editor host remains byte-identical.

R04a changes existing native Save consumers and corresponding Save/Rendition windows; adds `PagedSaveDirectoryViewModel`, `OwnedSaveDirectoryPicker`, the directories partial, focused tests and a private actual-window proof. Implementation commit `b49acf19c5541a1eb195d1ca48516b4c11235857`, tree `5f9353d3fa16bd41738bdcd856098391a6d7a43c`;16 changed paths. This is not the final merge-validation candidate.

R00 integration is immediate: Program passes its existing `CatalogBrowser` to `NativeDocumentSaveDesktop` instead of the raw lookup reader. All five native review consumers pass the same existing typed directory controller. Constructor additions are optional for existing explicit simulator views. No A-owned settings/global UI/packaging or shared control contract changes are required. Coordinator must preserve any prior A Program edits when integrating exact pins; no moving A ref is merged here.

DB-pattern proof: no persistence source changes. Type selection uses existing `ITypeLookupReader`; name reads call bounded `ReadTypeNamesAsync`, selected person names call `ISearchPersonDirectory.ReadSearchPersonNamesAsync`, storage uses existing original `IStorageLookupReader` hierarchy/selected-route operations. The old empty-filter full catalog loop is deleted. No save transaction/target/column/procedure mutation is altered, and no picker grants authority. Native save/recovery contracts retain their original guards.

Protected user blob remains `abf9a00dd0f61be53ee2f8530d805368d6b83e76`; experiments are untouched. Runtime proof is an actual WPF HWND with synthetic read/default ports; it never invokes native Save. Real ordinary-operator/domain route acceptance remains separately identified.
# R06 checkpoint / functional consumers

Acknowledged coordinator updates `0fc459e` DB-CONNECTIONS-LEGACY-01 and `6ea6d4e` LOG-SQL-NOTIFY-01, merged from the own branch after R06 checkpoint. Independent DS_user/DS_doc/DS_person/DS_buh values and role routing are mandatory; previous DOCVIEW_SQL_* stand defaults are not domain compliance. B will classify/publish SQL boundary errors and wire B01–B18 consumers; A owns the parser/factories, default Logging.DisableAnonymization=true, retention1–3days, default SqlErrors.ShowNotifications=true, common 30-second admission and presenter. These defaults are required, not yet implemented/verified in this checkout. B will not duplicate A's throttler/parser or import a moving A ref. Exact typed contract handoff is still required. Historical safe/redaction R06 evidence pins the preceding configuration; new readable diagnostics policy supersedes it while credential protection remains. Independent R07/R08/R04b/R09 work continues.

Also acknowledged `a8b6005` DB-CONNECTIONS-SOURCE-02: each connection comes independently from its same-name current-user HKCU\SOFTWARE\Kesco value, falling back only when absent to the same-name environment variable. Empty/invalid/access-denied values and SQL connection failures do not authorize fallback; JSON/CLI cannot override this precedence. B consumes A's single typed resolver rather than adding another registry/environment implementation. Values and authentication secrets are not published.

Code `f515c9712ae251bf8f705cab3bd146c615f5ceab`, tree `9d1f82c07f27a1c99ea9436ea85ca11a96008ae2`. New Application EditorTransportOutputCapture/revision subscription, Infrastructure EditorOutputFactsOwner/EditorMailPreparation/EditorPrintPreparation. No existing ArchiveMailPreparation/ArchivePrintPreparation or R05 publisher is changed. Program shares original native print adapter composition and connects current-editor producers immediately; new NativeMailDesktop.Editor uses original configuration/EWS/journals. Runtime Views/Embedded and DocumentEditorWindow/Surface add optional delegates, preserving existing constructor callers. New child lifecycle helper allows normal human interaction and finite cancellation close. MailComposeWindow narrowly disables its existing Send button while busy; layout/shared Controls are unchanged.

A settings integration must retain these functional optional editor callbacks and B Program composition when applying B19 configuration, rather than overwriting them. Existing EWS/Print/UDC environment contracts remain; no new fabricated renderer/driver/endpoint. EWS/physical device runs stay USER_DEFERRED. Source origin/image/revision/actor are captured once and fresh independent transport rights repeat. SQL providers and lookup query text are unchanged; original ImageID is used for existing audits only, not byte acquisition. No new schema/columns/procedures/grants/server workflow. DB-stamped source editing refusal remains the existing contract; positive editable output proof uses an unstamped synthetic source with real native annotation fidelity.

70 focused tests and 34 actual HWND/physical-readback assertions; final evidence `%TEMP%\DocView-R06-Editor-434bbea9b35f48a5b777f8c89f37e5a5`. Protected host blob `abf9a00dd0f61be53ee2f8530d805368d6b83e76` is unchanged. Common guard/bootstrap/config/package files are untouched. Overall remediation remains IN_PROGRESS.

# R07 / external contexts and file launch checkpoint

Final product `d79e2c32eb3ff3e462c679c41f171379f634a5b0`, tree
`df2d3cc30343da22b43f0f70ca767ebae0130944`, initial c55bf74. Application
ExternalFolderCatalog/source ports; Domain child-directory page; Persistence
authenticated view pagination and single-attempt original server discovery;
Infrastructure local/UNC worker directory pages and local profiles; Core
ExternalContextProjection/ExternalNavigationNode and additive tree links; WPF
NativeExternalFolders/ExternalFoldersWindow and owned column bindings.

Native Fax/Incoming factories gain optional profiles and legacy path catalog;
old callers remain valid. Program supplies one catalog and actual captured
native factories. MainWindow tree/menu uses these sources; R01 OpenFile supplies
exact source selection without automatic import and explicit missing/capacity
refusals. Preserve these optional functional seams during A settings/splash work.

59 focused tests,35 actual desktop/SMB assertions, no full suite. Final receipt
`%TEMP%\DocView-R07-External-ec84bfe1945744c9b7f8a30015508efc`, SHA256
`D14BC06E9E717D83C4C2DE739E4539EC0868BBCCE5E20B8159DEF8B5067B247B`.
Native DB/operator/live notification rights remain domain acceptance. Pinned
source has no active Mails folder producer. Protected host remains blob
`abf9a00dd0f61be53ee2f8530d805368d6b83e76`; Guard/config/server settings unchanged.

STARTUP-SPLASH-01 acknowledged from e82f88e: A owns source asset/presenter, B
owns early startup/MainReady/first-paint/failure/forwarding lifecycle. No typed
presenter/resolver/SQL admission publication was found at exact A f32e6d4.
Integration remains pending, including actual HKCU-first DS_* access. Existing
DB-CONNECTIONS/LOG-SQL-NOTIFY requirements remain mandatory alongside remediation.

# R01 checkpoint

Code `1ad5d31b2803deedbd8bdadb3c28732246b71101`, tree `29a6e62745c65b9c3c7c9cb38533acabd8cfff46`.
Application Startup contracts/dispatcher/target service; Infrastructure Startup decoder/Windows IPC; Persistence Startup original image identity reader; Core Archive selection/navigation; WPF Program/MainWindow/DocumentWindow actual owners; StartupCommandLine typed request; new focused tests and LegacyLaunchProof.

Program owns normal native resident IPC before SQL composition. Existing owner forwards once and exits with an admission status; explicit demo and known UDC callbacks remain separate. MainWindow owns execution on its dispatcher and calls MarkReady after observed initialization. Close cancels launch admission only after existing dirty/native-close approval; owned child closure precedes queue drain and dependency disposal. A settings/console endpoint is not fabricated; ConsoleLaunch has an explicit safe refusal until a narrow owned integration is provided. Do not overwrite B-owned Program/MainWindow partials with a moving A ref.

DB source proof: legacy DocImageDALC tableName vwИзображенияДокументов, idField КодИзображенияДокумента. New SELECT TOP(2) КодДокумента reads this same view only; no server-visible mutation. BGA-001 remains PARTIAL pending source callback and subsequent R02/R07/R08 consumers/native requested-page proof.

# R03 / scanner checkpoint

Code `915da5652f7846333825f29e6f47e728b9e233e1`, tree `49c8fe7d7b64600adffa5953da51f9736112bae6`. FaxSummary.Facts and FaxReadBatch are additive contracts. IFaxWorkspaceStore.SetReadBatchAsync default refuses; native provider performs one original SetField UPDATE and no fallback. Current native FaxWindow has local Extended selection and a property pane; shared FeatureUi/Controls remain unchanged. FaxViewModel exposes selection-aware capabilities and retains mutation Unknown across refresh.

NotificationSubscription accepts condition12; session.SelectFaxFolders owns up to8 numeric folders and rejects stopped receiver callbacks. SqlNotificationSubscriptionStore preserves original registration fields/renewal/removal; added source authorization checks only vwПапкиФаксов visibility. NativeFaxDesktop receives the existing subscriptionFactory and ISearchEmployeeReader through Program. Its new partial owns watcher/reload queue and drains them at release. No polling timer/shared lock was added. Fax/date/yes-no presentation is narrowly functional; no A-wide localization/settings edits.

NativeIncomingDesktop's folder-kind parameter defaults to Scanner for existing GotoScan paths and is passed unchanged to local/UNC adapters. R07 will supply explicit SystemFolder for ordinary paths. Actual live SQL/notifications acceptance remains distinct from synthetic GUI and actual SMB metadata evidence.

