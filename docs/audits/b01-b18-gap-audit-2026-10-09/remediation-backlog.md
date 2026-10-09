# Проверяемые задания на исправление

Product baseline `0c9df0a4fbce1d2b2d5b133edc0ca259cd100c40`. Это **предложения пакетов**, не разрешение менять текущий read-only audit task. Координатор назначает владельцев/ветки и whitelist; перед реализацией сверить актуальную базу. Все existing roots ниже имеют одного владельца, R00 единолично меняет shared composition. Пути в «Новые файлы» — проектируемые, не уже существующие артефакты. Пакеты не merge moving A source.

## Порядок и общие критерии

Сначала typed контракт соответствующего R01–R08, затем R00 wiring этого подпути: зависимости от R00 в пакетах означают **финальную интеграцию**, а не цикл, запрещающий начать реализацию. Независимые R04 paged lookup/R03/R05 можно закончить до real EWS/driver проверки. Для gated mutations сначала source/contract decision по ADR, затем реализация; нельзя просто снять refusal. R09 только diagnosis пока нет причины.

Каждый будущий пакет: legacy event/rights/actor/server-visible targets/side effects → portable port/provider → actual desktop → meaningful focused tests → own finite GUI proof, где безопасно и есть authorized fixture → отчёт с exactsource/hash/outcomes. SQL2008R2, no DDL/new audit-field writes, native save без simulator fallback. Logs common ILogger/Compliance: safe operation/phase/outcome/HResult; raw SQL/path/document/token/exception message запрещены. File sharing32/33 отдельно ACL5; captured source lifetime, finally release, cancellation/unknown and no unsafe replay обязательны.

Protected пользовательский DocumentEditingHostService.cs **не передан ни одному пакету**. Если коррекция entry predicate требует его — coordinator оформляет отдельное согласованное владение до изменения. Shared Controls/Guard/config/registry/DIV отдельно, не включены по умолчанию. Каждый accepted behavior divergence оформлять до изменения в едином canonical DIV по решению координатора.

## R00 — Единая composition и доступность desktop-команд

Приоритет P1; находки BGA-002, BGA-004, BGA-013, BGA-014, BGA-015, BGA-016. Зависимости: R01–R08: typed contracts before corresponding wiring.

Единственный владелец перечисленных shared roots. Подключить typed producer/consumer contracts, captured selection/version/actor, common external contexts и child actions. Убрать фиксированные CapabilityUnavailable только после готовности соответствующего provider. Не переносить SQL/файлы в UI. Изменения settings/global UI согласовать с А, не merge его движущийся ref.

Existing files/roots (исключительное владение пакета):

- [Program.cs](../../../src/DocView.Presentation.Wpf/Program.cs)
- [](../../../src/DocView.Presentation.Wpf/MainWindow/)
- [DocumentWindow.Actions.cs](../../../src/DocView.Presentation.Wpf/DocumentWindow/DocumentWindow.Actions.cs)
- [DocumentEditingRuntime.Views.cs](../../../src/DocView.Presentation.Wpf/DocumentEditor/DocumentEditingRuntime.Views.cs)
- [DocumentEditorSurface.cs](../../../src/DocView.Presentation.Wpf/DocumentEditor/DocumentEditorSurface.cs)
- [DocumentEditorSurface.Menus.cs](../../../src/DocView.Presentation.Wpf/DocumentEditor/DocumentEditorSurface.Menus.cs)
- [ArchiveShellViewModel.cs](../../../src/DocView.Presentation.Core/Archive/ArchiveShellViewModel.cs)
- [ArchiveWorkspaceViewModel.cs](../../../src/DocView.Presentation.Core/Archive/ArchiveWorkspaceViewModel.cs)
- [ArchiveWorkspaceViewModel.Navigation.cs](../../../src/DocView.Presentation.Core/Archive/ArchiveWorkspaceViewModel.Navigation.cs)

Новые файлы (предлагаемые):

- Не требуются; typed providers приходят из своих пакетов.

Приёмка: Desktop availability по Work/Shared/Found/Catalog/Document/Fax/Mails/SystemFolder/Scaner; empty/loading/denied/dirty/busy/multi-selection, revoke/refresh/cancel/close, late callbacks. Production factories не используют simulator fallback. Каждый подпуть закрывать вместе с prerequisite-пакетом, R00 не является ожиданием полной реализации всех остальных.

