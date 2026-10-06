# Agent A — B14-IG2 release admission primitives handoff

Date: 06.10.2026. Own branch: `audit/codex-agent-a-remediation`.
Assignment: [B14-IG2](../tasks/agent-a-b14-release-admission-primitives.md).
Assignment SHA: `6a10c6e4f1283c7f882807fcdab7996b52cfbf5d`.
Starting SHA: `39a7770b43dedf6590a831acd3b094f4eaa0b55b`.
Code/tests/pre-code contract SHA: `392d95e60847456836c2cd42aeeb7c938b46b87c`.
Completed validation/handoff evidence SHA before metadata merge:
`6b3df15e4d54396626bbd56b508c540420f67060`.
Accepted predecessor: `890fe34e2e4b423ef53bfb0cc3055a6d6c2a1db1`.
Final publication SHA: the commit containing the finalized validation/handoff;
resolve with `git log -1 --format=%H -- docs/audits/agent-a-b14-release-admission-primitives-handoff.md`.
An exact final remote HEAD is reported after ordinary push; this document cannot
embed the hash of its own enclosing commit without changing that hash.

Status: **B14-IG2 slice COMPLETE, ready for coordinator review**. All scoped logic,
tests, final supervised unfiltered regression and document/whitelist checks pass.
This is not acceptance of production B14, positive native audit or output activation.

## Delivered scope

Three independent A-owned primitives in existing assemblies, with no B imports
or substitutes: fresh exact send-rights read, original SQL reason projection and
single original five-column autocommit archive audit. A finite Application owner
observes reads and reason-before-audit tasks, propagates cancellation and never
abandons dependency cleanup, retries or synthesizes an audit identity. No startup
registration or output/mark activation.

Exact12-file executor whitelist (all new; no other executor changes):

1. `src/DocView.Application/DocumentRelease/DocumentReleaseContracts.cs`
2. `src/DocView.Application/DocumentRelease/DocumentReleasePorts.cs`
3. `src/DocView.Application/DocumentRelease/DocumentReleaseAdmission.cs`
4. `src/DocView.Persistence.SqlServer/DocumentRelease/SqlDocumentReleaseRightsReader.cs`
5. `src/DocView.Persistence.SqlServer/DocumentRelease/SqlDocumentReleaseReasonProjector.cs`
6. `src/DocView.Persistence.SqlServer/DocumentRelease/SqlArchiveDownloadAuditWriter.cs`
7. `tests/DocView.Tests/DocumentReleaseContractsTests.cs`
8. `tests/DocView.Tests/DocumentReleasePersistenceTests.cs`
9. `tests/DocView.Tests/DocumentReleaseSqlStandTests.cs`
10. `docs/features/agent-a-b14-release-admission-primitives-assignment.md`
11. `docs/features/agent-a-b14-release-admission-primitives-validation.md`
12. `docs/audits/agent-a-b14-release-admission-primitives-handoff.md`

All existing source/tests/tools, packages/projects/config/schema, DataAccess
executors, B11 employee rights, B13 owners, UI/startup/imaging, DIV/progress/plan,
coordinator-owned files and seven B roots have no executor-authored edits. No additional dependency.
The assignment contract was written before all six production files; the new
tests were written after implementing all logic. Visual/GUI N/A for this slice.

Coordinator-only `c1e4cb93954f9aa0bdfd2128ecf65e416e85eec2` arrived in own origin
before publication. It changes only START-HERE/state, reserving
`docs/features/browser-engine-evaluation/` and `experiments/browser-engine-evaluation/`
for B, explicitly without changing A's task. Both metadata updates were read and
obtained by ordinary permitted own-origin merge
`a3c59fa0e9a499d97244fca1f6f5c274999838a8`; no Agent B work imported and those
roots untouched. Executor diff against that coordinator origin is exactly12
allowed files. Starting-SHA range includes the two coordinator-authored metadata
files separately. Tested source/binaries are unchanged by this merge; no build/
regression repeat is required for metadata only. Final commit adds provenance
to these same two own documents only.

## Contracts, exact server access and effect certainty

See [pre-code contract/state table](../features/agent-a-b14-release-admission-primitives-assignment.md)
and [executed validation](../features/agent-a-b14-release-admission-primitives-validation.md).

