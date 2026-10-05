# B14.03: выполненная приёмка локального filesystem slice

06.10.2026, Windows NT 10.0.26100.0 / local NTFS / .NET 10.0.12, Release.
Starting task SHA `03f9c6465528a5dc0377772a63ab859535798a99`.
Новые tests созданы после реализации логики. Fixtures используют настоящий
OutputPlanBuilder, private synthetic files и уникальный временный root; не
reflection/internal constructors, production документы или SQL. Новые тесты
не включены в старые handoff B14.01/02 задним числом.

## Команды и фактический результат

Из корня checkout; schema/column checks, restore hooks, SQL и GUI не запускались.

```powershell
dotnet build src/DocView.Domain/DocView.Domain.csproj -c Release --no-restore -v:q
dotnet build src/DocView.Application/DocView.Application.csproj -c Release --no-restore -v:q
dotnet build src/DocView.Infrastructure/DocView.Infrastructure.csproj -c Release --no-restore -v:q
dotnet build 'Архив документов.sln' -c Release --no-restore -m:1 -v:q
dotnet test tests/DocView.Tests/DocView.Tests.csproj -c Release --no-build --no-restore --filter 'FullyQualifiedName~DocView.Tests.DocumentOutput&Category!=Performance' -v:q
dotnet test tests/DocView.Tests/DocView.Tests.csproj -c Release --no-build --no-restore --filter 'FullyQualifiedName~ArchitectureTests|FullyQualifiedName~MvvmTests|FullyQualifiedName~DocumentEditingStateTests|FullyQualifiedName~DocumentEditingSessionTests|FullyQualifiedName~EditorDisplayGeometryTests' -v:q
dotnet test tests/DocView.Tests/DocView.Tests.csproj -c Release --no-build --no-restore --filter 'FullyQualifiedName~DocView.Tests.DocumentOutput&Category=Performance' -v:q --logger 'console;verbosity=detailed'
git diff --check
```

| Проверка | Actual result |
| --- | --- |
| Domain / Application / Infrastructure builds | PASS, каждый 0 warnings/errors |
| Solution build после последних test additions | PASS, 0 warnings/errors |
| New quick suite | 132 discovered/executed, 132 PASS, 0 FAIL, 0 SKIP |
| Existing combined regression filter | 63 discovered/executed, 63 PASS, 0 FAIL, 0 SKIP |
| New Performance category | 2 discovered/executed, 2 PASS, 0 FAIL, 0 SKIP; внутри 32/512/1024 MiB, cancel и race |
| Focused dotnet format + verify-no-changes | PASS для собственных изменённых/new .cs во всех четырёх projects |
| Whitelist / whitespace | Собственный diff относительно полученного coordinator HEAD только в семи roots; git diff --check PASS. Общий diff от task SHA также содержит восемь incoming instruction/state files координатора, не правки Б; см. handoff |

Zero tests не считается PASS. Detailed performance numbers/reproducer находятся в
[performance.md](performance.md). Команды выполнялись на данном Windows стенде;
portable Domain/Application contracts не выдаются за исполнение ОС на другой платформе.

## Case → test → evidence

Все файлы tests ниже находятся в
[`tests/DocView.Tests/DocumentOutput/`](../../../tests/DocView.Tests/DocumentOutput/).
Ниже PASS относится к указанному synthetic/real/injected сценарию, не production parity.

