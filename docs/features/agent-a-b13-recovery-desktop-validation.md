# B13-RD — desktop recovery validation

06.10.2026; implementation/test SHA `c7e02aa49e796991f52f70043aeda004d243460a`.
[Assignment](agent-a-b13-recovery-desktop-assignment.md),
[coordinator task](../tasks/agent-a-b13-recovery-desktop.md).
All execution below is local Windows VM evidence, not independent coordinator
acceptance or native/production parity. No new dependencies or native contracts.

## Executed portable and actual-worker cases

The runtime/architecture profile ran `DocumentSave*`, `ArchitectureTests`, `MvvmTests`:
**59 PASS / 0 FAIL / 0 SKIP**, 2m05s, exit 0.
The final new portable suite comprises 27 cases in `DocumentSaveRecoveryDesktopTests`, six
actual-worker cases in `DocumentSaveStandRuntimeTests` (three new), and existing
ownership/dispatch/architecture/MVVM regressions. Save opt-in was explicit:
`DOCVIEW_TEST_SAVE_STAND=1`. Source and closed worker paths are fixed synthetic
stand fixtures; no production credentials/content or schema checks.

| Contract | Named case / executed observation |
| --- | --- |
| Unknown retained across cancel/reopen | `RootRetainsUnknownHandleAcrossCancelAndReopenAndNeverStartsAnotherSaveForRecovery`: same actual handle; no recovery SaveLocal dispatch |
| Foreign operation/backend/identities | `RootRejectsForeignRecoveryWithoutReplacingOriginal` and `InvalidRecoveryProvenanceRetainsTrustedUnknownAndDisablesContinuation` theory cases reject mismatches |
| Missing journal/content | Invalid-recovery cases plus `MissingJournalAfterPartialCheckClearsApprovalWithoutRelabellingKnownContent`: trusted observation retained, review cleared, continuation disabled |
| Readonly vs effects | `ReadonlyRecoveryThenCancelledFreshPromptCannotDispatchContentOrCompletion`: zero admission/preparation/stage/dispatch/finalization/follow-up calls; no continuation effects |
| Fresh approval and duplicate click | `FreshApprovedAttemptIsSingleFlightAndTerminalResultPreventsReplay`: new review/AttemptId, one prompt/effect; terminal retry disabled |
| Current warning coverage | `ApprovedFreshReviewCarriesCurrentCountryWarnings`: exact fresh country confirmation carried into approval |
| Stale/revoked current facts | `StaleOrRevokedReviewCannotApplyGroupsAndRequiresNewReview`: no group effects; review invalidated |
| Close during read/prompt/effects | `CancelledActiveReadDrainsWithoutDiscardingOriginalHandle`, `PromptCloseCancelsAndDrainsBeforeClosedAndCoordinatorRemainsBorrowed`, `ClosingDuringSubmittedCompletionRetainsLateActualCompleteObservation`: finite drain, Closed, borrowed coordinator retained; late complete fact preserved |
| Retry and observer failures | `RootCloseCancelsAndJoinsActiveRecoveryThenFailedDisposalAllowsRetry`, `FaultyPresentationSubscribersCannotOrphanBusyStateOrOwnedClose`: subscription release, retryable explicit close, no orphan admission |
| Monotonic identity/group facts | `LateObservedIdentitiesCannotRetargetAndConfirmedPrefixCannotRegress`: newly observed IDs cannot retarget; confirmed prefix retained |
| Native unavailable | `NativeCapabilityRemainsReadonlyAndDoesNotCallOptionalPorts`: recovery available, continuation disabled, zero effects/follow-ups |
| Actual lost dispatch response/restart | `DesktopLostResponseReopensExactOperationAndRequiresNewApprovalWithoutRepublishing`: actual worker/canonical catalog publication, same scope/operation, readonly check, explicit completion |
| Actual confirmed prefix/restart | `DesktopPartialPersonsPrefixSurvivesRestartCancelStaleAndRevokedCompletion`: persons already confirmed before injected response fault; never repeated |

The three new actual-worker cases retain private evidence, close/reopen the existing
runtime with identical options, then use the concrete completion VM. All assert
source SHA256 unchanged, original operation/document/image IDs unchanged, exactly
**one canonical publication, one persons group and one fax group publication**.
They cancel confirmation, cancel at the existing CompletionAttemptRecorded seam,
reject an old review after its actual private revision advances, revoke current
actor facts via ConfigureDirectory, and require a new fresh approved review.
The additional `DesktopConfirmedLinksPrefixIsNotReplayedWhenOnlyFaxRemains` case seeds a separate authorized link target before the original operation, then asserts exactly one original links publication and skips that confirmed group after restart. Fixture target publication is a separate operation, not a recovery dispatch.
Confirmed prefix remains unchanged through each failure; terminal recheck never
replays completion. Simulator receipts never checkpoint native source editing.
Faults/cancellation are explicitly injected stand events, not real server outages.
Portable ports simulate late server response/read cancellation; these are not
claims of equivalent production failure injection or native provider behavior.

Final portable/ownership/dispatch/architecture/MVVM run after the no-effects caption correction: **55 PASS / 0 FAIL / 0 SKIP**, 973ms, exit 0, `desktop-portable-proof-final.trx`. The six runtime cases passed in the preceding 59-case profile; the final unfiltered run exercises both groups together.

## Supervised GUI

