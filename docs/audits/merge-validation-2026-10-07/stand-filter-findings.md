# MERGE-VAL-02: cross-session process admission

Tested source: `00a1dec5a33d4965c636c0ff0abdc625ad71341b`.

The full-test attempt at 2026-10-07T11:18:54Z and search GUI attempt at
2026-10-07T11:22:26Z were denied before any case launched. Both retained
`StandPreflightSurvivors`, acquired/returned mutex, zero cases started and
`StandReleaseSuccess=false`. Neither attempt is a test failure or GUI PASS.

`tools/validation/workspace-composition/StandLeaseGuard.ps1`, lines 53–64,
enumerates every machine process without a SessionId or stand-root restriction.
A powershell/pwsh/dotnet process with an empty/unavailable CommandLine is included
even without a confirmed DocView association. A readable command line is matched
against the existing DocView test/scenario/setup patterns. DocView runtimes,
testhost, CefSharp BrowserSubprocess and sqlcmd are also included by name.
`Windows.Ui.Automation.WindowDriver` is not the classification in this refusal.

Observed PID 15980: powershell.exe, SessionId 3, CommandLine unavailable,
creation time 2026-10-07T11:18:18.0870570Z. The diagnostic and validation shell
run in SessionId 2. Its reported parent PID 11504 is conhost.exe; that metadata
does not establish a conhost fault, the process owner or DocView involvement.
No retained own-process identity has been established for PID 15980; no action
was taken on it. The immediate admission reason is the unavailable CommandLine.

The B completed-dialog guard independently rejects unreadable runner command
lines across the machine, so changing only the A guard would not resolve all
mandatory gates. Neither shared guard was modified.

Proposed correction for a separately assigned source change: distinguish
session/desktop-local GUI conflicts from machine-wide shared SQL/archive
conflicts. Preserve the global lease for shared resources and actual retained
identity/descendant exit proofs. Use a stand/run ownership ledger to attribute
shared-resource users instead of treating every inaccessible shell as confirmed
stand occupancy. SessionId alone cannot establish SQL/archive isolation.
Unknown relevant ownership must remain an explicit refusal; unrelated shells
must not become confirmed DocView survivors merely because their command line
cannot be read. Add regression cases for another-session unrelated shell,
another-session confirmed shared-stand runner, same-session foreign runner,
unreadable relevant ownership, abandoned lease, surviving descendants and PID
reuse. Revalidate A and B admission together on a newly assigned target.

The user subsequently explicitly authorized fixing the guard and running GUI
automation, overriding the assignment's guard freeze. The A guard now has an
explicit GuiSessionOnly mode, selected by the two SQL-free search wrappers.
Shared-resource mode remains the default and retains confirmed stand processes
across sessions. In shared-resource mode an inaccessible generic shell is a
conflict in the current or unknown session. GUI mode does not treat an
unattributed generic shell as confirmed desktop occupancy; actual DocView
runtimes and identifiable automation runners remain conflicts. This also avoids
the second refusal caused by explorer-launched PowerShell PID 14244 in SessionId
2, which the user subsequently terminated. The B native GUI inventory retains
foreign-session rows for ownership graph checks but classifies them as Other.
Known identity/descendant
exit checks and the global mutex are unchanged. The B change is delivered as a
small patch in A's post-merge tools because its original files are absent in A.

Product assemblies remain those built from exact 00a1dec. The validation checkout
has explicitly recorded guard/search-wrapper modifications; it is no longer a
fully clean source checkout and must not be described as unmodified automation.
The regression runs passed 17 existing A cases, 18 cross-session classifier cases
and 15 existing B cases, with zero remaining B regression children. Fresh GUI
results will be reported separately. Raw inventories and error records remain
in private TEMP evidence directories, not in Git.

The resumed external ProcessChurn initially completed normally with 74 retained
instances, but final identity proof failed with ConvertToFinalInvalidCastException.
Windows PowerShell emitted the parsed multi-identity JSON array as one pipeline
item; the array-expression reader then nested it. Normalizing the assigned
manifest fixes iteration while preserving all identity/exit checks. The isolated
20-case run includes both success for two absent identities and refusal for a
surviving second child. Existing A regressions remain 17/17 PASS. A fresh actual
ProcessChurn then completed with normal launcher exit0, no forced cleanup,
74 retained instances absent, and StandReleaseSuccess=true. Earlier failed
receipts remain private and unchanged. This is a validation-tool correction,
not a product or DB change.

The first UNC GUI attempt was interrupted by the external supervisor at a null
PowerShell PSBase.StartTime for an observed descendant, before completing the
scenario. Retained owned instances subsequently exited; no UNC PASS was claimed.
OwnedProcessIdentity.ps1 now reads handle, start time and executable through typed
.NET getters, preserving native exceptions instead of null adaptation. Live
unreadable identities still refuse admission/ownership proof. It does not change
processes, permissions, fixture writes, deadlines or GUI assertions. Exact tools
and per-case proof are reported separately from the earlier successful full run.

A typed .NET getter churn attempt itself exposed a Win32Exception. A diagnostic
attempt without a semantic change completed; it is retained as diagnosis rather
than treated as a correction. The final reader uses GetProcessTimes and
QueryFullProcessImageName against the same retained process handle, avoiding
module enumeration/startup adaptation. A fresh kernel-query churn completed
normally. The original native getter failure lacked a retained error code, so
its exact native cause is not asserted. Live unreadable state still fails closed.

The final UNC and combined GUI attempts refused the kernel reader with typed
Win32 AccessDenied (5); unchanged refusals were not retried. The successful
kernel-query ProcessChurn does not establish ownership of those unreadable GUI
descendants. Known retained instances exited, but both failed-run reusable-stand
receipts remain false.

The first child consistency snapshot failed because PageFacts called the
nonexistent SelectionPattern.GetCurrentSelection() method. The native pattern
itself was obtained; this was not an unsupported-pattern/provider refusal.
Local framework reflection confirms Current.GetSelection(). The ignored
snapshot initializer now changes this getter while retaining all selected
thumbnail/count, combo/footer/render assertions and deadlines. The failed
first receipt remains unchanged; the targeted fresh run is recorded in handoff.
The corrected snapshot passed one stable child-page2 observation: native combo,
selected thumbnail, footer and painted content agree before/after capture;
historical/current footer glyph hashes match. Child/root close normally, exit0,
own exit proof and StandReleaseSuccess=true. This different sequence does not
erase the separate first Demo normal-child-close failure.
