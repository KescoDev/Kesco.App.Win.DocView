# B13-FBR — validation

Task: `docs/tasks/agent-a-b13-finished-artifact-borrow.md`.
Assignment `26d74b1e440414bc6710fd8ebe30379d7c08c4cc`, starting
`ec390f7c72b7e1a52ce5b85a32d319a623837c97`.
Final code/test SHA: `8b4589cae62bf8b0de27d791307d814c65baadb6`.
Contract: [pre-code assignment](agent-a-b13-finished-artifact-borrow-assignment.md).

## Commands / provenance

Actual Windows VM, .NET10 Release, existing real `DocView.Imaging.Worker.exe`.
No new dependencies, project changes, B import, UI startup, SQL/audit workflow,
schema check/hook/reset or fixture baseline regeneration. Tests generate owned
TEMP PDF/TIFF; native provider/worker prepare and seal them. No production parity
claim, independent coordinator runtime rerun or non-Windows runtime claim.

Focused `dotnet format 'Архив документов.sln' --no-restore --include` and
`--verify-no-changes` for the four changed C# files: exit0.
Final `dotnet build 'Архив документов.sln' -c Release --no-restore -v:q`:
0 warnings/errors, 5.14s, exit0. An intermediate CS9107 warning was removed by
making the borrowed safe-handle alias explicit in a normal constructor; not suppressed.
Initial attempted build used nonexistent `DocView.slnx` (MSB1009); corrected to
the discovered real solution. No source build failure was hidden.

`dotnet test tests/DocView.Tests/DocView.Tests.csproj -c Release --no-build -v:q`
with `--filter`, `--blame-hang-timeout 120s --blame-hang-dump-type mini`, unique
TRX and results in `%TEMP%\docview-b13-fbr`:

| Run | Executed | PASS | FAIL | SKIP | Exit | Evidence |
| --- | ---: | ---: | ---: | ---: | ---: | --- |
| Initial new suite | 30 | 25 | 5 | 0 | 1 | `borrow-focused-first.trx` |
| Name/first assertion correction | 30 | 28 | 2 | 0 | 1 | `borrow-focused-corrected.trx` |
| New + existing editing/save/lifetime/architecture profile | 155 | 154 | 1 | 0 | 1 | `borrow-profile-final.trx` |
| Isolated untouched ownership class | 3 | 3 | 0 | 0 | 0 | `ownership-diagnostic.trx` |
| Automatic cleanup observation correction profile | 57 | 57 | 0 | 0 | 0 | `borrow-ownership-final.trx` |
| Final both-release reservation / ownership / architecture profile | 59 | 59 | 0 | 0 | 0 | `borrow-ownership-reservations-final.trx` |
| Unfiltered before final lifetime tightening, `5939fcf` | 1817 | 1817 | 0 | 0 | 0 | `borrow-unfiltered.trx`, supervisor NormalExit, 331.86s |
| Final unfiltered `8b4589c` | 1821 | 1821 | 0 | 0 | 0 | `borrow-unfiltered-final.trx`, supervisor NormalExit,351.78s |

Profile filters were literal `FullyQualifiedName~DocumentSave` plus
`EditingNativeWorkerTests`, `DocumentEditingHostTests`, `DocumentEditingSessionTests`,
`ArchitectureTests`, `MvvmTests`. Both existing opt-ins were enabled for that
profile and unfiltered runs: `DOCVIEW_TEST_SQL=1`, `DOCVIEW_TEST_SAVE_STAND=1`.
Final focused filter: `DocumentSaveArtifactBorrowTests`, `DocumentSaveOwnershipTests`,
`ArchitectureTests`, `MvvmTests`; all 35 final new cases were discovered/executed/PASS.
Existing native/editing/retain/save runtime coverage is also included in full runs.

Full runs have NO filter, exclusion, changed timeout/test expectation, fixture
reset, global rollback, reseed or SQL/schema write added by this slice. Native
supervisor owns PID/start ticks, drains stdout/stderr, reports actual process exit
and TRX counters, total deadline900s / per-test hang120s. Forced kill cannot PASS.
Supervisor/read logs/TRX/fixtures remain TEMP, not Git.

## Failures retained and corrected

