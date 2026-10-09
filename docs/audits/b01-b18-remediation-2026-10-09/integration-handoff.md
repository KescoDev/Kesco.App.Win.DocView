# Integration handoff — work in progress

R02 code `31253afc9295c4acbe166ccaec5ec66351b5f02d`, tree `79a4b98229873cca7e84098f9757e0b23ea6473c`: new CapturedMessageDocumentSelection and MessageDocumentSelectionController, source-neutral service/model overloads, MainWindow.Messages partial, child Document.SendMessage and ComposeMessageLaunch consumer. MainWindow constructor adds optional contextSendFactory/authority; DocumentWindow adds optional owned composer factory. Program supplies existing ReadContentDetails, original Message services and bounded CatalogBrowser.SearchEmployeeNamesAsync. Preserve these functional injections when integrating A's separate B19 composition; no new shared Controls/config dependency.

SQL boundary adds only ActorId comparison with original SID-resolved sender before existing message/queue inserts. No acting-for sender override, fake Work membership, new columns/DDL, or dispatcher substitution. Native MessageSend SQL2008R2/ordinary-operator acceptance remains separate.57 affected tests and15 actual Main/child-composer assertions pass; report retains exact evidence and first failed probe. BGA-002 FIXED_SCOPED; R01 remains PARTIAL with its message consumer now connected. Protected editor host remains byte-identical.

R04a changes existing native Save consumers and corresponding Save/Rendition windows; adds `PagedSaveDirectoryViewModel`, `OwnedSaveDirectoryPicker`, the directories partial, focused tests and a private actual-window proof. Implementation commit `b49acf19c5541a1eb195d1ca48516b4c11235857`, tree `5f9353d3fa16bd41738bdcd856098391a6d7a43c`;16 changed paths. This is not the final merge-validation candidate.

R00 integration is immediate: Program passes its existing `CatalogBrowser` to `NativeDocumentSaveDesktop` instead of the raw lookup reader. All five native review consumers pass the same existing typed directory controller. Constructor additions are optional for existing explicit simulator views. No A-owned settings/global UI/packaging or shared control contract changes are required. Coordinator must preserve any prior A Program edits when integrating exact pins; no moving A ref is merged here.

DB-pattern proof: no persistence source changes. Type selection uses existing `ITypeLookupReader`; name reads call bounded `ReadTypeNamesAsync`, selected person names call `ISearchPersonDirectory.ReadSearchPersonNamesAsync`, storage uses existing original `IStorageLookupReader` hierarchy/selected-route operations. The old empty-filter full catalog loop is deleted. No save transaction/target/column/procedure mutation is altered, and no picker grants authority. Native save/recovery contracts retain their original guards.

Protected user blob remains `abf9a00dd0f61be53ee2f8530d805368d6b83e76`; experiments are untouched. Runtime proof is an actual WPF HWND with synthetic read/default ports; it never invokes native Save. Real ordinary-operator/domain route acceptance remains separately identified.
# R01 checkpoint

Code `1ad5d31b2803deedbd8bdadb3c28732246b71101`, tree `29a6e62745c65b9c3c7c9cb38533acabd8cfff46`.
Application Startup contracts/dispatcher/target service; Infrastructure Startup decoder/Windows IPC; Persistence Startup original image identity reader; Core Archive selection/navigation; WPF Program/MainWindow/DocumentWindow actual owners; StartupCommandLine typed request; new focused tests and LegacyLaunchProof.

Program owns normal native resident IPC before SQL composition. Existing owner forwards once and exits with an admission status; explicit demo and known UDC callbacks remain separate. MainWindow owns execution on its dispatcher and calls MarkReady after observed initialization. Close cancels launch admission only after existing dirty/native-close approval; owned child closure precedes queue drain and dependency disposal. A settings/console endpoint is not fabricated; ConsoleLaunch has an explicit safe refusal until a narrow owned integration is provided. Do not overwrite B-owned Program/MainWindow partials with a moving A ref.

DB source proof: legacy DocImageDALC tableName vwИзображенияДокументов, idField КодИзображенияДокумента. New SELECT TOP(2) КодДокумента reads this same view only; no server-visible mutation. BGA-001 remains PARTIAL pending source callback and subsequent R02/R07/R08 consumers/native requested-page proof.

# R03 / scanner checkpoint

Code `915da5652f7846333825f29e6f47e728b9e233e1`, tree `49c8fe7d7b64600adffa5953da51f9736112bae6`. FaxSummary.Facts and FaxReadBatch are additive contracts. IFaxWorkspaceStore.SetReadBatchAsync default refuses; native provider performs one original SetField UPDATE and no fallback. Current native FaxWindow has local Extended selection and a property pane; shared FeatureUi/Controls remain unchanged. FaxViewModel exposes selection-aware capabilities and retains mutation Unknown across refresh.

NotificationSubscription accepts condition12; session.SelectFaxFolders owns up to8 numeric folders and rejects stopped receiver callbacks. SqlNotificationSubscriptionStore preserves original registration fields/renewal/removal; added source authorization checks only vwПапкиФаксов visibility. NativeFaxDesktop receives the existing subscriptionFactory and ISearchEmployeeReader through Program. Its new partial owns watcher/reload queue and drains them at release. No polling timer/shared lock was added. Fax/date/yes-no presentation is narrowly functional; no A-wide localization/settings edits.

NativeIncomingDesktop's folder-kind parameter defaults to Scanner for existing GotoScan paths and is passed unchanged to local/UNC adapters. R07 will supply explicit SystemFolder for ordinary paths. Actual live SQL/notifications acceptance remains distinct from synthetic GUI and actual SMB metadata evidence.