| Case | Test method / file | Actual result / вид evidence |
| --- | --- | --- |
| Empty/default/duplicate/unknown enums/IDs, malformed OriginalFile, bounds | `InvalidCompositionNeverProducesAPlan`, `PageCapacityAndOriginalFileContradictionsAreNotSilentlyTruncatedOrConverted` — OutputPlanTests.cs | PASS, pure synthetic plan |
| Download/Email/Print independent; mixed rights не silent partial; Print/fragment gates | `TransportRightsAreIndependentAndPrintStillHasItsContractGate`, `MixedRightsRefuseTheWholeCaptureUntilAnExplicitSubsetIsChosen`, `DirectDownloadFragmentRemainsGatedAndPrintFragmentStillNeedsB16` — OutputPlanTests.cs | PASS, synthetic facts; Print transport не реализован |
| Stale/version/source/revision, missing/extra/mismatched current facts | `FreshFactsCannotRetargetAnImmutableCapture`, `MissingExtraAndMismatchedFactsNeverAuthorizeOutput` — OutputPlanTests.cs | PASS, synthetic facts; не SQL authorization |
| Current selected order, original page indices, options/crop/colour, detached capture, invalid pages | `SelectedMembershipProjectsCurrentOrderAndRetainsCapturedOptions`, `InvalidPagesHaveTypedRefusals` — OutputPlanTests.cs | PASS, metadata only; не codec fidelity |
| Raw names/reason/order/capacity, strict outcome factories | `NamesReasonsOrderAndMetadataBoundsArePreservedWithoutFilesystemPolicy`, `MisleadingOutcomeCombinationsAreRejected` — OutputPlanTests.cs | PASS, safe typed refusals; no trimming/implicit transport rights |
| Ordered published / known failed / published, no rollback | `KnownPartialFailurePreservesOrderAndConfirmedReceipts` — DiskOutputWorkflowTests.cs | PASS, contract fake |
| **R1** Failed/TimedOut artifact or destination release, второй release независим, batch/submission stop | `R1UnresolvedCleanupStopsBatchAndSubmissionsUntilExplicitRecovery`, `R1BothFailedReleasesAreRetainedAndIndependentlyRetried` — DiskOutputWorkflowTests.cs | PASS, contract fake; максимум leases одного item, Published сохранён |
| Recovery failures/repetition/concurrency, Execute/Recover/Close, disposal unresolved owner | `RecoverExecuteAndCloseCannotOverlapReleaseOrStartANewPublication`, `FailedDisposeKeepsClosedQuarantineRecoverableWithoutReplayingPublish` — DiskOutputWorkflowTests.cs | PASS, finite TCS/barriers; no republish |
| **R2** All prepublication protocol diagnostics stop, null/wrong/refused ports and bindings cleaned | `R2EveryPrepublicationProtocolViolationFailsStopsAndCleansTransferredLeases` — DiskOutputWorkflowTests.cs | PASS, adversarial contract fake, known no-effect Failed |
| Malformed receipt ID/length/name (`copy_0/01/-1/overflow`), duplicate publication ID/missing guard, Unknown stop | `UnknownAndAllReceiptViolationsStopWithoutLosingConfirmedFiles` — DiskOutputWorkflowTests.cs | PASS, hostile fake; valid confirmed Published + WorkflowIssue retained |
| Missing/nonpositive/mismatched archive audit admission; forbidden local synthetic admission | `ArchiveAdmissionCannotBeInventedOrBorrowedByLocalOutput` — DiskOutputWorkflowTests.cs | PASS, synthetic trusted-owner declaration; real LogDownload/mark BLOCKED below |
| Exact final guard rights/support/source/version/revision/availability, unavailable/timedout/extra facts | `LastGuardUsesExactCurrentSourceAndRightsAndPreservesRefusal` — DiskOutputWorkflowTests.cs | PASS, contract fake; issue preserved |
| Cancel before acquire/after acquire/after prepare/late; timeout vs caller cancel | `CancellationRespectsTransfersAndConfirmedPublication`, `TimeoutBeforePublicationDiffersFromCallerCancelAndOwnerCanClose` — DiskOutputWorkflowTests.cs | PASS, contract fake; cleanup independent finite tokens |
| Busy submit and close drains actual owned job; wrapped cleanup timeout | `ConcurrentBatchIsBusyAndCloseCancelsDrainsItsActualOwnedJob`, `CleanupDeadlineRemainsTimedOutWhenAPortWrapsItsCancellationInAnotherException` — DiskOutputWorkflowTests.cs | PASS, controlled cooperative jobs |
| Single complete local file receipt/hash/unchanged source/zero staging | `RealSelectionPublishesReopensExactBytesAndNeverChangesSource` — LocalDiskOutputTests.cs | PASS, **real NTFS** copy/rename/reopen/streamed SHA256 |
| Same-name batch base/copy_1/copy_2; occupied file/case/directory/locked existing file | `BatchSameNamesProduceDistinctFinishedFilesInOrder`, `ExistingNamesAreOccupiedAndNeverOverwritten` — LocalDiskOutputTests.cs | PASS, **real Windows** collision semantics, чужие bytes unchanged; occupied lock CopyName не Lock failure |
| Forced collision after guard, fresh retry guard/revocation; no final after staged revocation | `CollisionBetweenGuardAndCommitRetriesWithANewGuardOrHonoursRevocation`, `RevocationAfterStagingCannotPublishAnyFile` — LocalDiskOutputTests.cs | PASS, **real I/O + deterministic seam**, synthetic rights |
| Cancel copying/precommit, late after confirmed rename, operation timeout | `CopyAndCommitCancellationHaveKnownEffectsAndIndependentCleanup` — LocalDiskOutputTests.cs | PASS, **real I/O + deterministic cancellation seam**, source/final ownership |
| Short/extra source stream | `ShortOrExtraFinishedBytesAreProtocolFailuresAndNotPublished` — LocalDiskOutputTests.cs | PASS, **real mismatched-length files**; no completed output |
| Mid-copy disk-full/access-denied/locked | `InjectedMidCopyFaultsAreTypedAndLeaveNoCompletedOrForeignFile`, `NativeFaultClassificationUsesTypeAndHResultRatherThanMisleadingExceptionMessage` — LocalDiskOutputTests.cs | PASS, **injected** typed issue + raw IOException HResult 0x80070070/0x80070020 / UnauthorizedAccessException; no physical disk filling |
| Reserved/control/invalid chars, trailing dot/space/empty extension, Cyrillic, earlier extension/index, custom vs automatic | `InvalidWindowsNamesAreExplicitRefusalsWithoutSilentRepair`, `LongCustomNameIsGatedAndAutomaticAndCustomNamesStayDistinct` — LocalDiskOutputTests.cs | PASS, Windows adapter policy and valid real files; no silent repair |
| Complete path gate even component fits | `FullTargetPathLimitIsAnExplicitGateEvenWhenTheComponentFitsWindows` — LocalDiskOutputTests.cs | PASS, 241-character path refused; arbitrary long-path support not claimed |
| Missing/disposed/lost destination, UNC/unconfirmed synced gate; unsupported lease | `MissingDisposedLostOrUntrustedDestinationIsRefused`, `UnsupportedForeignArtifactIsRefusedRatherThanCastOrReopened` — LocalDiskOutputTests.cs | PASS, actual local directory loss/close + explicit path/capability refusals; not UNC delivery |
| Real adapter cleanup failure preserves receipt and one retained reservation | `RealPublisherCleanupFailureRetainsOneReservationUntilRecoveryAndPreservesPublishedFile` — LocalDiskOutputTests.Ownership.cs | PASS, real publication + **injected cleanup seam**, recovery no publish |
| Actual Windows staging deletion denied | `RealReadonlyStagingDeletionFailureIsRecoverableWithoutDeletingFinalOrSource` — LocalDiskOutputTests.Ownership.cs | PASS, **real read-only attribute / native deletion failure**; explicit correction+recovery |
| Foreign file at owned staging name not deleted | `ForeignReplacementAtStagingNameIsNeverDeletedByCleanup` — LocalDiskOutputTests.Ownership.cs | PASS, real FileID mismatch; fixture alone removes its foreign file; hostile directory security outside contract |
| Source descriptor replacement after borrowed open handle | `CompletedArtifactHandleReadsOriginalBytesAfterDescriptorPathIsReplaced` — LocalDiskOutputTests.Ownership.cs | PASS, **real open-handle stability**; path replacement cannot change published bytes |
| Registration close prevents new acquire, holds current publication | `ConcurrentRegistrationCloseWaitsForTheActivePublicationAndDeniesNewAcquisition` — LocalDiskOutputTests.Ownership.cs | PASS, barrier controlled real adapter lifetime |
| Registration/lease/artifact/probe/staging caps | `ExplicitBudgetsRejectGrowthAndRemainReusableAfterRelease`, `StagingByteBudgetBoundsConcurrentReservations` — LocalDiskOutputTests.Ownership.cs | PASS, reduced limits within fixed maxima; clean reuse |
| Four independent publishers same target base, each own bytes and unique receipt | `IndependentWritersRaceWithoutOverwritingEachOthersFinishedBytes` — LocalDiskOutputTests.Ownership.cs | PASS, **real 4-writer NTFS race**, deterministic first-candidate barrier and fresh guards |
| Lost acknowledgement, moved vs unmoved, explicit identity+SHA256 reconciliation, no replay | `ExplicitLocalReconciliationUsesPinnedIdentityAndHashAndNeverReplaysAnUnknownAttempt` — LocalDiskOutputTests.Ownership.cs | PASS, **injected local commit ambiguity + real I/O/identity/hash**; no UNC/crash claim |
| Junction candidate occupied, target untouched; reparse root rejected | `ExistingJunctionCandidateIsOccupiedAndItsDestinationIsUntouched` — LocalDiskOutputTests.Ownership.cs | PASS, **actual Windows junction**, owned finite PowerShell creation; no global SKIP |
| Actual read handle closed failure | `ARealReadHandleFailureCannotMasqueradeAsSuccessfulPublication` — LocalDiskOutputTests.Ownership.cs | PASS, **real stream failure**, Failed/no final |
| Ten cancel/cleanup-failure/recovery cycles, no accumulated resources | `RepeatedCancellationAndCleanupFailuresDoNotAccumulatePublisherResources` — LocalDiskOutputTests.Ownership.cs | PASS, actual adapter + deterministic seams; one retained lease/4096 bytes, zero between cycles |
| Publisher Dispose refuses active unresolved leases and remains recoverable | `PublisherDisposeRefusesUnresolvedLeasesAndRemainsAvailableForTheirCleanup` — LocalDiskOutputTests.Ownership.cs | PASS, no forgotten owners/abandoned jobs |
| Off caller context metadata/copy; 2 owned pumps / max8 admitted jobs | `MetadataAndPublicationNeverRunOnTheSubmittingSynchronizationContext`, `TwoOwnedPumpsAndEightAdmittedJobsRejectAnUnboundedMetadataQueue` — LocalDiskOutputTests.Ownership.cs | PASS, forbidden caller SynchronizationContext + barriers; ninth job CapacityExceeded |
| 32/512 MiB/1 GiB reopened hash, memory/process metrics, cancel512MiB, race2×32MiB | Both methods — OutputPerformanceTests.cs | PASS, **real NTFS**; measured limits in performance.md |