`tools/Test-DocViewSaveRecovery.ps1` uses the existing independent supervisor,
owned PID/start ticks, finite step/scenario deadlines, actual HWND Closed and
tracked decoder exit. Source SHA256 is checked before/after. Unexpected windows,
foreground failure or forced cleanup cannot become PASS. Artifacts remain under
`%TEMP%/docview-b13-rd/`, not Git.

| Run directory | Semantic result |
| --- | --- |
| `gui-local-current-proof` | Unknown at save view/root → same-scope runtime reopen → readonly Check → current remaining groups → Cancel / Escape / title close, each without completion → fresh explicit approve → actual complete with same IDs → terminal readonly recheck → root/decoder exit 0 |
| `gui-recovery-close-current-proof` | Close recovery during actual open approval prompt; both HWNDs drain. Reopen exact operation and Check shows remaining groups unchanged; root remains usable and exits 0 |
| `gui-root-close-current-proof` | Close root during actual open approval prompt; prompt/recovery/root commands drain; process/decoder exit 0 |
| `gui-unc-current-proof` | Same readonly/explicit completion route using real marked UNC archive; unchanged identities/source hash; normal process/decoder exit 0 |

All four completed successfully; no forced cleanup. Local final screenshots
`04-partial.png` and `05-confirmation.png` were visually inspected: compact C#
layout, bounded virtualized group list, short captions, Cancel default and
separate Complete action. Recovery has no legacy counterpart to clone; this is
the already assigned DIV-132 client UX. GUI close-during-read is covered at the
portable cancellation seam; supervised real-window cancellation was during the
open prompt, not claimed as a slowed real provider read.

Final identical-code unfiltered run: **1786 executed / 1786 PASS / 0 FAIL / 0 SKIP**, native exit **0**, supervisor **NormalExit**, **292.20s**. No filter/exclusion/fixture reset or schema hook. TRX `desktop-unfiltered-confirmed-current-proof.trx`; receipt `desktop-unfiltered-confirmed-current-proof-supervisor.json`, stdout/stderr beside it in TEMP. All original SQL cases and six actual-worker cases executed.

All final GUI directories in the table completed on `c7e02aa`, Success=true,
NativeExitCode=0, no forced cleanup. The confirmation's actual missing person ID
was asserted through UI Automation in every run. Full regression diagnostic:
`desktop-unfiltered-current-proof.trx` executed 1786, passed 1785, failed 1,
skipped 0, native exit 1, 338.64s. Existing out-of-scope
`SourceLookupLifetimeTests.SupersedingEmployeeInputCannotApplyAnEarlierEnterEvenWhenProviderIgnoresCancellation`
timed out at line 102 (`Task.WhenAll(...).WaitAsync(3s)`). That untouched class
then passed isolated: 5 PASS / 0 FAIL / 0 SKIP, 118ms, exit 0,
`lookup-diagnostic.trx`. Scheduling/load sensitivity is an inference, not a proven
root cause or a fixed defect. The final identical-code unfiltered rerun is run
without concurrent GUI and without filters, exclusions, changed thresholds or
fixture reset; it passed 1786/1786 as recorded above. The failed diagnostic is retained, not relabelled green.

Missing journal / cancelled check never turn a retained complete receipt into a new success: `MissingJournalDoesNotMakeRetainedCompleteReceiptACurrentSuccessfulCheck` and `RootKeepsHistoricalCompleteHandleWithoutClaimingFailedOrCancelledCheckSucceeded` cover HasCurrentResult and null-new-observation propagation. `RootDoesNotLabelProvenNoEffectRejectionAsPartialSave` covers NotStarted/Rejected. A previous result remains available; current observation and history are distinguished explicitly.

## Commands / scope

- Focused `dotnet format` and `--verify-no-changes` on changed C# only: PASS.
- `dotnet build "Архив документов.sln" -c Release --no-restore -v:q`: PASS,
  0 warnings / 0 errors, final build 7.89s. No schema/column check invoked.
- Profile filter: `FullyQualifiedName~DocumentSave|FullyQualifiedName~ArchitectureTests|FullyQualifiedName~MvvmTests`;
  `--no-build`, Release, TRX `desktop-profile-current-proof.trx` in TEMP.
- Full run: no filter/exclusion; `DOCVIEW_TEST_SQL=1`, `DOCVIEW_TEST_SAVE_STAND=1`,
  `--no-build`, `--blame-hang-timeout 120s`, mini hang dump, TRX in TEMP.
  Independent supervisor deadline 15 minutes, own PID/start ticks, captured native
  exit code/stdout/stderr. A forced kill is failure, never green evidence.
- Seven Agent B roots: zero diff. Coordinator files, Application/Domain save,
  Infrastructure/DocumentSave, persistence/DataAccess, packages/projects, native
  composition, schema/seed/contracts: unchanged.

Initial test diagnostics were corrected before acceptance: a country-warning
change is irrelevant after persons are already confirmed; stale-review coverage
now uses a real cancelled-attempt revision change. One portable assertion used
ImmutableArray identity equality despite identical warning elements; corrected
to explicit sequence equality, retaining the complete warning assertion. The
failed diagnostic runs are not counted as accepted profile evidence.

Whole B13 remains InProgress. Existing/subset/remainder/copy/printed/deletion
desktop, native master/file CAS/merge/deletion, native optional follow-ups,
large-save performance, SQL Server 2008 R2 and production parity remain gates.
Runtime reopening is same-process; fresh-process recovery without an originating
trusted handle remains unavailable. No new private journal browser/store is added.