## R01 — Legacy CLI/XML, single-instance IPC и callback dispatch

Приоритет P1; находки BGA-001. Зависимости: нет.

Сверить HideForm.ProcessXML/текстовые формы и Program.CheckSingleInstance. Сделать типизированный bounded parser/dispatcher для opendoc/image/page, известных save/answer/return callbacks и существующей legacy маршрутизации; права и допустимые negative-image значения из исходного контракта. Single-instance scope по legacy/DIV до реализации, без общего Agent guard. XML size/depth limits, validation/default-deny, owner/cancellation, маршрутизация в существующий DocumentSessionRegistry.

Existing files/roots (исключительное владение пакета):

- [StartupCommandLine.cs](../../../src/DocView.Infrastructure/Configuration/StartupCommandLine.cs)

Новые файлы (предлагаемые):

- `src/DocView.Application/Startup/LegacyLaunchRequest.cs`
- `src/DocView.Infrastructure/Startup/LegacyLaunchDecoder.cs`
- `src/DocView.Infrastructure/Startup/WindowsLaunchIpc.cs`

Приёмка: Valid/invalid XML и текст, duplicate same document vs independent windows, SID/session routing, existing UDC callback regression, delayed/repeated IPC, sender close, native readonly opening requested page; ни одной непрошенной записи/отправки.

## R02 — Внутренние сообщения из Found/Catalog и дочернего Document

Приоритет P2; находки BGA-002. Зависимости: R00 integration.

Принимать captured document IDs с исходным actor/acting-for, а не только WorkDocument membership. Сохранить оригинальный SqlMessageDispatcher, рассылки и права. Child Document получает ту же отправку; WorkPlaces из Found/Catalog уже работает. Не добавлять неактивные internal Reply/ReplyAll.

Existing files/roots (исключительное владение пакета):

- [MessageSendViewModel.cs](../../../src/DocView.Presentation.Core/Messages/MessageSendViewModel.cs)

Новые файлы (предлагаемые):

- `src/DocView.Application/Messages/CapturedMessageDocumentSelection.cs`
- `src/DocView.Presentation.Core/Messages/MessageDocumentSelectionController.cs`

Приёмка: Одинаковая отправка из каждого допустимого legacy контекста; stale/revoked selection, batch partial outcomes, двойной submit, close, счетчики/UDP без новых server-visible writes.

## R03 — Полный native fax desktop и его инвалидирование

Приоритет P2; находки BGA-003, BGA-011, BGA-012, BGA-021. Зависимости: R00 factory integration.

Подключить numeric folder UDP12 и owned file invalidation к правильному folder/actor; не изобретать GUID в wire. Восстановить source-backed CSID/addresses/modem/speed/duration/pages/editor facts и ресурсные статусы/даты/yes-no. Save/Mail должны учитывать выбранную разрешённую строку и busy, на refresh сбрасывать выбор. Read/unread и captured batch read toggle — оригинальный SetField pattern, не новые поля. Multi-select локально в FaxWindow, общий FeatureUi.Grid не менять. Discovery всех разрешённых папок поступает из R07.

Existing files/roots (исключительное владение пакета):

- [FaxModels.cs](../../../src/DocView.Domain/Fax/FaxModels.cs)
- [FaxNotificationSession.cs](../../../src/DocView.Application/Fax/FaxNotificationSession.cs)
- [NotificationSubscriptionSession.cs](../../../src/DocView.Application/Notifications/NotificationSubscriptionSession.cs)
- [FaxViewModel.cs](../../../src/DocView.Presentation.Core/Fax/FaxViewModel.cs)
- [FaxWindow.cs](../../../src/DocView.Presentation.Wpf/Fax/FaxWindow.cs)
- [NativeFaxDesktop.cs](../../../src/DocView.Presentation.Wpf/DocumentSave/NativeFaxDesktop.cs)
- [SqlFaxWorkspaceStore.cs](../../../src/DocView.Persistence.SqlServer/Fax/SqlFaxWorkspaceStore.cs)

Новые файлы (предлагаемые):

- `src/DocView.Presentation.Core/Fax/FaxPropertyDisplay.cs`

Приёмка: Чужая папка/late UDP не обновляет view; refresh coalescing/cancel/close unsubscribe; properties empty/denied/raw status mapping; Save/Mail no selection disabled; single read↔unread и mixed batch original writes. Synthetic ports допустимы в tests, live fax send этим не принимается.

