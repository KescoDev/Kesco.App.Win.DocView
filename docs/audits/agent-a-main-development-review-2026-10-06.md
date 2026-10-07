# A-DEV-01 — coordinator review, 06.10.2026

**Outcome: CHANGES_REQUESTED.** The supported desktop slice is not accepted yet.
Reviewed branch: `codex/agent-a-development`.
Reviewed handoff HEAD: `a1a5f0043b03c7a8836e9694fd032cbd9f1af435`.
Executor's compiled/tested SHA: `f8024d7c4d2103b0f27f919dfbc5ec46816a23dd`.
Baseline for scope comparison: `b2932ba0212052392787758ba763191a73214175`.

## ADEV-R1 — P1: a later save makes unresolved subset recovery unreachable

This finding follows the actual source control/data flow; it has **not** been reproduced on Windows by the coordinator.

1. Finish a proper subset attempt P with Unknown/partial first result (the existing First response-loss seam supplies this state). Close the save/recovery window without completing P.
2. Once the active command finishes, `DocumentSaveStandViewModel.SaveLocalCommand` remains enabled: its predicate checks only initialized/IsAvailable (line 64). SaveFax has the same omission (line 66, where a fax editor is available).
3. Complete another ordinary save Q. `Saved(Q)` unconditionally replaces `LastSaveResult` (lines 132–135).
4. `RecoverCommand` captures only `LastSaveResult` (lines 79–88), therefore now calls recovery for Q.
5. The desktop still retains P in `subsetResult`, but `CanOpenRemainder` accepts only complete/aborted P, and `CanSavePart` rejects a pending P (`DocumentSaveStandDesktop.Subset.cs`, lines 47–52).
6. `ObserveSubsetRecovery` ignores a different operation (lines 138–144), so recovering Q cannot advance P. Reopen retains both fields and does not select P. `DocumentSaveStandWindow` exposes no separate command for recovering P.

**Effect:** durable evidence/bytes need not be lost, but the active UI has lost its reachable route to the originating subset operation. The unresolved remainder stays held, and the supported subset workflow is stranded. Fresh-process discovery is explicitly unavailable and cannot be used as a workaround. This violates A-DEV-01 exact-result retention and recovery requirements.

The current portable unknown-first test exercises only P → reopen → recover P. Its fake `SaveLocalAsync` throws NotSupportedException, so it cannot expose P → Q → recover. The 14-case GUI matrix likewise completes/reconciles the subset before starting another ordinary save.

Required correction and acceptance: [A-DEV-01-C1](../tasks/agent-a-subset-recovery-retention-corrections.md). Fix reachability/admission in the supported UI; do not repeat save P or implement generic journal discovery.

## Independently checked

- Compared baseline with handoff HEAD: 43 changed paths, including 23 source/test/tool paths (three are README files). Intersection with all 40 B-reserved view files is empty. No Persistence/DataAccess/SQL or B DocumentOutput source change is present.
- Compared tested SHA with handoff HEAD: seven documentation-only files; no application/test/tool binary-source change after the stated run.
- Reviewed subset graph capture, independent-copy ownership/render disposal, first/second recovery composition, stand shutdown proof checks and the new targeted tests/GUI scripts. Verified the source path for the blocker above.
- The new stand shutdown handoff restricts adoption to simulator subset preparations and validates journal/target/artifact/backend plus an independent sealed stage before temporary release. This does not grant native save authority.
- Second completion invokes the existing completion UI, then rechecks the pinned canonical result before remainder cleanup.
- No new visual batch is granted to B; new forms remain A-owned candidates pending correction/review.

## Executor-reported evidence, not independently rerun

[Final handoff](agent-a-main-development-handoff.md) and
[validation](../features/agent-a-b13-subset-desktop-validation.md) report Release build with zero warnings/errors; targeted 27/27; full unfiltered SQL/save suite 2095/2095, zero failure/skip; final local/UNC GUI batch 14/14.
The reported discovery reconciliation is 2069 definitions + 26 deferred cases = 2095.
Raw TRX, screenshots and fingerprints remain in the executor's private TEMP; they were not independently opened here. No Windows/SQL/GUI or .NET build/test execution was performed in this coordinator workspace.

Legacy visual comparison is SOURCE_REFERENCE_ONLY, not accepted runtime parity.
Reported intermittent catalog-worker startup timeouts/native catalog read failure remain unexplained; successful repeats do not close them.
BUI-F06 remains OPEN / NOT_REPRODUCED_IN_TWO_SEQUENTIAL_RUNS, not fixed.
The executor reports release of its desktop/SQL fixtures.

## Decision

Only corrections and their verification are assigned next. A-DEV-01 and whole B13 remain unaccepted/InProgress respectively. No merge, next functional stage, production B14/browser/native activation or transfer of new forms to B is authorized by this review. Existing B assignment/reservation remains unchanged.
