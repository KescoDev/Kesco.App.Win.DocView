# Combined A/B merge review — 2026-10-06

User requested consolidation into `codex/docview-rewrite`, then one executor's complete tests and GUI, then branch rotation only after successful coordinator review.

## Inputs
- Existing rewrite: `0e1ab2c451bb8f5d52337e15f0f8c1f1e378ad58` (PR #2 merge of A).
- A tip: `2d1df26636a7ebcf31fc975616333bc9a8530120`; already an ancestor of rewrite (0 ahead, 1 behind).
- B tip: `416a31360218c9f3bbd8035f140e0b6a2e8d913a`.
- Common base of rewrite/B: `697eb9adb428ae5c7181f2f6bc8232f6cc042b7f`.
- Accepted B source completion: `25dc81831cf1a670d4563da38574d349ee3b102a`.
- B changes after that completion: six documentation/coordination paths, no production/test code.

## Three-way tree review
Compared complete recursive trees (none truncated), file modes and blob/gitlink identities.
60 B-only changed entries can be applied to rewrite without a shared-content conflict.
Only divergent entries: `AGENTS.md` and `docs/tasks/coordination-state.json`.
- Keep rewrite AGENTS byte-for-byte: branch-context and A publication/polling instructions are the only differences; common technical/security rules are identical.
- Follow-up assignment replaces branch-specific state with combined validation state; preserve both prior state snapshots under `docs/tasks/archive/pre-combined-2026-10-06/`.
- Preserve all existing A source/test blobs; import B source/test blobs unchanged.
- No solution/project/package/native-binary/gitlink changes; SDK projects automatically include the added DocumentOutput files and tests.
- Merge commit has ordered parents rewrite and B, preserving both histories.

This is source consolidation, NOT production activation of B14. Existing source registry, startup/composition, SQL patterns, mark/output wiring, UI and CefSharp remain unchanged. WEB-EVAL-01 has no published result at B tip; local unpushed work cannot be inferred and must be preserved/checkpointed before branch retirement.

## Validation status
Independent checks here: tree/ancestry/changed-path and project inclusion inspection, conflict resolution review.
No dotnet executable, Windows UI or SQL stand is available here. No combined build/test/GUI success is claimed.
Earlier 1917 A tests and B 144 quick/2 performance tests are historical executor results, not acceptance of this combined snapshot.
Full Windows/SQL and supervised GUI validation must execute on the combined source and be reviewed before branch rotation.