Каждый TCS/barrier wait имеет deadline; failure finally отменяет и await собственные
jobs. Cleanup разрешён только для private temporary root, junction удаляется прежде
его target. Tests не оставляют записи после timeout и не записывают fixture в Git.

## BLOCKED / вне локального slice

| Gate | Причина / необходимая следующая проверка |
| --- | --- |
| Production B12/B13 finished-byte hold | Read-only inspection не обнаружила публичного borrow-reader API; path/VerifyAsync не pin. А открывает seam существующего owner и проверяет lease/cleanup. См. integration-guide.md; здесь private owners не менялись. |
| Real archive audit/rights/stamp and TIFF/PDF page fidelity | Здесь synthetic facts/finished bytes, не SQL/renderer. А сохраняет legacy server-visible LogDownload-before-mark/output и пять targets, проверяет реальные selected/options/marks после reopen на выделенном fixture stand. |
| UI/startup composition, native output GUI | Запрещены slice; tests не исполняли GUI и не доказывают responsiveness полного приложения. После wiring А запускает supervised сценарии по общим правилам. |
| UNC/SMB/cloud/removable, remote ambiguity, arbitrary long paths | Explicit unsupported platform gates. Для новой поддержки нужны contract/owner/native supervision и выделенный simulator; текущая local lost-ack injection не UNC PASS. |
| Hostile directory/ancestor substitution / process crash / power-loss durability | Trusted owner контролирует namespace; path-based local adapter не security boundary. Reconciliation evidence process-local. Отдельная задача pinning/durable evidence перед таким обещанием. |
| Real disk-full/ACL-denied mid-copy/locked destination write | Не заполнен диск и не изменены ACL VM. Injected HRESULT/type faults проверены; actual read-only cleanup и locked occupied target перечислены отдельно. Reproducer injection — quick suite, методы выше. |

