# MERGE-FIX-B-01 — correction handoff, Agent B

Status: corrections implemented and all mandatory correction gates PASS. Integration acceptance remains the coordinator's separate step.

| Gate | Fresh result | Source |
| --- | --- | --- |
| Demo | PASS | 3944a17 |
| DemoChildConsistency | PASS | 3944a17 |
| Native child shutdown, five cases | 5 PASS | 3944a17 |
| SqlChild | PASS | b0047a2 |
| ImageFullLocal | PASS | 15b8ef1 |
| ImageFullUnc | PASS | 15b8ef1 |
| ui-self-test / shell | 2 PASS | 15b8ef1 |
| archive-sql / archive-sql-notifications | 2 PASS | 15b8ef1 |
| NativeContent / EditorConflict / SaveRecovery | 3 PASS | 15b8ef1 |

Each listed native gate has a successful external whole-tree/retained-subset/pipe
receipt, zero launcher exit and no forced cleanup. Focused tests: 34 PASS, zero
skipped. Session regressions: 62 PASS. Process-supervisor regressions: 11 PASS.
Existing lease/native guard regressions: 17 and 15 PASS. The JSON receipt carries
the exact evidence paths and hashes; raw artifacts remain in TEMP.

## Source and scope

Coordinator baseline: `d56550a5382fff38f1bcd7c89706be1f33b63a0b`; its product baseline is `00a1dec5a33d4965c636c0ff0abdc625ad71341b`. Final runtime/tool source is `15b8ef172eeb9dec1ac5f11484a93a53b8f373af`. Product binaries were freshly built from `b0047a21507062842fedc2064578e329e7ee5841`; all `src` blobs are identical between those two commits. The receipt gives trees, file/blob hashes, build binary hashes and per-run source targets. The subsequent handoff commit contains documentation only.

The only product file changed is `DocumentWindow.cs`. No browser/B14 activation, schema/column checks, DDL, production access or DB client access-pattern changes. Full-size cache stays off. Original legacy-ui checkout and its untracked work were preserved; corrections are in the dedicated detached worktree. Publication targets only `codex/agent-b-merge-fixes`.

## R1: close completion and reentrancy

The original failed TEMP artifacts reported by A are unavailable under this Windows user's TEMP. A fresh baseline Demo passed, so that historical intermittent failure is not claimed as directly reproduced.

A deterministic native probe pre-drained the real surface/controller so every cleanup await completed synchronously. On the baseline, ordinary child Close then failed with `InvalidOperationException`, target method `VerifyNotClosing`, phase `Synchronous:close`. This proves a real synchronous reentrant WPF Close defect in the permitted lifecycle path. The fix queues final Close through Dispatcher after the initial Closing handler returns. Cleanup errors are observed and completion is published after actual Closed. Message-pane disposal participates in aggregated cleanup failures.

Five real-window probe cases pass: ordinary after navigation, owner close, fully synchronous cleanup, repeated close with pending action, and injected cleanup failure. Connected Demo, DemoChildConsistency and SqlChild also pass with actual native exits. The focused WorkspaceComposition/Preview/OwnedWindowLifetime suite passed 34 tests, zero skipped; no product code changed afterward. This does not claim a repeat of A's historical full 2220-test suite.

## R2: ownership and finite completion

Discovered processes now use retained `SYNCHRONIZE | PROCESS_QUERY_LIMITED_INFORMATION` handles (0x00101000), rather than Framework Process.Handle's broad access. A private non-breakaway Windows Job admits the launcher before it can spawn scenario tools. Job active count proves the whole tree, including processes that exit before enumeration; retained handles prove the observed subset separately. PID disappearance is not an exit proof. Live unreadable identity remains a refusal; typed errors record the API and access mask. A failed image query may be accepted only after the retained handle actually signals within a finite one-second wait.

