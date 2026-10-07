# B-UI-01 — correction response to coordinator8bd0c3c

Status: **READY_FOR_REVIEW / SHELL_PARTIALLY_BLOCKED**, not full visual acceptance.
Follow-up coordinator3d24fb9 changes evidence integration rules only; see the
[exact exclusion handoff](integration-exclusions.md). Original PNGs remain at
report snapshot9d00a6 and review links now use immutable commit/path URLs.
Last published source477fc8b, reportd350f56 and merge5d633ad are preserved.
Latest coordinator source8bd0c3c was incorporated by fast-forward. New work is
first saved locally under the user AGENTS no-push rule. The subsequent explicit
user instruction authorizes ordinary publication only to `codex/agent-b-legacy-ui`.
Report/evidence snapshot is9d00a6470a7f5e92ef61c0bdb134639611c61c76.
No next batch or A-owned image
toolbar edit was undertaken.

## BUI-R01 — inherited enabled state restored

Production change: `Folders/FolderRuleEditorWindow.cs`, ecf855038a8e9feff814cbf0a724a796c9a9fb83.
The name section returns inside `heading`. A local spanning Grid with shared
Auto rows aligns its name/direction children with the sibling condition scroller
and explanation. Root child order still puts heading/name/direction before
Save/Cancel and conditions. This removes the added cross-container IsEnabled
binding; no replacement binding, state synchronizer or handler is introduced.
Render, lifetime, cancellation, typed draft fields and all callbacks remain intact.

Actual native Tab sequence, independently observed before and after correction:
Name → Received → Sent → Save → Cancel → SenderId condition. The first test
incorrectly expected Received → Save; the retained baseline diagnostic records
Sent. The test expectation was corrected to the measured baseline, without any
product keyboard change.

The private probe loads the real committed internal View by reflection and
supplies public synthetic dependencies. A cancellable reader barrier holds
`FolderRulesViewModel.LoadAsync` busy; existing Render disables both name and
direction through the original ancestor. Real LookupWindow is opened by the
existing chooser button. Save/conditions disable; Cancel keeps its original
enabled policy; chooser cancellation drains and restores the name. These are
real view/controller checks in a test host, separately labelled from full demo
and external legacy employee selection. No production state is injected or
private product field changed.

Tool snapshot7b2ad12ea6b607ad89b6a51b4a496a4df3a66183 adds measured GetClientRect
and finish time. Native96 rule client is624×511; captured frame is640×550.
The normal demo minimum screenshot is630×460 outer; its native client was not
recorded by the older runner and is not inferred from PNG dimensions.
The name/Save/Cancel remain visible below the bounded scrolling conditions.

## Focused checks and provenance

| Check | Source and outcome |
| --- | --- |
| Corrected product Release build + state probe | clean tracked source7b2ad12; PASS; normal native exit0, PID14148/session11; exact app/helper hashes and UTC in `receipts/final-states.json` |
| Before-correction state probe | product5e06594 in detached worktree; untracked copy of committed ecf8550 probe; PASS, exit0, PID12372/session11; no reference product modifications |
| Existing shell / FolderRules | clean sourceecf8550; both normal exit0;4.16/16.33s; assertion scripts unchanged; shell is startup smoke only, not admitted Properties factory proof |
| Normal demo minimum/name/save/apply | clean sourceecf8550; PASS after one retained initial20s startup failure; native Tab and original checks preserved |
| Existing rule portable regressions | clean source7b2ad12;24 PASS/0 FAIL/0 skipped; overlap prior214, not added as unique tests |
| Formatting/parsing | focused product and probe whitespace format + verify, both PowerShell parsers and Git diff check pass |

All screenshots listed in [the curated index](evidence/b-ui-01-corrections-20261006/README.md)
were viewed individually by B. The bundle retains original PNG bytes/hashes;
there are no PNG text/EXIF chunks. Every caption/message/person/document in the
selected images is an explicit synthetic fixture. Old dirty-tree provenance
and missing historical binary hashes are retained, never retroactively promoted
to clean committed runs. Raw stdout/stderr, profiles and TRX remain private.

