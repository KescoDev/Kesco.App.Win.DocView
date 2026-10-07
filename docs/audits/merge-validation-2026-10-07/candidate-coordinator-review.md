# MERGE-PRE-02 — coordinator review, 07.10.2026

**ACCEPTED for development integration. Post-merge MERGE-VAL-02 remains mandatory.**

## Exact provenance
- Candidate/source/tested: `c206046d17ea06974bea32bbd89d40ec3561682d`; tree `f43729c7e52ccd418e2762b8ecaa0583a542e936`.
- Fresh integration before publication: `d4cbd41866527f6f110c15cd7c3cb6c13b2c8375`.
- Fresh A report head: `0a74ce1872308aa1c616752cd8b89e2bd3c6c68a`; B head: `aa50fb69fee2a85bb8e8138bb3d2e5130f8167a4`.
- [Executor handoff](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/0a74ce1872308aa1c616752cd8b89e2bd3c6c68a/docs/audits/merge-validation-2026-10-07/candidate-agent-a-handoff.md).
- [Machine receipt](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/0a74ce1872308aa1c616752cd8b89e2bd3c6c68a/docs/audits/merge-validation-2026-10-07/candidate-agent-a-receipt.json).

## Review and attribution
Coordinator inspected the actual two-commit A delta: two report files and two separately authorized validation-only supplement files; no product/test/existing-tool changes. B and integration remain at the assignment heads. Fresh state, ownership, whitelist and START-HERE agree across all three branches.

Executor reports Windows10.0.26200.0/.NET10.0.401, clean detached candidate, Release build0 warnings/0 errors and normal actual exit. Affected discovery/execution matches13 unique required families:165/165 PASS,0 failed,0 skipped. SharedFolderCoordinationTests is correctly deduplicated. Full unfiltered suite was deliberately not run before merge.

Executor reports sequential real native GUI at96 DPI:
-12/12 final AFTER states,9 actual tooltip hover phases, wrapping/work-area fit and real Tab focus;
-3/3 owner/child lifecycle checks, including final B FolderName child with A owner shutdown;
-2/2 read-only last-line checks on native Views, programmatic scroll with final text bottom inside viewport.
Receipts name exact candidate/tool/binary identities, finite deadlines, actual normal process exits, own-instance absence and lease release-success. SQL/write opt-ins remained off; no stand/ACL/guard changes or first failure is reported.

Coordinator source-reviewed the last-line supplement at `4b7b60614ca5eb2e2a1dc18c6e2ae72a8aa2ed67`; independently computed both UTF-8 SHA256 values and matched the receipt. It checks visible HWNDs, positive scroll range, end offset and text bottom, using existing supervisors/lease guard. It does not claim keyboard scrolling. This supplement is candidate-specific and remains pinned in A, outside the merged tool tree; no untested tool is transplanted into integration.

**Windows/build/test/GUI outcomes above are executor-reported, not independently rerun by coordinator.** Native screenshots and raw TRX remain private TEMP; hashes alone do not let coordinator inspect pixels/log contents. No new independent native visual/legacy-parity acceptance is claimed. Earlier coordinator-inspected12/12 SIMULATED_LAYOUT pairs remain a separate visual scope. The reported actual native gate has executed successfully and satisfies the pre-merge runtime gate in that bounded scope.

## Tree verification and publication decision
Using fresh recursive Git trees, coordinator verified:
- all30 exact B Views plus CompletedDialogVisuals match current B;
- all other src/tests files match current A, including the8 chosen later A resolutions after exact transfers;
- all306 excluded evidence paths absent, including284 PNG; no docs image/PDF/ZIP/HTML containers in candidate;
- immutable shared helpers, product assets and all non-document candidate files retained exactly;
- no gitlink additions/removals/changes (current compared trees contain0 gitlinks).
Nine fresh coordinator documents from integration replace only historical candidate copies. Source/tests/tools remain exact candidate. Reviewed report/supplement is linked by immutable SHA, not imported as raw A tree.

Publish non-force with expected integration HEAD above: first parent fresh integration, additional parent verified candidate. This is the authorized product merge, not a docs-only substitute. The publication manifest records tree verification. Existing refs/evidence/main/tags/deploy remain untouched.

## Required next action
After publishing, assign A **MERGE-VAL-02 on the exact published merge SHA**: clean detached Windows/.NET10 build, full current unfiltered automated suite, applicable finite integration/GUI gates and explicit skip accounting. B waits; exact30/helper remain frozen. No new working branches or large tasks until post-merge SUCCESS is independently reviewed.

F06, real catalog-worker cold read, matched legacy runtime/high-DPI, production SQL2008R2/native transport/B14/browser, server-visible DB patterns, schema/column checks OFF, cache/DIV and save-engine/deletion boundaries remain unchanged. This review neither closes those gates nor expands the pre-merge task to the historical backlog.
