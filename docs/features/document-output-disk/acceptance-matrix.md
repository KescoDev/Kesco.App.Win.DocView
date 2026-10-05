# B14.02: матрица будущей приёмки

05.10.2026: **при передаче B14.02 ни один новый сценарий ниже не исполнялся**.
Тогда новые tests, GUI и real filesystem/SQL publication были вне задания.
Последующее B14.03 разрешило новые tests и локальный adapter; выполненные cases
отмечены ниже, historical B14.02 handoff не переписан. Ссылки на legacy методы
раскрыты в [legacy-analysis.md](legacy-analysis.md).

| ID / вход | Expected outcome | Будущий уровень | Legacy evidence |
| --- | --- | --- | --- |
| A01 Single valid local artifact, свободное имя | Один Published, operation/item/destination/length точны; оба lease Released; PublishedFiles содержит только этот файл. | Application fake, adapter contract | TryToDownloadFile / CopyFile |
| A02 Three valid artifacts | Порядок plan; максимум один artifact/destination одновременно, три точных receipt без обещания atomic batch. | Application fake, filesystem integration | StartDownload / BatchProcessing(false) |
| A03 Same logical names | Domain не отвергает; publisher выбирает base, base_copy_1, далее первое доступное N; реальные имена отражены в receipt. | Adapter contract/integration | TryToDownloadFile while File.Exists |
| A04 Existing base and copy_1 | CopyName выдаёт copy_2; existing files не меняются. Concurrent collision требует нового выбора/guard, а не overwrite. | Filesystem/network race | TryToDownloadFile; staging safety D02-02 |
| A05 Replace / skip / cancel collision intent | Гейт: request поддерживает только CopyName; unknown enum отвергается до портов. Отдельный single-editor Yes/No не имитируется новым Download. Cancel caller отдельно в A09/A10. | Domain + будущий single-editor/UI assignment | Editor CopyPlainImageSafeThread / SaveImageSafeThread; D02-04 |
| A06 Locked target | Typed Locked если эффект достоверно отсутствует; никакого Exists success; последующие known-safe items продолжаются. | Adapter filesystem fault | ImageModel.SaveFile/CopyFile catch; TryToDownloadFile Exists bug |
| A07 Access denied | Typed AccessDenied; transferred leases Released, probe не служит гарантией публикации. | Adapter integration | CheckPath / IsDirectoryWritable / SaveFile |
| A08 Disk full mid-stage/commit | Failed DiskFull только при доказанном отсутствии finished output; повреждённый final не выдаётся как Published; cleanup temp. Если remote commit неизвестен, A17. | Adapter fault/integration | WriteFileBytesToFile/Create; D02-02 |
| A09 Cancel before acquire | Все Cancelled, ни один порт не выпускает artifact/target; Cleanup NotRequired. | Application fake | Новый cancellation contract D02-06; legacy Freeze не отмена |
| A10 Cancel after acquire/prepare before publish | Текущий Cancelled, cleanup всех полученных leases; remaining Cancelled; Publish не вызван. | Application fake | Новый ownership/cancellation contract D02-06 |
| A11 Published / known failed / published | Все три результата присутствуют; первый и третий в PublishedFiles, нет rollback. | Application fake | MakeDownloadTask / FinishDownloadOperations |
| A12 Cleanup on success/failure/cancel/unknown | Destination и artifact release вызываются отдельно с независимыми finite tokens. Release idempotent, не удаляет final/source. Failure первого release не мешает попытке второго; cleanup failure не меняет Published. | Application fake + filesystem ownership | В legacy staging нет; D02-02, lease contract |
| A13 Source changes just before guard | SourceChanged, не выпускается более новый artifact вместо captured plan. Wrong item/composition/Unavailable facts блокируют. | Domain/Application fake + owner integration | B14.01 ReviewedFacts; D02-07 |
| A14 Rights/support revoked before guard | RightsDenied либо UnsupportedCapability; никакой публикации при guard refusal. | Domain/Application fake + existing provider integration | DocControl.SaveToFile CanDownload; D02-07 |
| A15 Huge artifact | Workflow держит только bounded metadata и один lease, не byte[]/pixels/stream; future adapter измеряет chunk/native budgets, UI не буферизует whole file. | Performance/adapter integration | GetImageModelBytes legacy whole-file path; новое ownership ограничение |
| A16 Archive audit split-brain | Missing/nonpositive/mismatched archive admission блокирует до publisher. Audit success + publish fail оставляет existing audit. Publish success + later audit fail не легализует перенос аудита после output. Local artifact не имеет archive IDs/admission. | Application fake + future SQL/filesystem integration | MakeDownloadTask, BuildMark, LogDownloadDALC.Log; D02-01 |
| A17 Remote commit acknowledgement lost | Только Unknown PublicationUnconfirmed без fake receipt; дальнейшие Skipped NotAttempted; owner reconciles по attempt/item/destination. Не retry автоматически. | Network fault/adapter contract | Не проверено legacy runtime; конкретная ambiguity в analysis, D02-06 |
| A18 Late cancel after confirmed commit | Published и точный receipt остаются; отменяются лишь последующие элементы. Cleanup не наследует cancelled caller token. | Application fake/adapter contract | Новый contract D02-06 |
| A19 Reopen result, all/selected pages/options/mark | Будущая fidelity проверяет точное содержимое B14.01 и архивную метку. B14.02 Length/receipt не доказывают fidelity. | B12/B14 worker integration + supervised GUI | SaveFile / GetImageModelBytes / BuildMark, B14.01 graph |
| A20 Busy simultaneous submission | Второй batch: все Skipped Busy, ни одного acquire/prepare/publish; первый владеет до cleanup. | Application concurrency fake | StartDownload downloadStarted guard |
| A21 Operation timeout during prepublication/guard | Failed TimedOut при известном отсутствии commit; pending items Failed TimedOut. После entering publish escaping exception — A17; adapter должен вернуть known no-effect cancellation сам. | Application fake / finite adapter supervisor | Новые finite deadlines D02-06 |
| A22 Malformed/mismatched artifact or destination lease | InvalidPreparation/AuditAdmissionMissing/ProtocolViolation до release effect; даже malformed transferred lease cleanup вызывается. | Application fake | Новый exact binding contract |
| A23 Wrong receipt identity/name/length | Unknown ProtocolViolation, ни одного fabricated PublishedFiles; следующие NotAttempted. Duplicate publication ID либо корректный Published без final guard сохраняется как подтверждённый факт плюс WorkflowIssue ProtocolViolation, затем stop. | Application hostile-port contract fake | TryToDownloadFile false success; D02-02/D02-05 |

