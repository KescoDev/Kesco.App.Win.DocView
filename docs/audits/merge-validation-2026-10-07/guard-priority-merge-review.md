# Merge IE / corrections / session guards — 07.10.2026

## Decision and source
User requests integration of both pushes and gives Guard priority to 438ee5392d9394294ae77020039fe8a1b55f81d8. Later instruction: post-merge validation belongs to **Agent B**, Agent A waits. This supersedes earlier A-validation/separate-IE-merge instructions. Future packages after accepted validation: B13–B14 to B, B15–B18 to A; not active yet.

Integration parent: b1224940733146cb166a91cbbe311966d37605de.
Agent A: 2df2f012d31aff974ca7aea52c233d617920f74e.
Agent B and authoritative Guard: 438ee5392d9394294ae77020039fe8a1b55f81d8.
Common agent baseline: 21a28e34892ac0e2bc8b2e4a37948b5b4eb7fb41.

The merge tree starts from B and adds A-only changes. All five divergent overlaps use B exact blobs:
- tools/validation/post-merge/Test-GuardSessionScope.ps1
- tools/validation/post-merge/Test-NativeTextReachability.ps1
- tools/validation/ui-parity/CompletedDialogStandGuard.ps1
- tools/validation/ui-parity/Test-CompletedDialogs-Adaptation.ps1
- tools/validation/ui-parity/Test-CompletedDialogs.ps1
Both CompletedDialogStandGuard.ps1 and StandLeaseGuard.ps1 remain exact B blobs. Known foreign SessionId is excluded before runner metadata/classification. Unreadable current/unknown-session runners still deny admission; Local leases, post-acquire checks, owned-tree completion and finite cleanup are retained. Session isolation does not isolate shared SQL/archive data: same mutable resources must still be tested serially. No global mutex is reintroduced.

## Required integration adaptations
- A published three late commits through 2df2f012 during merge preparation. Preserve its new LF/CRLF-aware PinnedStandGuard helper, wrapper and evidence writer. Update PinnedStandGuard.ps1 and Write-HandoffReceipt.ps1 to B's exact Git blob 974e976e9e10a3ee3d4c63f3354284cfb416d845 and commit 438ee53; update IE README accordingly. No obsolete A guard pin remains in executable tooling. Preserve A's original historical receipt and handoff unchanged; those still document its original tested A guard. The actual core guard is unchanged.
- Test-CompletedDialogStandGuard.ps1: preserve A's behavioral current/foreign-session tests and all original ownership/lease tests; remove two obsolete implementation-string expectations for A's superseded NativeText double-snapshot wiring. B's Test-GuardSessionScope exercises the actual classifier behavior and wrapper leases, including unreadable current runners.

## Product scope and evidence
B's only product change DocumentWindow.cs queues final Close after the cancellable Closing callback returns, retains cleanup failures including MessagePane, and completes after actual Closed. A's isolated LegacyHost/config/routing/build changes are preserved; default Chromium remains. Legacy navigation intentionally returns LegacyResourcePolicyUnverified / OriginDenied; no production activation.
A handoff reports 84 portable tests, 19 and 20 session checks, native host/Chromium checks and build/publish proofs; native MSHTML resource filtering FAILED, real form/IWA BLOCKED. This is a controlled POC, not completed real-form compatibility.
B handoff reports 34 focused, 62 session, 11 process-supervisor checks plus existing 17/15 guard checks, Demo/child/SqlChild/local/UNC and combined GUI gates PASS. Different tested SHAs and private artifact provenance remain in original receipts. Coordinator reviewed source and handoffs; private Windows/SQL/GUI runs and raw artifacts were not independently executed here.

## Coordinator verification
Five overlap resolutions and both authoritative core Guard blob identities checked. Project XML parses. A-only additions contain no binary evidence; product asset/submodule paths preserved. No product code was rewritten by coordinator. Only the helper/evidence-writer/README and test integration adaptations above were edited. No dotnet, PowerShell or Windows runtime available here: no build/test PASS is claimed for the merged tree. B must test the exact published merge commit before next packages.

No screenshot/evidence bundles imported. Existing historical patch/receipts are provenance only, not instructions to reapply obsolete Global/session behavior. DB schema/column checks remain off; no fixture initialization, ACL or database operations performed by coordinator.