## R04 — Native B13 mutation, split/recovery и ленивые Save справочники

Приоритет P1; находки BGA-005, BGA-006, BGA-007, BGA-008, BGA-017. Зависимости: ADR-0007 full facts/CAS decision before enabling mutations; R00 action integration.

Первый независимый slice — lazy/searchable metadata (1025+ строк не мешают открыть Save): existing lookup ports, только selected/default IDs и видимые страницы. Далее точная legacy matrix replace/copy/printed replace/merge/delete/eform delete, Mode0 effects и original connection/procedure boundaries. Зафиксировать доступные исходные факты, CAS/atomicity и unknown outcomes до изменения gates: повторное чтение не CAS; master установлен не значит полный контракт доказан. Native split remainder и missing-group continuation — protected captured approvals/journal, evidence reconcile, не повторять committed first result. Существующую recovery read-only сохранить.

Existing files/roots (исключительное владение пакета):

- [SqlNativeDocumentSaveRepository.cs](../../../src/DocView.Persistence.SqlServer/DocumentSave/SqlNativeDocumentSaveRepository.cs)
- [](../../../src/DocView.Application/DocumentArchiveMutations/)
- [DocumentSaveCoordinator.CompletionContinuation.cs](../../../src/DocView.Application/DocumentSave/DocumentSaveCoordinator.CompletionContinuation.cs)
- [DocumentSaveRemainders.Replacement.cs](../../../src/DocView.Application/DocumentSave/DocumentSaveRemainders.Replacement.cs)
- [DocumentSaveCompletionContinuation.cs](../../../src/DocView.Application/DocumentSave/DocumentSaveCompletionContinuation.cs)
- [NativeDocumentSaveDesktop.cs](../../../src/DocView.Presentation.Wpf/DocumentSave/NativeDocumentSaveDesktop.cs)
- [NativeDocumentSaveDesktop.Acquisition.cs](../../../src/DocView.Presentation.Wpf/DocumentSave/NativeDocumentSaveDesktop.Acquisition.cs)
- [NativeDocumentSaveDesktop.Recovery.cs](../../../src/DocView.Presentation.Wpf/DocumentSave/NativeDocumentSaveDesktop.Recovery.cs)
- [NativeDocumentSaveDesktop.Fax.cs](../../../src/DocView.Presentation.Wpf/DocumentSave/NativeDocumentSaveDesktop.Fax.cs)
- [NativeDocumentSaveDesktop.Udc.cs](../../../src/DocView.Presentation.Wpf/DocumentSave/NativeDocumentSaveDesktop.Udc.cs)
- [DocumentSaveWindow.cs](../../../src/DocView.Presentation.Wpf/DocumentSave/DocumentSaveWindow.cs)
- [DocumentSaveWindow.Layout.cs](../../../src/DocView.Presentation.Wpf/DocumentSave/DocumentSaveWindow.Layout.cs)
- [DocumentRenditionSaveWindow.cs](../../../src/DocView.Presentation.Wpf/DocumentSave/DocumentRenditionSaveWindow.cs)
- [DocumentSaveRemainderWindow.cs](../../../src/DocView.Presentation.Wpf/DocumentSave/DocumentSaveRemainderWindow.cs)
- [NativeSaveArchiveWindow.cs](../../../src/DocView.Presentation.Wpf/DocumentSave/NativeSaveArchiveWindow.cs)

Новые файлы (предлагаемые):

- `src/DocView.Persistence.SqlServer/DocumentArchiveMutations/SqlNativeArchiveMutationBoundary.cs`
- `src/DocView.Presentation.Core/DocumentSave/PagedSaveDirectoryViewModel.cs`

Приёмка: Каждый исход и fail point file+SQL: conflict/denied/partial/unknown/crash/restart/commit-before-ack, original fields/procedures, side effects, no auto replay. 1025+ lookup/filter/stale/reverse completion/cancel bounded metadata во всех Save entrypoints. SQL2008R2 и обычный оператор отдельно. Protected пользовательский DocumentEditingHostService.cs не менять; если без него required entry недоступен — отдельное coordinator assignment.

## R05 — UNC Download и bounded streaming PDF release writer

Приоритет P2; находки BGA-009, BGA-010. Зависимости: нет.

