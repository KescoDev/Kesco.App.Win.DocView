# Agent A — B13-FBR handoff

Task: [agent-a-b13-finished-artifact-borrow](../tasks/agent-a-b13-finished-artifact-borrow.md).
Assignment SHA: `26d74b1e440414bc6710fd8ebe30379d7c08c4cc`.
Starting HEAD: `ec390f7c72b7e1a52ce5b85a32d319a623837c97`.
Branch: `audit/codex-agent-a-remediation`, no other branch imported/published.
Code/validation HEAD: `8b4589cae62bf8b0de27d791307d814c65baadb6`.
Status: **B13-FBR complete within its assigned whitelist; awaiting coordinator review.**

## Delivered contract

Existing A-owned sealed artifact owner now exposes an **internal** one-shot
already-open finished read handle, exact positive length and independent owner
hold release. This closes only the technical reader/hold prerequisite; does not
activate B14 or establish production output parity. No public path/byte API,
new store/ledger, renderer, source mutation or DB permission/admission is introduced.

Exact signatures (all new types/acquire/transfer are internal):

```csharp
Task<FinishedDocumentSaveArtifactBorrow> ProcessEditingArtifactProvider
    .BorrowFinishedSaveArtifactAsync(DocumentSaveArtifact artifact,
        CancellationToken token, Action<FinishedArtifactBorrowStage>? observer = null);

long FinishedDocumentSaveArtifactBorrow.Length { get; }
T FinishedDocumentSaveArtifactBorrow.Transfer<T>(
    Func<FileStream, long, Func<CancellationToken, ValueTask>, T> construct)
    where T : class;
ValueTask FinishedDocumentSaveArtifactBorrow.DisposeAsync();
```

Observer is short nonblocking opt-in test-only scalar checkpoint, default null.
It does not replace open/gate/worker, receive source paths or publish a public
composition hook. Transfer constructor must be short synchronous no-I/O/no-await;
null/throw transfers nothing, source wrapper remains owned until observed Dispose.
The supplied hold callback refuses invocation before a successful constructor commit.