Это именованные integration gates, не невыполненные обязательные local cases и не
global SKIP. Реальных production contracts/внешних сред не выдумываем. DIV candidates
переданы отдельно; единственный shared DIV А обновляет до production wiring.

## B14.03-C1 correction evidence — 06.10.2026

Review B-R1/B-R2 checked completion95464ff; assignment
`6959801e1741afd998ae7d5ef98c1eaa3c6b547c`, actual starting
`8df57bbebd7dcbc64e0f3409b7a03975e9daea13`. Таблицы выше — original B14.03
run, не повторённые performance measurements. Correction-only результаты ниже.
Все новые методы из
[LifetimeTimeoutCorrectionTests.cs](../../../tests/DocView.Tests/DocumentOutput/LifetimeTimeoutCorrectionTests.cs).

| Case | Named regression | Actual evidence |
| --- | --- | --- |
| B-R1 repeated invalid limits/zero/negative/infinite/>2min test deadline | `RepeatedRejectedConstructionCreatesNoOwnedPumpsAndValidDisposeDrainsBoth` (5 cases ×16 constructor refusals) | PASS, direct observer: 0 Created/Started/Drained до valid construction; valid instance ровно tasks0/1 Created+Started, после awaited Dispose оба Drained, idempotent Dispose не добавляет events |
| Throwing opt-in observer | `ThrowingTechnicalObserverCannotRefuseConstructionOrOrphanAPump` | PASS, callbacks фиксируют all6 events и бросают; constructor/Dispose остаются успешными, pumps drained |
| B-R2 production **default2min**, batch deadline5min, caller live | `DefaultInternalJobDeadlineReleasesFirstItemAndPublishesSecondWhileWholeBatchIsLive` | PASS, elapsed120,011.126ms; first Failed/TimedOut, cleanupReleased/no first final/source unchanged, second Published full reopened SHA256, workflowIssueNone, ownerReady, holdsReleased2/all transient counters0 |
| Same production linked CTS path, explicit short deadline1s | `ShortTestInternalJobDeadlineUsesTheSamePathAndPermitsTheSecondItem` | PASS, elapsed1,019.009ms, identical first/second effects; не fake timeout/другой executor |
| Caller cancel / owner close / internal timeout after confirmed rename | `OuterCancellationAndConfirmedRenameKeepTheirOwnOutcomeDespiteTheJobDeadline` (3 cases) | PASS, caller/close → Cancelled/no final, close → Closed; late job timeout → Published correct hash, caller live; cleanupReleased/counters0 |
| Neither token cancelled but hook throws unrelated OCE | `UnrelatedCancellationExceptionStillFailsStopsAsAProtocolViolation` | PASS actual adapter, existing Application validation remains Failed/ProtocolViolation + second NotAttempted; source cleanup/no final |
| Old cleanup/quarantine/caps/races/unknown/late receipts | Original132 cases, same quick filter | PASS, existing cases не ослаблены/не удалены; no global SKIP |