Платформенные имена: reserved/invalid chars, trailing dot/space, case folding,
UNC/long paths — дополнительная adapter matrix D02-03, без OS правил в Domain.
Зависший port должен останавливаться собственным bounded supervisor; контракт
workflow не обещает принудительную остановку произвольного некооперативного кода.

## Исполнено в B14.03 — 06.10.2026

132 new quick PASS + 2 Performance PASS, 0 FAIL/SKIP. Полный case→method→evidence,
команды и ограничения: [validation](../document-output-filesystem/validation.md).
Названия методов ниже из [нового test root](../../../tests/DocView.Tests/DocumentOutput/).
PASS относится к названному уровню; production SQL/native/GUI не подразумевается.

| Cases | Test methods / files | Actual result |
| --- | --- | --- |
| A01–A04 | `RealSelectionPublishesReopensExactBytesAndNeverChangesSource`, `BatchSameNamesProduceDistinctFinishedFilesInOrder`, `ExistingNamesAreOccupiedAndNeverOverwritten`, `CollisionBetweenGuardAndCommitRetriesWithANewGuardOrHonoursRevocation` — LocalDiskOutputTests.cs; `IndependentWritersRaceWithoutOverwritingEachOthersFinishedBytes` — Ownership.cs | PASS real NTFS, exact hash/receipt/no overwrite, base/copy_1/copy_2, case/directory and 4 independent writers |
| A05 | `InvalidCompositionNeverProducesAPlan` / `MisleadingOutcomeCombinationsAreRejected` — OutputPlanTests.cs; CopyName real cases A03/A04 | PASS supported CopyName/refusal policy. Single-editor replace/skip/collision cancellation choices remain separate assignment |
| A06–A08 | `ExistingNamesAreOccupiedAndNeverOverwritten`, `InjectedMidCopyFaultsAreTypedAndLeaveNoCompletedOrForeignFile`, `NativeFaultClassificationUsesTypeAndHResultRatherThanMisleadingExceptionMessage` — LocalDiskOutputTests.cs; `RealReadonlyStagingDeletionFailureIsRecoverableWithoutDeletingFinalOrSource` — Ownership.cs | PASS real locked **occupied** target selects another name, real readonly cleanup AccessDenied; mid-copy Locked/AccessDenied/DiskFull injected type/HResult. No real disk filling/ACL change |
| A09/A10/A18/A21 | `CancellationRespectsTransfersAndConfirmedPublication`, `TimeoutBeforePublicationDiffersFromCallerCancelAndOwnerCanClose` — DiskOutputWorkflowTests.cs; `CopyAndCommitCancellationHaveKnownEffectsAndIndependentCleanup` — LocalDiskOutputTests.cs | PASS controlled contracts + real async copy/precommit/late rename, caller cancel distinct from timeout; final stays Published |
| A11/A12 + R1 | `KnownPartialFailurePreservesOrderAndConfirmedReceipts`, `R1UnresolvedCleanupStopsBatchAndSubmissionsUntilExplicitRecovery`, `R1BothFailedReleasesAreRetainedAndIndependentlyRetried`, `FailedDisposeKeepsClosedQuarantineRecoverableWithoutReplayingPublish` — DiskOutputWorkflowTests.cs; cleanup/repetition/foreign-staging Ownership.cs methods | PASS ordered partial results, independent releases, quarantine blocks resources, max one item's retained leases, release-only recovery |
| A13/A14 | `LastGuardUsesExactCurrentSourceAndRightsAndPreservesRefusal` — DiskOutputWorkflowTests.cs; `RevocationAfterStagingCannotPublishAnyFile` / collision-retry test — LocalDiskOutputTests.cs | PASS synthetic current facts, real staging/guard/rename refusal; provider SQL truth remains gate |
| A15 | Both OutputPerformanceTests.cs methods | PASS real 32/512 MiB/1 GiB streaming/hash/process metrics, cancellation and two-writer collision; [numbers](../document-output-filesystem/performance.md) |
| A16 | `ArchiveAdmissionCannotBeInventedOrBorrowedByLocalOutput` — DiskOutputWorkflowTests.cs | PASS contract fixtures/admission binding. Actual LogDownload timing/targets/mark/native bytes remain named integration gate |
| A17 | `UnknownAndAllReceiptViolationsStopWithoutLosingConfirmedFiles` — DiskOutputWorkflowTests.cs; `ExplicitLocalReconciliationUsesPinnedIdentityAndHashAndNeverReplaysAnUnknownAttempt` — Ownership.cs | PASS fake Unknown stop and injected local acknowledgement loss with actual FileID/SHA256 evidence, bounded retention; **не UNC/SMB PASS** |
| A19 | `SelectedMembershipProjectsCurrentOrderAndRetainsCapturedOptions` — OutputPlanTests.cs; real single/batch full-file hash tests — LocalDiskOutputTests.cs | PASS captured metadata and complete synthetic finished bytes. Real TIFF/PDF selected/crop/colour/layers/archive mark fidelity remains gate |
| A20 | `ConcurrentBatchIsBusyAndCloseCancelsDrainsItsActualOwnedJob`, `RecoverExecuteAndCloseCannotOverlapReleaseOrStartANewPublication` — DiskOutputWorkflowTests.cs | PASS finite controlled concurrency, no duplicate submit/acquire |
| A22 + R2 | `R2EveryPrepublicationProtocolViolationFailsStopsAndCleansTransferredLeases`, archive-admission tests — DiskOutputWorkflowTests.cs | PASS. Final hardened exact-binding/nonpositive length refusal is Failed ProtocolViolation (clarifies older InvalidPreparation alternative); all protocol diagnostics stop, malformed transferred resources cleaned |
| A23 + R2 | `UnknownAndAllReceiptViolationsStopWithoutLosingConfirmedFiles` — DiskOutputWorkflowTests.cs | PASS adversarial ID/length/name corpus, duplicate publication ID/missing guard preserve confirmed Published + workflow diagnostic and stop; malformed receipt becomes Unknown ProtocolViolation |
| Adapter platform/lifetime additions | InvalidWindowsNames/LongCustomName/FullTargetPathLimit/MissingDisposedLost... — LocalDiskOutputTests.cs; ExistingJunctionCandidate/CompletedArtifactHandle/ConcurrentRegistrationClose/ExplicitBudgets/StagingByteBudget/TwoOwnedPumps/MetadataAndPublication... — Ownership.cs | PASS real junction/root refusal, pinned source handle, explicit close/budgets, off-caller executor2/max8; unsupported UNC/cloud/long paths explicit gates |

Recovery/reconciliation не исправляет автоматически старый immutable Unknown
batch receipt, не повторяет publication и не удаляет final/source/чужое имя.
Actual tests доказывают local slice, а не подключение к production owners/UI.
