# Combined validation and branch rotation — 2026-10-06

Current phase: **combined development checkpoint reviewed; new role split active**.

The operational plan below is historical. Current assignments/branches/ownership are in [development-ui-ownership.md](development-ui-ownership.md) and coordination-state.json. MERGE-VAL-01 was reviewed at 0e0ffd32f6b63f23e505dedcd62bccdb3afbdf64; see [review](../audits/combined-validation/coordinator-review-2026-10-06.md). New branches are codex/agent-a-development and codex/agent-b-legacy-ui from one common coordinator commit. Old branches remain temporarily for preservation; no automatic retirement until remaining work is archived/reachable. The old global functional-work hold is lifted ONLY for A-DEV-01 and B-UI-01.

## Historical merge/validation plan (not the current task)

- Source merge: `2a4796342fcc26ad53d46a5ccd6809bc3ff0f320` in `codex/docview-rewrite`.
- Validation executor: **Agent A**, existing branch `audit/codex-agent-a-remediation`.
- Task: [MERGE-VAL-01](agent-a-combined-validation.md).
- Expected handoff: `docs/audits/combined-validation/handoff.md`.
- Agent B: pause WEB-EVAL-01/B14 implementation, preserve/report any local unpublished browser work; [hold task](agent-b-combined-validation-hold.md).
- New functional tasks are suspended until positive review of the combined snapshot.
- Merge does not activate B14 production wiring or replace CefSharp.
- Earlier branch state snapshots: `docs/tasks/archive/pre-combined-2026-10-06/`.

## Gates
1. Full unfiltered combined Windows/SQL/native tests, actual supervised GUI scenarios, fixture preservation and no unexplained failed/skipped mandatory checks.
2. Coordinator reviews source identity, actual evidence and all findings. Missing evidence means verification task; defects mean corrections only. Executor Windows/SQL/GUI results remain explicitly executor-reported unless independently reproduced.
3. Merge validated fixes/evidence into rewrite with history preserved. Record final tested source and final accepted rewrite SHA; retest if source changes.
4. A and B each report unpushed/uncommitted work. B's unpublished browser research is NOT implied to have been merged. Preserve/checkpoint it and review its disposition before retiring the branch. Never delete valuable unmerged commits.
5. Record final old branch tips and ensure all valuable published work is reachable in accepted history (or explicitly preserved without claiming it tested). Save archive tags if supported by authorized tooling; no force/retarget of existing tags.
6. Create `codex/agent-a-next` and `codex/agent-b-next` from the SAME accepted rewrite SHA; verify refs. If names already exist, inspect and choose unused names rather than overwrite.
7. Only THEN delete the two old remote audit branches, after a fresh no-new-commits check. Deletion is authorized by the user conditional on successful verification. Do not delete local working directories/worktrees, main, rewrite or other refs.
8. Update per-agent task pointers and the existing hourly automation to the new branches. Supply clone/checkout instructions and next disjoint tasks. A tool/access blocker is reported honestly; no false completion.

Only coordinator changes shared coordination documents. Execution remains in the old branches until rotation is complete. The safe ordering (create/verify replacement refs before deleting old refs) refines the user's plan without advancing the acceptance gate.