1. Two actual PDF/TIFF tests exposed that .NET10 `FileStream.Name` retains an
   OpenHandle path. Fixed by a private FileStream subclass with fixed scalar Name.
   It does not claim a sandbox against trusted native consumers inspecting handles.
2. Two initial and two subsequent failures were test inspection of a derived
   FileStream.SafeFileHandle *after* disposal: its getter can flush/throw ODE.
   Tests now capture the actual SafeFileHandle before close and assert IsClosed.
3. Windows overwrite-move can reject with UnauthorizedAccessException rather than
   IOException. Test requires either actual refusal; no operation success is accepted.
4. Profile's sole unrelated failure: untouched
   `DocumentSaveOwnershipTests.CloseCancelsAndJoinsActiveCommandBeforeDisposingPlatformOwner`,
   TimeoutException at line33 (`close.WaitAsync(2s)`). Entire class subsequently
   3/3 PASS, 72ms; first unfiltered 1817/1817 on identical code passed. Scheduling/load
   sensitivity is an inference, not a demonstrated root cause or fixed defect.
   No source, assertion, timeout or collection parallelism change to that class.
5. Additional ownership audit (after first green full run) found that a completed
   automatic cancellation failure could be silently retried on first Dispose.
   Final code first surfaces that failure; only next explicit Dispose retries.
   Two injected stream/hold failure regressions cover already-faulted owned tasks.
6. The same audit tightened reservation lifetime through BOTH actual stream close
   and hold release. Two real-provider release-order cases prevent another active
   finished borrow during partial release and prevent old callbacks retiring a new
   reservation. This is the reason for the additional final full regression run.

## Case → named final test

All names below belong to `DocumentSaveArtifactBorrowTests` in the allowed new
test file. Actual prepared PDF/TIFF and Windows sharing tests use real workers;
failure injection unit tests are explicitly indicated. Final focused result: 35/35.

| Case | Test (theory cases) | Evidence / actual assertion |
| --- | --- | --- |
| Exact sealed PDF and TIFF | `ActualPreparedOutputTransfersExactAsyncReadOnlyHandleAndStreamedHash` (2) | IsAsync/read-only/seekable, position0, actual Length, streamed SHA256 = receipt; Name has no private path/token |
| Token/format/pages/bytes/hash mismatch | `ExactDescriptorMismatchRefusesBeforeOpenAndDoesNotPoisonLaterAcquire` (5) | Zero open checkpoints, later real borrow/close works |
| Foreign/released/closed owner | `ForeignProviderReleasedLeaseAndClosedProviderCannotAcquire` | Refusal; real source cleaned, original import preserved |
| Before gate/entered/physical open cancellation | `CancelledPrivateAcquisitionDrainsAnyOpenedHandleAndReader` (3) | Real pool/gate/open checkpoints; later acquire works, all resources drained |
| Already-cancelled caller | `AlreadyCancelledCallerRefusesWithoutReaderAdmission` | Zero checkpoints, later valid acquire |
| Waiting on actual existing reader | `CancellationWhileWaitingForActualExistingReaderReleasesOnlyItsReservation` | Reader not entered; waiter cancelled; old reader still controls gate |
| Concurrent and stale callback ABA | `ConcurrentAcquiresHaveOneWinnerAndLaterAcquireDoesNotReuseAnOldHold` | Eight contenders, one active winner; repeated old releases cannot exit later hold |
| Constructor throw/null; release before transfer | `ConstructorFailureAndNullTransferLeaveOwnershipForExplicitObservedCleanup` | No transfer, safe fixed error, actual handle closed once; later transfer unavailable |
| Ready vs transferred cancellation | `ReadyBorrowCancellationOwnsCleanupButTransferredBorrowKeepsConsumerHandle` | Ready drained; transferred stream remains readable and second borrow refused |
| Reentrant cancel during constructor | `SynchronousConstructorCancellationCannotTriggerPreTransferCleanupBehindSuccessfulConsumer` | Successful short atomic constructor wins; no cleanup behind consumer |
| Failed/in-progress factory captures release | `FailedOrInProgressConstructorCannotUseCapturedConsumerReleaseCallback` | No early hold release before successful commit |
| Independent stream/hold release order | `StreamCloseAndHoldReleaseAreIndependentAndBlockNewBorrowUntilBothAreReleased` (2) | Real provider busy until both facts; duplicate old callbacks cannot release new reservation |
| Lease/provider close after transfer | `LeaseOrProviderCloseAfterTransferWaitsForHoldAndPreservesBytes` (2) | Shared actual close task waits, source readable/exact; consumer release permits cleanup; original unchanged |
| Lease/provider close before transfer | `LeaseOrProviderCloseBeforeTransferCancelsAndDrainsReadyBorrow` (2) | Owned Ready cleanup completes and removes source, transfer rejected |
| Windows mutation attempts | `WindowsWriteRenameReplaceAndDeleteAreRefusedAndBorrowedBytesRemainExact` | Real write/rename/replace/delete refused, continuous guard/open handle preserves receipt hash |
| Consumer read/copy failure | `ConsumerCopyFailureStillClosesHandleAndReleasesHoldWithoutDeletingSource` | Injected destination failure, real handle closes/hold releases, source intact, next borrow works |
| Independent close/hold failures | `PreTransferReleaseFailuresAttemptBothStepsAndRetryOnlyFailedStep` (2) | Injected FailOnceFileStream or hold; BOTH attempted; retry only failed step, source file not deleted |
| Transferred hold cancel/fail/retry | `TransferredHoldCancellationAndFailureRemainRetryableWithoutClosingHandle` | Injected hold failure, fixed safe exception, eight duplicate releases call successful hold once; stream independently owned |
| Automatic error observation before retry | `AutomaticCancellationCleanupFailureIsObservedBeforeExplicitRetry` (2) | Injected stream/hold failures; first Dispose observes prior task's failure, next retries only failed step |
| Existing durable retain coexists | `RetainWaitsForBorrowThenKeepsOriginalDurableCopyAfterProviderCleanup` | Actual original Copy/Read/Delete worker protocol; retained SHA verifies after provider cleanup, no retain protocol change |
| Close versus queued retain | `CloseCancelsQueuedRetainButDoesNotDeleteActiveConsumerSource` | Waiting retain cancelled, original source readable until consumer release, no durable copy fabricated |
| Bounded large read | `LargeActualNativeOutputIsHashedInBoundedReadRequestsWithoutWholeFileBuffering` | Generated two 2048² RGB noise pages; real output8..64MiB; one32KiB buffer, >256 actual reads, receipt SHA equality |
| No public path/byte/handle metadata API | `BorrowSurfaceIsInternalAndMetadataExposesNoPathOrHandleProperty` | Internal seam only; Length scalar survives release, no public provider acquire method |