Изолированный finite UNC publisher с owned temp/handle/collision policy, honest per-file partial/unknown, reconnect/cancel; сохранить rights/audit originals. Streaming/limited-spool PDF metadata release marks без 64MiB/1024-pages как бизнес-предела; форматы/аннотации/штампы/fidelity и конфликты не терять. Просто поднять лимит или убрать NTFS gate не считается исправлением.

Existing files/roots (исключительное владение пакета):

- [LocalDiskOutputPublisher.cs](../../../src/DocView.Infrastructure/DocumentOutput/LocalDiskOutputPublisher.cs)
- [LocalDiskOutputPublisher.Publication.cs](../../../src/DocView.Infrastructure/DocumentOutput/LocalDiskOutputPublisher.Publication.cs)
- [LocalDiskOutputContracts.cs](../../../src/DocView.Infrastructure/DocumentOutput/LocalDiskOutputContracts.cs)
- [ArchiveDiskReleaseFacts.cs](../../../src/DocView.Infrastructure/DocumentOutput/ArchiveDiskReleaseFacts.cs)
- [ArchiveReleaseMetadataWriter.Pdf.cs](../../../src/DocView.Imaging/Output/ArchiveReleaseMetadataWriter.Pdf.cs)

Новые файлы (предлагаемые):

- `src/DocView.Infrastructure/DocumentOutput/NetworkDiskOutputPublisher.cs`

Приёмка: Разрешённый собственный SMB fixture + local regression: существующая цель/locked source/locked target/ACL-denied/network lost/partial batch/cleanup/reopen. HResult32/33 отдельно от5, без raw paths в логах. PDF >64MiB и >1024pages с bounded peak memory, physical marks and original audit mapping.

## R06 — Editor prepared Mail и crop/subset Print producers

Приоритет P2; находки BGA-004. Зависимости: R00 callback integration.

Передавать finished immutable edited artifact через existing owned preparation ports в Mail/Print UI. Exact page selection/crop/DSP/notes options, rights and archived-document audit. Не брать заново archive bytes после редактирования; dirty checkpoint не создаётся PrepareOutput. R05 output files и существующие ArchiveMail/PrintPreparation этим пакетом не править.

Existing files/roots (исключительное владение пакета):

- [DocumentEditingOutputContracts.cs](../../../src/DocView.Application/DocumentEditingSession/DocumentEditingOutputContracts.cs)
- [DocumentEditorViewModel.Output.cs](../../../src/DocView.Presentation.Core/DocumentEditorViewModel/DocumentEditorViewModel.Output.cs)

Новые файлы (предлагаемые):

- `src/DocView.Infrastructure/DocumentOutput/EditorMailPreparation.cs`
- `src/DocView.Infrastructure/DocumentOutput/EditorPrintPreparation.cs`

Приёмка: Изменённые/переставленные/selected/cropped страницы физически соответствуют prepared artifact; mutation-after-capture rejected, cancel/close drains, Save/download regression. Synthetic mail/print ports проверяют код; actual отправка/оборудование USER_DEFERRED.

## R07 — External context projections, folder discovery и Scaner semantics

Приоритет P2; находки BGA-013, BGA-015. Зависимости: R00 common tree integration.

Source-authorized FaxIn/Out folder discovery (не только один configured folder), Mails/SystemFolder/Scaner projections и original selection/navigation behavior. Native GotoScan должен передавать Scanner kind; сохранить legacy parsing scan timestamp/description/format и mixed import protections. WIA Scan replacement уже отдельный DIV141. Если отдельные окна выбраны вместо общих context roots — до поведения явный coordinator DIV с равными функциями.

Existing files/roots (исключительное владение пакета):

- [NativeIncomingDesktop.cs](../../../src/DocView.Presentation.Wpf/DocumentSave/NativeIncomingDesktop.cs)
- [DirectoryIncomingFileSource.cs](../../../src/DocView.Infrastructure/Acquisition/DirectoryIncomingFileSource.cs)

Новые файлы (предлагаемые):

- `src/DocView.Application/Workspace/ExternalFolderCatalog.cs`
- `src/DocView.Persistence.SqlServer/Fax/SqlAuthorizedFaxFolderReader.cs`
- `src/DocView.Presentation.Core/Workspace/ExternalContextProjection.cs`

Приёмка: 11 contexts transitions/back/refresh/revoke/empty; multiple allowed fax folders vs чужие; valid/malformed scanner filenames; watcher bursts/errors/closed view and owned mixed batch recovery. Actual WIA discovery/capture отдельно deferred.

