# Post-merge validation tools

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