Controlled red reproduction после создания regressions: временно вернули
**два reviewed control-flow defects** в своих файлах, сохранив новый narrow
observer seam: executor acquisition before validation и unconditional Cancelled
в core OCE catch. Targeted 5 constructor cases + short deadline case:
6 executed, **6 expected FAIL**, 0 PASS/SKIP, native test exit1. Это явная mutation
reproduction, **не** утверждение запуска неизменённого исторического binary95464ff.
Ошибки construction выявлены по actual Task.Run Created callbacks, не GC/heap.
Mutant testhost завершился; writer jobs там нет. Source восстановлен в finally,
затем заново format/verify/build и green suites. Mutations не коммитились.

Final commands (из checkout; no SQL/GUI/restore/schema/column hooks):

```powershell
dotnet build src/DocView.Domain/DocView.Domain.csproj -c Release --no-restore -v:q
dotnet build src/DocView.Application/DocView.Application.csproj -c Release --no-restore -v:q
dotnet build src/DocView.Infrastructure/DocView.Infrastructure.csproj -c Release --no-restore -v:q
dotnet build 'Архив документов.sln' -c Release --no-restore -m:1 -v:q
dotnet test tests/DocView.Tests/DocView.Tests.csproj -c Release --no-build --no-restore --filter 'FullyQualifiedName~DocView.Tests.DocumentOutput&Category!=Performance' -v:q --logger 'console;verbosity=detailed' -- RunConfiguration.TestSessionTimeout=240000 RunConfiguration.TreatNoTestsAsError=true
dotnet test tests/DocView.Tests/DocView.Tests.csproj -c Release --no-build --no-restore --filter 'FullyQualifiedName~ArchitectureTests|FullyQualifiedName~MvvmTests|FullyQualifiedName~DocumentEditingStateTests|FullyQualifiedName~DocumentEditingSessionTests|FullyQualifiedName~EditorDisplayGeometryTests' -v:q -- RunConfiguration.TestSessionTimeout=90000 RunConfiguration.TreatNoTestsAsError=true
git diff --check
```

- Focused format+verify: четыре changed Infrastructure .cs и новый test .cs PASS.
- Все четыре builds: PASS, каждый 0 warnings/errors, exit0.
- Final quick suite: **144 discovered/executed/PASS, 0 FAIL/SKIP, exit0**, total
  2.3370min включая runner startup и реальный default2min timeout (132 original+12 new).
- Existing requested combined filter: **63 discovered/executed/PASS, 0 FAIL/SKIP, exit0**.
- Default test: independent VSTest session ceiling4min; inner supervisor3min,
  first-hook wait10s, failure-finally cancels and awaits actual batch up to30s.
  Other targeted waits10/20/30s finite, all transferred leases owned until cleanup.
- [VSTest TestSessionTimeout](https://learn.microsoft.com/en-us/visualstudio/test/configure-unit-tests-by-using-a-dot-runsettings-file)
  ограничивает внешнюю test session; TreatNoTestsAsError исключает false zero-test PASS.
  Использован штатный runner supervisor, без отдельного process-killing wrapper.
- Performance category не повторялась: copy loop/buffers/hash алгоритм не менялись;
  прежние 32/512MiB/1GiB measurements остаются historical, не fresh C1 PASS.
- Production pin/audit/fidelity/GUI/UNC/crash/hostile directory/SQL gates сохранены.
  Source-only review coordinator не подменяется independent runtime execution:
  эти Windows/.NET results исполнены Agent B на VM, await repeat source review.
