# A-RUNTIME-SETTINGS-07 consumer map

Activation: 410b6e241a2a73076e0e2eb3d80287f08039d137 (revision30).
Accepted product d67a844b023218a6bd9d3d7fd74603d61facc746,
tree03bedd15f022cb20de4cea73b64061bd11fa49fb. No moving B ref imported.

| Source | Existing consumer | Integration to complete | Check |
| --- | --- | --- | --- |
| AppEnvironment.LangData / LanguageDALC(ConnectionStringUser) | SqlOperatorLanguageStore | DS_user for language, DS_doc for aggregated settings | Distinct recording executors |
| DocumentEnvironment.EmpData / DALC.EmpDALC(DS_user) | Workspace employees, employee search/name directory | Separate Users executor; keep document guards/queries on Documents | Role routing regression |
| SettingsDALC(ConnectionStringDocument), vwНастройки | Message/Fax/Workflow stores | Actual preferences/admission consumers | Changed fields, cancellation, uncertain reread |
| DocumentEnvironment.PersonData/PersonsUsedData(ConnectionStringDocument) | Document/search persons | Retain DS_doc despite cross-database names | Source/read/write inventory |
| DocumentEnvironment.FaxRecipientData(ConnectionStringPersons) | No equivalent native recipient editor in accepted source | Independent lazy DS_person port; do not invent fax dispatch | Explicit remaining handoff |
| BuhDALC(ConnectionStringAccounting) | Catalog accounting | Lazy DS_buh, no unrelated startup connection | Missing/invalid optional role regression |
| Program / SplashForm cabinet.Image | StartupSplashPresenter | Real entry point first paint/main ready/failure | Actual DocView process |
| All SQL execution boundaries | SqlDatabaseExecutor partials | One borrowed run session, phase/key, retained original outcomes | Controlled provider faults |
| MainForm.LoadMessageFirst | Work/child ordering already exists | Catalog/Found/Shared/DocumentNode ordering + stale phase rejection | Current/stale selection regression |
| MainForm settings/launch consumers | MainWindow, native preference consumers, IPC | Named settings, source callbacks/tray/console/replication | Source-specific controlled checks |

The implementation targets above are now supplied in A's branch; the evidence and
remaining integration gates are in [acceptance-matrix](acceptance-matrix.md).
Existing business SQL text, procedures and write fields are retained. The read-only
deployment probe now reads operator mapping from Users instead of through Documents.
Native save/forms roots remain untouched; Program installs preferences through their
existing factories. Windows/domain, SQL2008R2 and external endpoints remain separate.

| Confirmed setting | Actual consumer / handler in A | Verification boundary |
| --- | --- | --- |
| NotifyMessage | MainWindow.MessageNotifications, authenticated actor hint, bounded32 pending IDs, owned dismiss/open | Actual DocView --demo-notifications UDP; off Apply; provider event omissions explicitly recorded |
| ReadTimeout / GotoNext | Existing ReadMarks.ApplyPreferences / captured message sender options | Preference tests and confirmed startup load; no fabricated native message delivery |
| DeleteConfirm / ReadOnEndWork | MainWindow EndWork path captures confirmed preferences before its existing decision/action | Source wiring, detached settings; native business mutation remains separately tested |
| PersonMessage | Main/child/launch and existing native-save follow-up composer factories | Existing ConfigurePersonalMessages, immutable settings capture |
| PersonalMailingListsFirst | CreateConfiguredMailingList used by main and native-save follow-up | Existing sort controller; provider tests |
| Fax incoming/outgoing unsaved filter | NativeFaxDesktop initial filter from confirmed FaxSettings | Preference/admission-only changes; real device/account flow remains external |
| CatchBarcode / BarcodeMultipleDocuments | Active main PreviewKeyUp -> BarcodeKeySequence -> existing source search/Found selection | 50ms monotonic sequence, bounded positive ID, no OS hook/WIA activation; parser/source consumer checks |
| FolderRefreshMinutes | Owned Background DispatcherTimer for the current saved-query ID, skips busy/inactive/closing | Existing read/refresh controller, owned drain; no timer-driven Found write |
| ShowNews | Original Documents URLs read, configured-origin NativeBrowserView; startup/tray activation | Source/host gate; missing reader/origin shows an unavailable surface; no production URL invented |
| PersonPrinter | Program captures confirmed preference in each new native print intent | Existing native output port; no driver install or actual device dispatch |
| MaxSearchResults | Read-only General profile import, positive validated JSON field, callback retry threshold | Import/draft/corruption tests; callback page size remains100 |
| MessageOnEndSign | Original Documents preference port is retained for B signature integration | Typed handoff below; no enabled empty setting/action added |
| GroupConfirm / LinkMode / force-replicate / PrintDocs | Source-unused or active source no-op retained | No new server side effect or print action invented |

Role source evidence: legacy LanguageDALC and EmpDALC use ConnectionStringUser;
SettingsDALC and document PersonData/PersonsUsedData use ConnectionStringDocument;
FaxRecipientData uses ConnectionStringPersons; BuhDALC uses ConnectionStringAccounting.
The presence of a three-part SQL name does not override this allocation.
