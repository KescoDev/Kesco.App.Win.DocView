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
across sessions. An inaccessible generic shell is a conflict only in the current
or unknown session. The B native GUI inventory retains foreign-session rows for
ownership graph checks but classifies them as Other. Known identity/descendant
exit checks and the global mutex are unchanged. The B change is delivered as a
small patch in A's post-merge tools because its original files are absent in A.

Product assemblies remain those built from exact 00a1dec. The validation checkout
has explicitly recorded guard/search-wrapper modifications; it is no longer a
fully clean source checkout and must not be described as unmodified automation.
The regression runs passed 17 existing A cases, 15 cross-session classifier cases
and 15 existing B cases, with zero remaining B regression children. Fresh GUI
results will be reported separately. Raw inventories and error records remain
in private TEMP evidence directories, not in Git.