The launcher deadline, shared ten-second cleanup budget and five-second redirected-pipe drain remain finite. Forced cleanup/nonzero exit cannot yield PASS. Failed membership snapshots get at most four attempts; no partial list is returned. This follows the [Windows Job process-list contract](https://learn.microsoft.com/en-us/windows/win32/api/winnt/ns-winnt-jobobject_basic_process_id_list). Direct exit-code reads use the already held handle after its signal; they do not reopen a PID or reinterpret nonzero as success.

The native supervisor regression now passes 11 cases (fast launch/100 fast children; parent exits before discovery plus second surviving child and inherited pipes; deadline cleanup not PASS; simulated AccessDenied on a real live owned process; foreign handle; zero/nonzero/live Framework exit checks; finite pipe drain; release refusal). AccessDenied is injected at the identity port, not obtained by changing process ACLs. The first local image retry reported only a Framework decoder failure while the external retained ledger recorded zero for all observed imaging workers; the original offending inner code was not captured, so its precise cause remains unproven. Subsequent local and UNC runs record both Framework and native decoder codes as zero and pass all final checks.

## Independent RDP sessions

The user's later direct instruction supersedes this assignment's earlier Global-mutex requirement. All nine related lease wrappers use `Local\DocView.AgentAB.StandLease`. Both process guards exclude known foreign SessionId before classification or CommandLine access. Unreadable current/unknown-session runners still refuse admission. The nested image occupancy guard now also filters by session. Regression: 62 PASS, including foreign empty CommandLine ignored, current empty refused, throwing foreign metadata getters, inventory failure, local wrappers and the nested image condition. These are isolated inventory regressions, not a claim of a simultaneous two-desktop end-to-end run.

RDP isolation does not isolate shared SQL documents or files. Mutating scenarios on the same document must still run serially. The completed GUI gates were serial within this session.

## Explicitly authorized stand repair

The user repaired NTFS/SMB rights. Both local and UNC paths passed marker read plus create/read/delete; the two permission-probe leftovers were removed. No agent ACL/share/OS changes were made.

The user then explicitly requested a new employee with SID `AIMACHINE\admin` and support for both accounts. This overrides the earlier no-fixture-setup boundary for that specific stand task. Added synthetic employee 4 (`docview.test.admin`) and its required synthetic person, retaining employee 1 (`docview.test.operator`, Nick). A separate bounded, transaction-locked initializer copies operator rights and folder membership into admin's own workspace, without copying or modifying document contents. Native triggers remain enabled and own audit/default fields.

Both SQL identities were independently queried (Nick via temporary SQL EXECUTE AS followed by REVERT): 138 visible documents, three folders, zero visible private documents 139/140. Admin has 125 root work entries. A repeat initializer verified without inserts. No SQL login/role/schema changes or reseed. Relevant UI guards accept both marked employee logins and resolve work IDs by the current SID. Historical tests hardcoding employee 1 are not claimed to support admin; the original three-employee seed deliberately refuses this expanded fixture.

## Evidence and limitations

The receipt lists all mandatory gates and their actual source/evidence. Old failed runs are preserved separately, including initial missing Debug UI driver, nonempty scenario directory, transient identity failure, SID/ACL refusals, Framework decoder report and incomplete Job snapshot. No failed run was relabelled PASS. Prior A receipts/tools were not rewritten; its historical README hash discrepancy remains documented (`91dd3afee064907ed51b37e00aa4da11a271c242776563fa1caf846f5b6349a3` actual published hash).

Original PDF SHA256 remains `F5F8C352C9099FF6E08D53E4BCF870271C054298B2FC02DDA8135069A536490B`. Successful image gates additionally verify canonical history within their own scopes. Earlier partial simulator/UNC scopes and new authorized scenario outputs are retained; no unknown ownership was deleted to manufacture a clean stand. Screenshots, logs, TRX, binary snapshots and fixture manifests stay outside Git. This is test-stand evidence, not production parity or integration acceptance.