No reference to Agent B contracts exists in new production code. After a separate
activation, an Infrastructure bridge can directly use Transfer's `(handle, length,
releaseHold)` to construct B's existing `BorrowLocal`/`BorrowArchive`, without
reflection/path reopen/private coordinator access. Archive audit/admission is NOT
manufactured by this primitive. Successful transfer moves handle close to consumer;
Dispose of the original wrapper becomes no-op.

## Source mapping / fixed prerequisites

- `ProcessEditingArtifactProvider.Output.cs` (unchanged): native writer receipt,
  continuous guarded sealed output, actual pages/length/hash/registered target.
- `.Save.cs`: only exact validation predicate extracted to `.Borrow.cs` and reused.
  Original durable Copy worker/request, reader protocol, timeout2min, tokens and
  finally ExitReader are unchanged; no second weaker admission predicate.
- `ProcessEditingArtifactProvider.cs` private ArtifactLease (unchanged): existing
  EnterReader/ExitReader, ReaderLifetime, HasReadGuard, StopReaders/observed cleanup.
- `DocumentSaveArtifact` (unchanged): exact current token/format/pages/bytes/SHA256.
- Read-only B sources: accepted `25dc81831cf1a670d4563da38574d349ee3b102a`,
  `DiskOutputPorts.cs`/`FinishedDiskOutputArtifact.cs`; integration guide at
  current B coordination `a3ab6145f55707af61c564f5ec096527e3ee6609`, fetched via
  authenticated GitHub contents API without fetching/importing the B branch.
  B constructor accepts exactly an already-open async read-only seekable FileStream,
  length, independent `Func<CancellationToken,ValueTask>` hold release; neither
  external path nor whole-file buffer is needed.
- Legacy baseline verified `cda8bc4eb27e7c72189ed40781b1d10cbebf1537`, Data gitlink
  `e04c55a34e04b207020138eadbacd9336fee0159`, Document gitlink
  `cde65781b44a50b6abeef150baec2e23688e6cbd`. No server-visible read/write pattern,
  column, LogDownload/audit/mark/native output follow-up altered or enabled.

## Lifetime / transfer / cleanup

resourcesSync protects exact admission and one reservation per lease token; never
filesystem I/O/await. Existing reader gate is acquired before private open.
Owner opens only its registered private target, FileAccess.Read/FileShare.Read,
Asynchronous|SequentialScan, buffer64KiB; actual length checked on observed pool
task, position0. Stream owns safe handle; its private subclass masks diagnostic
Name and observes actual closure. Continuous guard + no-write/delete sharing keeps
Windows source identity/bytes immutable; no new NTFS identity ledger/API.

| State | Handle | Reader / active reservation | Observation / next step |
| --- | --- | --- | --- |
| Acquire reserved / waiting | none until private open | existing gate wait / one token reserved | Caller+provider+lease+2min linked token; cancellation removes reservation without exiting another reader |
| Private open, not returned | acquire owns | actual reader held | Length/position checked; every refusal closes handle and exits its reader exactly once |
| Ready | borrow owns | borrow owns both | Caller/provider/lease cancel schedules its ONE stored cleanup task; Dispose observes it |
| Constructor executing | borrow until constructor successful return | unchanged | Atomic short constructor under state lock; failures/null do not transfer; early hold callback refused |
| Transferred | consumer owns | supplied release callback / reservation remains active | Wrapper Dispose/cancel never closes consumer handle; lease/provider close waits reader hold |
| Stream closed, hold not released | closed | reader still held, reservation active | Duplicate acquire refused; hold may be released independently |
| Hold released, stream not closed | consumer still owns | reader exited, reservation still active | Duplicate acquire refused; no direct source delete; close completes reservation |
| Both complete | closed | reader exited / reservation retired once | Old duplicate callbacks cannot remove a new reservation for same token |
| Pre-transfer cleanup failed, not offered to owner | failed step retained | successful independent step kept | First Dispose reports stored failure, no silent auto retry |
| Failure offered / explicit next Dispose | only failed step retried | already released hold not repeated | Same owner retry; no acquire/publish/delete/new store |

Stream close and hold release always attempted independently before reporting safe
cleanup failure. Hold release serialized/idempotent; failures remain retryable,
no raw exception/inner/path/hash escapes owner API. Automatic cancellation never
starts a retry loop or detaches an unowned task. No finalizer or periodic timer
introduced; the acquisition limit is a justified deadline. Managed hold semaphore
is retained with the callback to support late idempotent releases; no OS wait handle
is acquired. Provider/lease cleanup still belongs exclusively to the original owner.

Caller owns and awaits acquire, Dispose and the transferred consumer's release.
After transfer consumer must finish close/hold even on read/copy failure. A started
local kernel open is drained, not forcibly aborted; hard syscall interruption,
hostile private-workspace ancestor replacement and non-Windows file-sharing parity
are not claimed. Raw native handle introspection is not a privacy/security sandbox.

## Verification and honesty

Detailed commands, all initial failures, named case/test mapping and limitations:
[validation](../features/agent-a-b13-finished-artifact-borrow-validation.md).
Contract existed before code: [assignment](../features/agent-a-b13-finished-artifact-borrow-assignment.md).

- Final Release build: 0 warnings/errors,5.14s, exit0; focused format/verify PASS.
- Final focused ownership/architecture/MVVM profile: **59 executed /59 PASS /0 FAIL /
  0 SKIP**, exit0,23s; includes **35** new cases. Actual native PDF/TIFF, exact async
  read-only length/position/hash, independent lifetime/close order, retained original
  durable Copy/Read/Delete and Windows mutation refusals executed locally.
- Final full unfiltered at `8b4589c`: **1821 discovered /1821 executed /1821 PASS /
  0 FAIL /0 SKIP**, native exit0, supervisor **NormalExit**,351.78s. Both existing
  SQL and save-stand opt-ins; no filter/exclusion/reset/seed rewrite. Actual native
  supervisor receipt: `borrow-unfiltered-final-supervisor.json` in TEMP.
- Prior unfiltered `5939fcf`: **1817/1817 PASS**,0 FAIL/SKIP,exit0,NormalExit,331.86s.
  Additional final run required because later audit strengthened automatic-error
  observation and both-step reservation lifetime, with four additional cases.
- First new suite25/30, then28/30: retained name leak and invalid disposed-handle/
  Windows exception-type assertions corrected; no red result hidden.
- Earlier mixed profile154/155: untouched ownership close test timed out at its
  2s line33; isolated whole class3/3 PASS72ms and prior identical-code full green.
  Load/scheduling is inference, no proven root cause/fix; test/threshold unchanged.
- GUI/layout **not applicable** to explicitly unwired non-UI seam; no new GUI run
  or visual parity claimed. Prior B13-RD remains separately accepted, not rerun here.
- Common acquire logging: safe closed outcome, elapsed time, dependency exception
  type only; no path, fingerprint/token, descriptor, document content or raw exception.
- Large real native output tested with one32KiB digest buffer and counted requests,
  not ReadAllBytes. Not a full-worker RSS/production100MiB benchmark.
- Plan validator PASS:21 areas/assignments,42 scenarios,80 commands,11 contexts,
  23StandVerified/0ParityVerified. B13 stays InProgress, migration ledger unchanged.
- These are actual executor-run local checks. Coordinator has not independently
  rerun runtime evidence; external SQL2008R2/non-Windows/production B wiring untested.

## Exact seven changed files

1. `src/DocView.Infrastructure/ProcessEditingArtifactProvider/ProcessEditingArtifactProvider.Borrow.cs`
2. `src/DocView.Infrastructure/ProcessEditingArtifactProvider/ProcessEditingArtifactProvider.Save.cs`
3. `src/DocView.Infrastructure/DocumentSave/FinishedDocumentSaveArtifactBorrow.cs`
4. `tests/DocView.Tests/DocumentSaveArtifactBorrowTests.cs`
5. `docs/features/agent-a-b13-finished-artifact-borrow-assignment.md`
6. `docs/features/agent-a-b13-finished-artifact-borrow-validation.md`
7. `docs/audits/agent-a-b13-finished-artifact-borrow-handoff.md`

Commits: `5939fcf` initial implementation/31-case proof, `8b4589c` observed automatic
cleanup failures and reservation through both releases/35-case final proof, final
docs-only handoff commit. Full range from starting HEAD touches only this whitelist.
Seven Agent B roots and coordinator-owned AGENTS/START-HERE/tasks/state = ZERO.
Original owner/store/coordinator/runtime/UI, Application/Domain, Imaging/worker,
DataAccess/Persistence/schema, projects/packages/props/targets/gitlinks = ZERO.
No screenshots/TRX/raw logs/test scripts/TEMP fixtures committed. diff --check PASS.

## Remaining gates / publication

Fresh release facts, exact archive LogDownload/audit/mark admission, shared DIV /
composition ownership, native SQL2008R2/production parity, separate B activation
and final integration stay named gates. No whole B13 completion or B14 authority.
No next migration slice until coordinator review/new assignment in own branch.

After complete final evidence/docs: ordinary push ONLY
`HEAD:refs/heads/audit/codex-agent-a-remediation`, verify exact remote SHA, then
poll that GitHub branch every five minutes per user instruction. No force/main /
other agent/submodules/tags/deployment. Final docs commit SHA is supplied by push
receipt/branch HEAD; code/validation pin above remains self-contained.