## R08 — PrintDoc/eform renderer contract и post-save form handoff

Приоритет P2; находки BGA-014, BGA-016. Зависимости: Original renderer/template/language/version contract; R00 callback integration.

Восстановить исходный выбор форм/версий/языка/печатной формы и typed producer в IPrintPreparation. Eform-only route не требует SelectedImage. Post-save callbacks открывают captured committed doc/form IDs через существующий creation/browser workflow, finite owner; ошибка optional follow-up не превращает committed Save в failed/повторяемый. Modern browser endpoint validation отдельно, LegacyIE POC не production renderer.

Existing files/roots (исключительное владение пакета):

- [DocumentSaveDesktopActions.cs](../../../src/DocView.Presentation.Wpf/DocumentSave/DocumentSaveDesktopActions.cs)

Новые файлы (предлагаемые):

- `src/DocView.Application/ElectronicForms/ElectronicFormPrintPreparation.cs`
- `src/DocView.Infrastructure/ElectronicForms/NativeElectronicFormPrintProducer.cs`
- `src/DocView.Presentation.Core/ElectronicForms/CommittedSaveFormHandoff.cs`

Приёмка: Eform-only/multiple versions/language/denied/cancel/renderer failure/close, source-backed template and print output facts; Save committed then form failure preserves committed receipt. Stub renderer tests — только contract acceptance, real endpoint/domain отдельная приёмка.

## R09 — Root-cause диагностика трёх исторических нестабильностей

Приоритет P2; находки BGA-018, BGA-019, BGA-020. Зависимости: нет.

Cold bounded actual-worker bootstrap и readiness F06 по тем же captured selection/actor, safe typed timeline; S04 — native HWND/client/monitor/DPI vs UIA до/после повторного maximize/restore. Сначала воспроизведение и владельцы failing seam, затем отдельный узкий source correction. Увеличение sleep/cache default или глобальная блокировка не устраняют причину.

Existing files/roots (исключительное владение пакета):

- Нет: product source сначала read-only diagnosis.

Новые файлы (предлагаемые):

- `tools/validation/gap-remediation-diagnostics/Invoke-ColdWorkspaceProbe.ps1`
- `tools/validation/gap-remediation-diagnostics/Invoke-NativeWindowGeometryProbe.ps1`

Приёмка: Exact source/binary hashes, first failure retained, real exit+owned finally cleanup. Не маркировать fixed по двум старым sequential passes, constructor-only probe или первому warm retry. Тесты только нужного seam, не full suite.

## Отдельные зависимости / передача

- **DEP-A19:** global settings/MessageSettings/locale UI — нынешнее задание А; передать список consumers, не внедрять вместо него. После accepted pinned A source — отдельная integration проверка.
- **ENV:** authorized EWS/SMTP, print/UDC/PDF24/scanner/fax/web и ordinary-operator/ACL/SQL2008R2 acceptance — отдельные реальные прогоны. Они не отменяют missing code criteria R01–R08 и не закрываются synthetic tests.
- **Fax send contract:** оригинальный status-only sp_SendFax недостаточен для доказанного job identity/reconcile/cancel. Исследовать доступный source-server contract, сохранить accepted failclosed gate; новые SQL процедуры/схема не разрешены этим backlog. Не выдавать успешную Submit invocation за delivered fax.
- **UI acceptance:** после functional wiring reachable states, legacy comparison и реальный DPI; ни 86 source classes, ни 35 прежних native checkpoints не заменяют эту работу.

## Трассировка закрытия

