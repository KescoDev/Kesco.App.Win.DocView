# Post-merge validation tools

## MERGE-FIX-B-01 correction

Current stand entries require `-ExpectedSourceSha <full committed SHA>` and a
clean worktree. The older MERGE-VAL-02 receipts below remain historical. Build
Release WPF and Debug `tools/DocView.UiAutomation` before native scenarios.

`Test-DocumentShutdown.ps1` runs five real WPF child cases: navigation/ordinary
close, owner close, fully synchronous cleanup, repeated pending close, and
cleanup failure. Its diagnostic baseline reproduced WPF `VerifyNotClosing`;
the production correction queues final Close and publishes cleanup outcome
after Closed. Pre-draining real adapters makes synchronous completion
deterministic; it is not a replacement for the connected Demo/SqlChild gates.

`OwnedProcessScope.cs` uses retained `SYNCHRONIZE | PROCESS_QUERY_LIMITED_INFORMATION`
handles (0x00101000). The previous .NET Framework `Process.Handle` path could
request full access for discovered children. Typed failures record the exact API
and requested mask. No ACL/privilege changes or name-based descendant exemption.

An admission barrier puts the launcher in a private non-breakaway Windows Job
before any scenario tools start. Job active count proves whole-tree completion,
including children that exit before discovery or outlive their parent. Retained
instances supply a separate subset proof. Unknown/failed identity, forced cleanup,
unfinished pipes or nonzero exit cannot produce a successful stand release.
Overall deadline, one ten-second whole-tree cleanup budget, and five-second pipe
drain are finite. Cleanup can terminate only the private job's processes.

The user's subsequent explicit independent-RDP-stand instruction supersedes the
assignment's earlier Global requirement. All related entries now hold only
`Local\DocView.AgentAB.StandLease`. Both guards exclude known foreign SessionIds
before runner classification or CommandLine access; an unreadable runner in the
current/unknown session still refuses admission, including older GuiSessionOnly
callers. Existing image/combined scenarios do not reacquire this lease.
Workspace and shutdown entries wrap their existing UI supervisor
in the same job contract while retaining their original step/overall deadlines.

`Test-OwnedProcessScope.ps1` exercises fast exit, orphaned second child/inherited
pipes, forced deadline cleanup, a deterministic access-denied port on a real live
owned process, foreign handles, bounded pipe drain, and denied stand release.
The injected denial is not a claim that the unavailable historical AccessDenied
artifact was reproduced. Existing guard regressions additionally cover PID reuse
and normal/new/abandoned lease acquisition. `Test-GuardSessionScope.ps1` exercises
all four runner names with foreign/current empty CommandLine, throwing foreign
metadata getters, and Local lease literals in all nine related wrappers.

Windows contracts: [process access rights](https://learn.microsoft.com/en-us/windows/win32/procthread/process-security-and-access-rights),
[job inheritance](https://learn.microsoft.com/en-us/windows/win32/procthread/job-objects),
[Framework Process implementation](https://github.com/microsoft/referencesource/blob/main/System/services/monitoring/system/diagnosticts/Process.cs).

## Historical MERGE-VAL-02 tooling

The product binaries are the fresh Release output of
`00a1dec5a33d4965c636c0ff0abdc625ad71341b`. Validation-only guard changes were
explicitly authorized by the user after the original frozen-source assignment.
Record their hashes/overlay separately; do not claim an unmodified automation tree.

`Invoke-PostMergeStandCase.ps1` supplies the existing shared lease, fresh
inventory, retained process instances and finite deadlines around unchanged
combined test/GUI and image runners. FullTests/CombinedGui use shared-resource
admission. Image cases use GUI-session admission. SQL admission is read-only on
the existing localhost synthetic fixture; no setup, reseed or schema check runs.
Artifacts must remain in fresh TEMP directories. Forced cleanup is not PASS.

The A guard defaults to shared-resource admission. SQL-free search wrappers
explicitly select `GuiSessionOnly`: another desktop cannot occupy their UIA
driver, and a generic unreadable shell alone does not establish GUI occupancy.
Confirmed same-session DocView runtimes/automation launchers still block; missing
session metadata on a relevant runtime cannot exempt it. All three SQL-free search
wrappers use `Local\DocView.AgentAB.StandLease`, matching the GUI-session inventory.
SQL workspace batches and the combined SQL/test harness retain Global coordination.
Fresh inventory and actual retained-instance exit proofs are unchanged.

`CompletedDialogStandGuard-session.patch` is the small corresponding native-GUI
guard and two Local-mutex GUI wrapper changes against the exact merge. The B files do not exist in this A branch,
so deliver its patch rather than import B's entire implementation. Apply only to
the assigned validation checkout and retain before/after tool hashes. All native
inventory rows remain available for descendant/PID-reuse proofs; foreign desktop
processes are classified Other. Generic shells with missing session metadata
still refuse admission.

`Test-GuardSessionScope.ps1 -Repository <validation checkout> -ArtifactDirectory
<fresh TEMP>` exercises the real A/B classifiers with isolated CIM doubles, no
live inventory/SQL/GUI/mutex. Run alongside the existing A/B guard regressions.

Shared-resource admission intentionally continues to refuse an unreadable shell
in the current session. GUI-session isolation does not establish separate SQL
or archive resources, and does not permit shared-fixture runs concurrently.

ProcessChurn runs the real external supervisor around 36 finite short-lived native
children. It guards the corrected native identity snapshot against the first
aborted full run's adapted PowerShell StartTime/Path race. A failed first run must
remain in the evidence; process cleanup does not establish test PASS.

Windows PowerShell returns a parsed JSON array as one pipeline item. The owned
exit guard normalizes the assigned manifest before iterating, so multiple retained
processes receive separate identity/exit checks. The isolated regression includes
two identities and refuses a surviving second child even when its launcher exited.
The new 20-case isolated run and actual ProcessChurn run verify this correction;
the earlier failed receipts remain unchanged.

OwnedProcessIdentity.ps1 reads creation time and executable path from the retained
process handle using GetProcessTimes and QueryFullProcessImageName. It avoids
PowerShell getter adaptation and module enumeration while a child loader starts.
Unreadable live state still fails closed, with typed failure/native error code
only. The failed UNC attempt and typed-getter churn failure remain in evidence;
an unchanged diagnostic PASS alone does not resolve either failure. The final
kernel-query reader is separately exercised before the affected UNC repeat.

Initialize-ChildConsistencySnapshot.ps1 materializes DemoChildConsistency in the
ignored merge tools snapshot. Its historical a05-child-band.png is extracted as
binary from c0f174b58d58478f39f3949fb409777784b650d4, SHA256
8dd4d380cf6341989987579ca2d6e48557632c27e1555464fc62ecfe34d51603.
The tools-root and fixture paths are replaced in a copy of the existing
scenario. The native selection getter is corrected from the nonexistent
SelectionPattern.GetCurrentSelection() to SelectionPattern.Current.GetSelection();
the selected-element/count and page consistency assertions, timeouts and companion guards are preserved. Windows
PowerShell receives UTF-8 with BOM for the Cyrillic assertions. No historical PNG
is imported into a tracked documentation or product directory.