New fixture setup failures are retained: executable outside checkout correctly
rejected by the driver; test expected-ID variable shadowing; incorrect native
Tab expectation and its baseline diagnostic. The corrected fixture runs do not
erase those failures. A normal product startup also failed its unchanged20s
deadline; subsequent normal success leaves the cause unknown. No timeout or
existing assertion was weakened. Own process trees alone were cleaned up.

## Remaining evidence gates

Toolbar.Properties reuses the existing Menu.Properties command without a second
registration. Enabled/disabled equivalence with an available properties factory,
selection clearing, busy/dialog and keyboard is **BLOCKED_STAND_GUARD**.
The read-only admission predicate from tools/Test-DocViewProperties.ps1:25–34
returned0. The safe receipt records it; the Properties application was not
launched after rejection. No fixture reseed, DDL, schema/column introspection,
command/factory or guard changes were attempted. Existing disabled demo proof
does not cover the available-factory contract.

No admitted matching legacy GUI run or native125/150/200% monitor/setup is available.
The follow-up read-only inventory found legacy `bin/Debug/DocView.exe` and its
direct non-framework managed DLLs. .NET Framework release533320, Visual Studio
and the4.7.2 targeting pack are present. The executable has not been matched to
the pinned source or launched for parity. Current-user `Software\Kesco` lacks
all four startup connection options: DS_user, DS_doc, DS_person, DS_buh, in both
registry views. This is a configuration admission gap, not evidence of a missing
.NET runtime. No values were printed or written and no legacy application/DB
connection was started. See `receipts/legacy-runtime-inventory.json`.
Before/after WPF images and source Designer/resx comparisons remain
SOURCE_REFERENCE_ONLY. Coordinator has not independently reviewed these images;
the user subsequently authorized publication of this bundle with B's own branch.

## Exact owner-transfer request — S04/S05, not an ownership release

B is ready to freeze the following files at the recorded7b2ad12 Git blobs in
`source-fingerprints.json`. Their product content is unchanged from477fc8b.
Coordinator must explicitly transfer exact files/behavior before A edits them.
No behavioral repair was made by B and no shared tests/driver guards were altered.

| ID | Exact blocks/files and state | Requested owner work |
| --- | --- | --- |
| S04 | `MainWindow/MainWindow.cs`: sizing/maximized constructor around94–139, Activated/Deactivated/StateChanged at322–324, OnClosing at731 onward; Layout.cs visual tracks and Display.cs restore also affect the repro. `Test-ShellLayouts.ps1`: normal→Transform.Resize(minimum)→WindowPattern.Maximized/caption probe | Investigate application versus UIA/provider. Baseline5e06594 and current both failed the strict repeated-maximize/native rectangle assertion; current remains Normal720×430. Lifecycle/root cause is not established. Reacquisition/focus/caption attempts already failed. Freeze MainWindow.cs, Layout.cs, Display.cs before any needed owner change; no further identical retry |
| S05 | `MainWindow.Layout.cs`: body tracks0–4/DocumentSplitter at76–97; AddSplitter at102–114 uses PreviousAndNext and DragCompleted→CaptureLayout. `MainWindow.Display.cs`: InitializeDisplayAsync at56–67 and CaptureLayout at105–119 | Main document splitter in track1 targets adjacent track2 (hidden side-message width0), while document track4 participates in persisted fraction. This source risk is a hypothesis, not independently proven diagnosis. Actual owned80px input executed before/current, but fraction remained0.25. Freeze Layout.cs and Display.cs, preserve DIV-052 defaults/user profiles, then repair and test drag/persist/reopen with messages0/1/2/hidden |

Accessible retained failure receipts are under the curated bundle's `receipts/`:
baseline/current full-resize, final focused resize and both activated splitter
runs. Hashes link each sanitized receipt to its untouched original private
result. The historical shell manifest retains binary/source/geometry/session
evidence where captured. No successful independent message run closes S04/S05.

S01 image/thumbnail/signature/conversation controls, S02 MessagePane clipping and
S03 missing complete command/artwork/status contracts remain concrete A-owned
requests in [the blocker list](functional-blockers-for-a.md). F06 SharedAccess
readiness also remains OPEN; retries never count as its repair. Forty reservations
remain in force, accepted source/coordination state/whitelist are not changed by B.