| Finding | Пакет | Что должно быть доказано |
| --- | --- | --- |
| BGA-001 | R01 | Parser tables include malformed/DTD/duplicates/invalid IDs/pages/callback limits; two actual processes forward once; startup/shutdown/dirty cancellation, callback success/error/cancel, no alternate SQL workflow. |
| BGA-002 | R00, R02 | Work/Substitute/Catalog/Found/Document plus source-valid shared scope: captured IDs survive navigation; denied/revoked/read-only,100/101 selection, cancel/unknown commit and zero automatic resend. Inactive internal reply branches are not invented. |
| BGA-003 | R03 | Condition12 for own/other folders, duplicates/reordered/malformed/burst/drop, arrival before/after SQL, active/inactive/close/reconnect; bounded reload, no save/mutation/resend; native wire contract is unchanged. |
| BGA-004 | R00, R06 | Fake transports inspect page order/crop/rotation/annotation/stamp output and source seal; stale/revoke/cancel/accepted-then-lost/cleanup failure; no Download right/log substituted for Email/Print. Physical/mail domain acceptance is separate. |
| BGA-005 | R04 | Faults/concurrent legacy change at metadata commit/file action/completion; signed/main/printed inventory/revoke; physical bytes and expected full revision, exact IDs and one original dispatch; Unknown retains original draft/stage and never retries. |
| BGA-006 | R04 | Pure full-facts truth tables and fault injection at each original phase; no effectful Mode0 preflight; exact survivor/target; signatures/main/fax log/last-content refusal; owned synthetic native destructive acceptance only in separately authorized task. |
| BGA-007 | R04 | Selected+remainder order/deleted/crop pages, cancellation at each phase, concurrent source, accepted first phase followed by failed/unknown second; original draft retained and no duplicate first save. |
| BGA-008 | R04 | Partial groups/crash/restart/stale approval/revoke/foreign actor/journal tamper/unknown group write; completed groups never repeat, content dispatch count stays1; visible partial status survives cleanup. |
| BGA-009 | R05 | Authorized owned UNC fixture: sharing32/33, ACL5, disconnect/diskfull, changed target, CopyName/Replace/Skip/Cancel, partial batch, source bytes/audit, no foreign cleanup or unknown auto-overwrite. |
| BGA-010 | R05 | Boundary64MiB/1024 and above, readback of exact mark/LogID, original text/fonts/vector/annotations, cancel/worker failure/peak memory; no unmarked result exposed after audit failure. |
| BGA-011 | R03 | Incoming/outgoing/null/unknown status/date, original resource mappings, hidden/revoked rows, late file and refresh during open; constructor bindings and focused visual check use the same captured facts. |
| BGA-012 | R03 | Empty/ready/saved/denied/Unknown/busy/refresh/reselection transitions update buttons; zero native effects on refused clicks; actual constructor/view regression. |
| BGA-013 | R00, R07 | All11ContextModes: empty/loading/ready/error/no-rights/busy/dirty/multi-selection, source-specific date/filter/sort/profile, back/F5/close, no stale IDs/bytes after context change. Existing separate feature windows must keep working. |
| BGA-014 | R00, R08 | Fake actual contract: chosen form/version/language, denial/stale data, renderer timeout/crash, actual page geometry/order/finish; no fake archive image and no production simulator fallback. Then separately verify original renderer in real domain. |
| BGA-015 | R00, R07 | Same source-style filename in Scanner/SystemFolder, malformed timestamp fallback/local-vsUTC, PDF/TIF vsPNG/TIFF sets, identical local/UNC behavior; no hardware needed for this code acceptance. |
| BGA-016 | R00, R08 | Fake post-save confirmed IDs/slave/denied/close/navigation failure: correct captured target, one owned form handoff, committed receipt retained, no repeated Save or message. |
| BGA-017 | R04 | 1025/large paged directory including valid selected ID after row 1024, removed IDs, filter/reverse completion/cancel/close and all save routes; bounded realized rows/metadata, dialog opens without enumerating full directory. Existing small fixture behavior remains. |
| BGA-018 | R09 | Reproduce original sequence, retain first failure and bounded cause evidence; compare correct owner/denied states; after actual fix targeted repeated reproductions pass with normal owned exit. Green unrelated route is insufficient. |
| BGA-019 | R09 | Actual cold failure reproduced/rooted or explicitly still unverified; targeted cause fix includes actual normal exit and stale-read rejection, with no broad full-suite retry. |
| BGA-020 | R09 | Repeated maximize/restore at available monitor DPI with exact actual window state, retained page/manual profile and no-clipping bounds; report unavailable highDPI separately. |
| BGA-021 | R03 | Read fax can become unread; unread fax can become read.; Mixed and repeated selections produce only authorized original ReadField writes; cancellation and per-row failure remain observable.; No changes to fax spam behavior or new database columns. |

После исправления каждая находка имеет exact implementing SHA, scoped tests/native proof или явно оставленный live gate. Один общий PASS не закрывает остальные source findings. Historical suspected issues можно закрыть только root-cause/обоснованным source disposition, а не отсутствием ошибки на warm stand.