White-box fixture reflection is limited to controlling the *existing* ArtifactLease
reader gate and observing the borrow's already-faulted cleanup task deterministically.
No reflection or path reopen is needed/supplied by the future production bridge.
Open cancellation is at actual post-open/pre-transfer checkpoint; no claim of forcibly
interrupting an in-flight kernel syscall. Windows file identity is preserved by the
continuous guard + no write/delete sharing and verified bytes, not a new NTFS-ID API.

Large source fixture uses6KiB row buffer; incremental digest uses32KiB reusable
buffer/counted requests. No ReadAllBytes, byte-array return, full-buffer copy or
new cache. These assertions establish this borrow/read path's bounds, not total
imaging-worker RSS or a production100MiB throughput/latency benchmark.

## Structural / unavailable validation

`git diff --check`: PASS. `Test-DocViewMigrationPlan.ps1`: PASS, 21 areas/assignments,
42 scenarios,80 commands,11 contexts,23 StandVerified,0 ParityVerified. B13 remains
InProgress; migration ledger unchanged. Legacy baseline and Data/Document gitlinks
verified at task pins. Changed files all within seven-file whitelist; seven B roots,
coordinator files, original owner/store/runtime/UI, Application/Domain, Imaging,
DataAccess/Persistence, schema, projects/packages/gitlinks have zero change.

GUI/layout: NOT APPLICABLE to this non-UI, explicitly unwired primitive; no windows
or automation changed and no new GUI run claimed. Non-Windows sharing/runtime,
real production integrations/SQL2008R2 and B consumer constructor execution are
untested here. B contracts were read at pinned GitHub commits; B code not imported.
Fresh release facts, archive audit/mark, shared DIV/composition and separate B
activation remain gates. Source must be owned/trusted private namespace; hostile
ancestor replacement and hard kernel syscall interruption are not new guarantees.
