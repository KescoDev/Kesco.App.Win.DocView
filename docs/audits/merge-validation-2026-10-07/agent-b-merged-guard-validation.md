# MERGE-VAL-03 scoped — Agent B

**SUCCESS for the assigned merge scope.** Tested source
`e83cb9abffdc8103ef4ddd39bf558238281129d5`, tree
`34752a7af1c712e7219aae8be5b126b829325e8e`, in a fresh clean detached worktree.
Comparison base: `b1224940733146cb166a91cbbe311966d37605de`.
No product/tool edits, SQL access, fixture preparation, schema/column checks or
unfiltered suite were performed. Builds and native tests use this checkout's fresh
binaries. The new assignment branch contains the report, not relabelled test results.

## Changed paths and checks

| Change / risk | Selected evidence | Result |
| --- | --- | --- |
| BrowserCompatibilityConfiguration and explicit missing/blocked Legacy host | LegacyBrowserConfigurationTests in the focused filter | PASS |
| DocumentWindow Close ordering and cleanup observation | WorkspaceComposition/Preview/OwnedWindowLifetime focused tests; native Ordinary/Owner/Synchronous/Repeated/Failure; DemoChildConsistency | 55 total filtered tests, 5 native shutdown cases and connected consistency PASS |
| Session guards and Local leases, image inner occupancy | Test-GuardSessionScope | 62 PASS |
| Acquire/preflight/release and exact native identities | Test-StandLeaseGuard; Test-CompletedDialogStandGuard | 17 + 19 PASS; four own native children exited |
| Job/retained identity, fast children, finite deadlines/pipes, native exit codes | Test-OwnedProcessScope | 11 PASS; expected failure fixtures remain negative tests |
| Guard conflict resolution/pinning | All overlap/core blobs checked against merge manifest; LF and CRLF pin checks; changed-source refusal | PASS |
| Native text probe and B classification | Actual summary/prompt last-line scenarios; CompletedDialog classifier fixture for actual executable name | PASS; actual exit and release proven |
| LegacyHost HWND/IPC/denials/Close/EOF and Chromium default | HostProof under independent RuntimeSupervisor | 8 cases PASS, no forced cleanup |
| Changed controlled WebOC runtime proof | RuntimeProof under same finite supervisor | PASS within POC scope |

Release WPF/dependencies, LegacyHost, test assembly and both proof projects plus
RuntimeSupervisor built with zero errors/warnings; UIAutomation Debug was built
for the existing scripts. Filter:
`LegacyBrowserConfigurationTests|WorkspaceCompositionTests|PreviewTests|OwnedWindowLifetimeTests`;
55 passed, zero failed/skipped. The native probes independently prove actual
window/process completion. All GUI scenarios ran serially in this session.

## Provenance and limits

The [receipt](agent-b-merged-guard-validation.json) records exact tool/blob/binary
hashes, per-artifact SHA256 and actual exit/release records. Evidence remains at
`%TEMP%/docview-mergeval03-e83cb9a`; PNG/log/TRX are not committed. No first failure
occurred in this scoped run. Guard authority is the exact accepted `438ee53` source;
foreign sessions are filtered before metadata access, unreadable current-session
runners still refuse admission. No Global lease or policy fallback was restored.

Host negative protocol cases deliberately exit 1 and are asserted as refusals;
they are not launcher failures. Both proof supervisors exit 0 normally without
forced cleanup. Real navigation/resource-boundary/IWA acceptance remains false.
The Chromium control loaded twice with zero forbidden HTTP requests; its recorded
TCP preconnect is retained rather than treated as an HTTP fetch.

Unfiltered tests/FullTests, all-seven CombinedGui, full local/UNC image/save/delete,
LostSave/LostDelete and unrelated historical forms are **OUT_OF_SCOPE**, not failed
or blocked. The modified file workflow's session admission and retained native
exit logic were checked directly; unchanged publication/conversion behavior did
not justify another full imaging run. Historical 2220 PASS remains historical.

No additional merge of old local work was necessary: the last own result
`438ee53` is already an ancestor of the assigned branch, and there was no separate
unpublished MERGE-VAL-03 result. Continue B-B13-B14-01 in the new branch. This scoped
success is not production acceptance or completion of B13–B18.