| Boundary | Original → new server operation | Parameters / outcome |
| --- | --- | --- |
| Rights | Same scalar `dbo.fn_ПраваНаОтправкуДокументаИзАрхива` | One positive nullable Int32 or explicit unsaved DBNull; exactly one Int32 mask0..7, independent1/2/4 bits; malformed/no row is not permission |
| Reason | Same separate `Инвентаризация.dbo.fn_SplitWords(Инвентаризация.dbo.fn_ReplaceKeySymbols(@text))` | One trimmed Unicode parameter (>=2 UTF16 units); captured raw retained separately; one nonblank projected string<=300; failed SQL never raw success |
| Audit | Same single `INSERT INTO logSaveDisk ...; SELECT SCOPE_IDENTITY()` | Exactly5 legacy targets: document, image, machine<=50, destination directory<=500, projected reason<=300; one checked positive integral Int32 identity |

Employee/time are server-owned, never parameters/targets/readback. No new objects,
columns or server-visible production patterns. No cached/B11/edit/Print authority
fallback, audit rights SELECT, batch, outer transaction, compensation or retry.
Reader and reason use `IDatabaseExecutor`; audit uses existing
`INonTransactionalDatabaseExecutor`. No DataAccess executor/contract is changed.

| Event | Result | Effect / replay |
| --- | --- | --- |
| Invalid input, early token or ambient transaction | Failed or preserved caller cancellation before owner dispatch | No write |
| Reason/read failure, timeout or cancellation | Classified failure/cancellation | No audit; no raw fallback |
| Sanitized DB failure with CommitOutcomeUnknown=false | Failed, safe category | Existing executor reports no dispatch; no automatic retry |
| CommitOutcomeUnknown=true; unclassified post-writer exception/OCE | Unknown, safe category | May have committed; no invented identity, retry or compensation |
| Missing/malformed/extra/nonpositive/fractional/overflow identity after executor call | Unknown/ProtocolFailure | No rollback inference or replay |
| Actual positive acknowledgement, even after late caller/owner cancellation | Admitted with actual identity | Audit retained; neither mark nor output is proven |

SqlDatabaseExecutor OCE carries no dispatch stage, so conservative Unknown is
intentional. Ports/logger are borrowed; calls use local state and may overlap.
Owner has a default10s linked deadline, max2min, and joins actual started tasks.
Existing executor retains finite native timeouts. A port ignoring cancellation
cannot be forcibly stopped; no WaitAsync-abandoned work is presented as closed.
Fixed ILogger events contain correlation, primitive/outcome/issue, elapsed/thread
only, never input/IDs/driver messages/SQL. Logger faults cannot replace outcomes.

## Validation and provenance

Focused2:117 PASS,0 FAIL,0 skipped (96 new cases +21 architecture/MVVM cases).
Native SQL2022 Developer: unchanged SID/synthetic140 guard before/after, actual
unsaved/archive mask4, Download denied; actual innocuous reason projection PASS.
New probes are read-only; no native audit INSERT or rights/fixture preparation.
Release build:0 warnings/errors. Focused format/verify:PASS for nine new C# files.
Migration-plan consistency:21 areas/assignments,42 scenarios,80 commands,11 contexts.
Full unfiltered2:1917 PASS,0 FAIL,0 skipped; NormalExit, actual native exit0,
313.73s; supervisor owns PID13844/UTC start ticks639268690704139658. See final
validation for commands and artifact hashes. Exact12-file whitelist, zero
forbidden changes, whitespace and11 own-document local links:PASS.

All red runs are retained: focused1 had11 failures in a **new test helper's null
Dapper binding identity**, corrected in helper only; production contracts and
real SQL reads passed. Full1 exited natively with1:1915 PASS,2 FAIL,0 skipped in
308.22s. Both failures were pre-existing private save-stand catalog-read timeouts
at initialization. Both passed isolated unchanged (2 PASS,0 skipped,53s), and
all96 new cases passed full1. The cause is not proven or claimed fixed; full2
repeated the entire suite and passed all1917 with no further edits. Focused/isolated
greens are not full substitutes, and no fix of those existing timeouts is claimed.
Full regression uses unchanged SQL/save opt-ins, no reseed/exclusions
or edits to existing tests, finite15min supervisor and120s per-test hang guard.
Transient scripts/TRX/logs/dumps stay in TEMP; no execution artifacts committed.

Verified/source-inferred/simulated/blocked distinctions and full command/result
table are in the linked validation. Positive native audit, trigger/default actor
and timestamp behavior, SQL2008R2 driver/server, source/version owners, native
mark/fidelity, B bridge/output activation, destination publication and GUI/startup
remain named gates. None is claimed complete or silently substituted.

## Next ownership boundary

This assignment ends at independently testable provider primitives. Wait for
coordinator review/new START-HERE before source/mark/bridge/activation or UI work.
Ordinary push only own branch after full completion; no force/other branch/tag/
submodule publication. Verify exact remote HEAD, then poll this own branch every
five minutes for the next coordinator commit as instructed by the user.
