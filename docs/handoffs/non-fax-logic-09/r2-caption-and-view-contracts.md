# A R2 final independent implementation handoff

Pin product **2db528fc2567569ba001357480039e985e9ee52e**, tree **e63e7478d41b91f7a5ae670f7357bfedad551322** in `codex/agent-a-logic-completion-2026-10-10`. All seven former patches are applied/adapted (`e880ff49`, `r2-patch-status.json`); these are historical design artifacts, not patches waiting for B. Do not import a moving ref or the cancelled MERGE-ONLY-09 product. Final evidence: [report](../../audits/agent-a-non-fax-completion-r2-2026-10-10/report.md).

Exact static caption keys for B's UiTextCatalog:

| UIA ID / location | Source key |
| --- | --- |
| Menu.ScannerAdd | Сканировать в текущий документ… |
| Menu.ResetColumns | Сбросить колонки… |
| Menu.LegacyHelp | Справка… |
| Editor.Menu.ZoomSelection | Масштаб по выделению |
| Editor.Menu.SaveFragment | Сохранить выделенный фрагмент… |
| Editor.Menu.SavePart | Сохранить часть… |
| Editor.Menu.SaveSelectedAsStamp | Сохранить выделение как штамп… |
| Stamp.Maintenance.Window | Создать или изменить штамп |
| New maintenance hint | Заменить существующий штамп (без выбора — создать новый): |
| Stamp.Maintenance.Name | Название: |
| Stamp.Maintenance.NameEn | English name: |
| Stamp.Maintenance.Accept | Сохранить |
| Stamp.Maintenance.Cancel | Закрыть |

Main registry admits its keys; editor menu and new administrative window static properties are marked. Existing B views/UiTextCatalog are unchanged. Dynamic status in the new A view model includes known stamp ID/last confirmed stage and needs B's normal localization; provider/document data is not inserted into static captions.

`DocumentEditorSurface`/`DocumentEditorWindow` append optional typed `nativeSelectionSave`, then `nativeStampMaintenance`; prior parameter order remains. Stamp signature: `Func<DocumentEditorViewModel, EditorArchiveCopyCapture, EditorCropIntent, CancellationToken, Task>`. Both runtime child and embedded composition pass these delegates. Exact stable page/revision/crop is captured before the first await; transient canvas selection loss cannot erase an accepted capture, while later source/revision changes refuse.

New A-owned `DocumentStampMaintenanceWindow`/`DocumentStampMaintenanceViewModel` implement catalog create/replace; existing StampChoice/Signatures are unchanged. Owned close cancels/joins the sole command, and parent/runtime joins tracked views. Partial/Unknown shows last confirmed original SQL boundary and disables retry. No B ABI is invented.

`AcquisitionTarget.ImageId` is nullable: existing imageless document has null, never 0. Positive-image captures remain compatible; IsValidUnsignedTarget is JsonIgnore. Admission/recovery accepts positive document/context, absent-or-positive image and unsigned target. Native review checks full captured property/content baseline before original NewImage; first image requests MakeMain. Actual registered IncomingFilesWindow Import and scanner menu/factory closure are controlled-port verified; physical device/native SQL acceptance is separate.

Native retained SavePart reuses ProcessDocumentSaveJournal, original CAS and DPAPI companion metadata. Intent-before-copy, lost acknowledgement verification, reopen/review/transfer and explicit confirmed release are implemented. First save never replays; unresolved first fence blocks cleanup. **ADR0007 source-remainder overwrite stays disabled**. Existing chooser/remainder views use public contracts.

H02: actual child editor and actual embedded surface in a controlled owned host consume their own Combo popup Escape before draft/gesture cancellation. This proves production surface, not live DB-backed main inline pane. No global keyboard hook/B canvas change.

H04: optional `IDocumentSaveStandInteraction nonFaxFixture` avoids shared SaveGui construction, Loaded initialization and fax actions; normal defaults remain. Guarded `Invoke-RuntimeSettingsProof.ps1 -Case NonFaxStandRoot` after Build requires fresh private TEMP/proof hash. Actual normal/minimum 96-DPI root rendered and inspected; one shutdown/disposal, zero initialization/write/fax calls.

Production launch identity is product + SID + SessionId, independent of deployment path. Synthetic probes require explicit supported `--synthetic-invocation`; demo alone cannot bypass election. Expanded actual-entry proof passes tray, copied path, suspend/timeout/resume, drain, race and crash/restart. Broken pipe disconnects even when IsConnected=false; original first-instance kernel handle remains held. No foreign cleanup.

Native modal foreground proof is separately reproducible with `Invoke-Logic09Proof.ps1 -Case Modal` and pinned proof/WPF/Core hashes. Current session cannot foreground even the owned controlled main; **NOT_RUN_FOCUS_PRECONDITION**, not product PASS. Commands independently checks registered menus/lifetime. Another actual SID/session is required for identity isolation runtime acceptance.

Console integration awaits B's pinned typed host/protocol/execution contract and coordinator-authorized narrow transfer. CONSOLE-RAW-01 applies to eventual interactive console; file/export/Git masking remains. No logger roots/reflection console/stubs added.
