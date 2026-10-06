# Agent B preservation review — 2026-10-06

Outcome: **published preservation verified; WEB-EVAL-01 not accepted; combined validation still pending**.

## Exact identities
- Combined assignment and current A/rewrite HEAD observed: `8da6d3a18045e0b3f805866e83f8a917b9a61bd9`.
- Combined source merge under MERGE-VAL-01: `2a4796342fcc26ad53d46a5ccd6809bc3ff0f320`.
- Browser checkpoint: `0d9bd4b259e97d63157d6a9cf993dbd5c0b3847d`.
- Reviewed B publication: `9ba286d33bc3fa9ed5f1fc9615c1e8841329c82c`.
- Inputs: [hold task](../../tasks/agent-b-combined-validation-hold.md), [readiness](agent-b-retirement-readiness.md), [preservation handoff](../../features/browser-engine-evaluation/handoff.md), [combined plan](../../tasks/combined-validation-plan.md).

## Independently verified through GitHub
The actual compare from assignment to B publication is ahead by exactly two commits, behind by zero. Parent chain is assignment -> browser checkpoint -> readiness/handoff commit. All 35 changed paths are additions: 34 inside the two authorized browser research roots and one explicit retirement-readiness report. No production source, production tests, solution/build entrypoints, submodule pointers, AGENTS.md, shared DIV, or task pointers were modified. The published checkpoint and report are reachable from B's remote ref; no inference from a new HEAD alone establishes functional completion.

The readiness report expressly identifies the research as absent from the tested combined source, preserves the exact checkpoint, and keeps B on hold. This satisfies the remote-publication and boundary portion of the preservation request. The browser experiment's functional/security correctness has not been accepted by this limited review.

## Executor-reported evidence and remaining limits
The reported five builds, 29 checks, GUI/supervisor matrix and payload measurements are executor claims, not independently reproduced Windows/GUI evidence. Keyboard is explicitly BLOCKED, real server forms and production host equivalence remain UNKNOWN. No browser switch or privacy-condition relaxation is approved.

Local worktree cleanliness and absence of other unpushed work are reported at report creation, not independently visible to this coordinator. The remote push is now confirmed. Fresh final local-work declarations from both executors and fresh remote tips remain mandatory at actual retirement.

## Disposition and current instruction
Retain the browser checkpoint in the existing B branch, explicitly unreviewed and separate from MERGE-VAL-01. Do not merge this research into the snapshot A is currently validating. Before deleting the old branch, reconcile/preserve both checkpoint and metadata ancestry under the combined plan and user's stricter no-lost-commits condition. Recording this review is not permission to delete or rotate refs.

A's combined completion handoff was absent from the inspected assignment tree and A HEAD had not advanced. MERGE-VAL-01 therefore remains awaiting completion. B continues the existing hold; no new functional task is issued. Once A publishes, review actual source identity, full unfiltered Windows/SQL/native results, supervised GUI evidence and fixture preservation before any acceptance or rotation.

No runtime checks were simulated. No production code, source baseline, main, submodules, database pattern, deployment, or browser/B14 activation was changed by this review.
