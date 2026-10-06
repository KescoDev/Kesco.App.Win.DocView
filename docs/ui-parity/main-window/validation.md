# B-UI-01-SHELL validation — 2026-10-06

Latest correction checkpoint: productecf8550 / final tested source7b2ad12.
Assigned MainWindow product content still matches477fc8b. See [correction results](../corrections.md)
and [73 curated actual PNGs/receipts](../evidence/b-ui-01-corrections-20261006/README.md).
Clean committed Release/state checks and24 rule regressions pass; normal demo
minimum and existing shell/FolderRules pass at cleanecf8550. Original resize/splitter
FAIL remain OPEN and were not rerun. Toolbar.Properties available-factory evidence
is BLOCKED by the unchanged synthetic stand admission guard returning0.
The prior local-only phase below later ended with published5d633ad; new corrections
remain local under the latest user no-push rule. Independent visual acceptance,
matched legacy runtime and higher native DPI remain blocked/pending.

Current exact source snapshot: `477fc8bf52c619718d22b29fe870a3f1e7c7014b`.
The initial evidence below belongs to
`9730f1e5150d80c703340c3a9cb81f14a426065d`; follow-up evidence is separated below.
Detached before reference: `5e0659429fadc45292d8128a9b2d7c3cf3956ae0`;
its assigned MainWindow blobs equal task baseline
`b2932ba0212052392787758ba763191a73214175`.
Source-based legacy pin:
`cda8bc4eb27e7c72189ed40781b1d10cbebf1537`; companion pins and scope are in
[comparison](comparison.md). Full legacy runtime/production acceptance is blocked.

Private evidence root: `%TEMP%\docview-b-ui-01-shell-20261006`.
All applications used synthetic demo data and private display/log profiles.
No user's layout profile was deleted or overwritten. Screenshots, binaries,
logs, raw TRX and private profiles are excluded from Git. The manifest contains
sanitized relative paths/hashes and inspected conclusions only.

## Existing regressions and supervised GUI

Focused `dotnet format 'Архив документов.sln' whitespace --no-restore --include <changed C# files>` and
the same command with `--verify-no-changes` passed before implementation commit.
`dotnet build 'Архив документов.sln' -c Release --no-restore --nologo -v quiet` passed with
zero warnings/errors. PowerShell parser and `git diff --check` passed.

```powershell
$evidence = "$env:TEMP\docview-b-ui-01-shell-20261006"
& tools/validation/combined/Invoke-CombinedGui.ps1 -ArtifactDirectory "$evidence\before" -Only shell,archive-demo,Catalog,Messages,WorkspaceDisplay
& tools/validation/combined/Invoke-CombinedGui.ps1 -ArtifactDirectory "$evidence\after" -Only shell,archive-demo,Catalog,Messages,WorkspaceDisplay,UiIcons,TypeLookup,SourceEditors,SourceSearch,SavedQueryTree,FolderCreate,FolderDelete,FolderRename,FolderMove,FolderRules,SharedFolders,Mvvm
dotnet test tests/DocView.Tests/DocView.Tests.csproj -c Release --no-build --filter 'FullyQualifiedName~WorkspaceDisplayTests|FullyQualifiedName~WorkspaceListTests|FullyQualifiedName~MvvmTests|FullyQualifiedName~MessageTests|FullyQualifiedName~CatalogViewModelTests|FullyQualifiedName~ArchitectureTests' --logger 'trx;LogFileName=shell-regressions.trx' --results-directory "$evidence\regressions" --nologo -v quiet
```

Before **5/5**, after **17/17** existing supervised GUI scenarios passed and
reported normal native exit0. The **63** focused portable regressions passed,
zero failures/skips. These overlap the initial dialog214 tests: do not sum them
as277 unique tests. Shared scripts/driver/assertions were unchanged. Existing
scenarios cover shell close, navigation, search/folders, message actions and
layout hide/placement/restoration; this is separate from native manual drag.

Combined receipts identify HEAD5e06594 with then-uncommitted assigned visual
changes. They are not clean-5e after binaries. Their application visual snapshot
matches9730f1e apart from its last decorative Properties image AutomationId
uniqueness correction (`Icon.Toolbar.Properties`) and an XML summary update.
No pixels, actions or command availability changed in that final correction.
The fresh `current-full-after-wait` and `native-splitter-current-after-wait` probes
used the final compiled implementation while HEAD was exactly9730f1e.
The manifest records current binary hashes as observations, never as retroactive
proof of earlier build identity.

## New finite visual probes and retained failures

The new `tools/validation/ui-parity/Test-ShellLayouts.ps1` delegates to the
unchanged independent supervisor: total300s, step35s; UI actions10s and state
waits20s. Cleanup checks owned process identity and affects only its own PID.
Native input uses the existing foreground/point ownership guards. The baseline
checkout uses its own supervisor/executable, with an untracked copy of the
harness whose only change defaults `BaselineShell` to true.

```powershell
& src/DocView.Presentation.Wpf/bin/ShellReferenceSource/tools/validation/ui-parity/Test-ShellLayouts.ps1 -ArtifactDirectory "$evidence\baseline-full-after-wait"
& src/DocView.Presentation.Wpf/bin/ShellReferenceSource/tools/validation/ui-parity/Test-ShellLayouts.ps1 -ArtifactDirectory "$evidence\native-splitter-baseline-after-wait"
& tools/validation/ui-parity/Test-ShellLayouts.ps1 -ArtifactDirectory "$evidence\native-splitter-current-after-wait"
& tools/validation/ui-parity/Test-ShellLayouts.ps1 -ArtifactDirectory "$evidence\current-full-after-wait"
```

| Run | Actual outcome |
| --- | --- |
| baseline-full-after-wait | Three groups passed: initial maximized toolbar; Properties unavailable in demo; normal/minimum toolbar order/no overlap. Failed repeated-maximize rectangle assertion; later drag/restore steps not reached |
| current-full-after-wait | Same three groups and same repeated-maximize failure. Normal/minimum/selected screenshots inspected. Whole scenario is FAIL, not three successful groups promoted to PASS |
| native-splitter-baseline-after-wait | Initial toolbar group passed; point ownership guard rejected native mouse action. No successful drag or persisted-fraction assertion |
| native-splitter-current-after-wait | Same ownership rejection. Max empty-selection screenshot inspected; no successful native drag |

Earlier private evidence is retained: `layouts-first` guessed profile argument;
`layouts-corrected` and `startup-probe` startup deadlines; `startup-retry` existing
Shell success; `layouts-retry` incorrect expectation of demo Properties enabled;
`layouts-demo-contract` unchanged fraction after its attempted drag;
`layouts-minimum-corrected` foreground rejection before sending Escape;
`layouts-final` repeated-maximize failure; `native-splitter-baseline` startup
deadline and `native-splitter-baseline-retry` point rejection. The corrected
test expectation follows the real missing demo factory; no shared assertion was
weakened. Collapsing the owned menu through UIA avoids requiring native Escape
for setup. The fraction result is not proof that baseline drag behavior is
broken: native baseline execution has not completed successfully.

The user requested waiting for foreign DocView processes. No foreign process
was closed. Read-only polling continued until all DocView processes disappeared
at14:39:47 UTC; subsequent probes ran sequentially. Another foreign process
appeared between scenarios, causing another wait until14:42:28 UTC. Later native
guard rejections were preserved without bypass; an empty DocView process list
does not prove every screen point is free of other windows.

## Visual limits and remaining work

Native DPI96 only. Geometry checkpoints retain command bounding rectangles,
order, visibility and enabled state, as **outer window** measurements. Equivalent
legacy runtime, client-area measurement/comparison and native120/144/192DPI
remain blocked. Actual inspected before/after states and popup capture limitation
are in the comparison/manifest; uninspected images are not labelled visual PASS.
Native drag/restore, repeated-maximize, nested content/message differences and
command/status mapping remain BUI-S01–S05. Final status REVIEW / partially BLOCKED.
The task remains unfinished until these gates are resolved and reviewed.

## Historical follow-up — local phase before publication5d633ad

The user explicitly asked to finish this coordinator task locally, defer push,
and leave the image viewing panel with A. No remote fetch/new task inspection,
push, embedded Content edit or owner behavior change was performed.

Current source477fc8b removes permanent toolbar borders using the same local
transparent/button treatment already used in the source-shaped WPF editor.
Commands, accessibility names, original artwork and existing capability rules
remain intact. Focused format/verify, parser and Release build pass with zero
warnings/errors. The previous63 portable regressions cover the unchanged
functional snapshot9730f1e; they were not relabelled as a new unit run at477fc8b.

```powershell
& tools/validation/combined/Invoke-CombinedGui.ps1 -ArtifactDirectory "$evidence\final-focused" -Only shell,archive-demo,Catalog,Messages,WorkspaceDisplay,UiIcons
& tools/validation/ui-parity/Test-ShellLayouts.ps1 -ArtifactDirectory "$evidence\messages-layout-current"
& src/DocView.Presentation.Wpf/bin/ShellReferenceSource/tools/validation/ui-parity/Test-ShellLayouts.ps1 -ArtifactDirectory "$evidence\messages-layout-baseline"
```

Final focused existing GUI **6/6 PASS**, all normal native exit0: Shell3.38s,
Archive9.02s, Catalog43.82s, Messages23.76s, UiIcons6.06s,
WorkspaceDisplay30.91s. These repeat part of the17 earlier scenarios; do not
add them as23 unique scenarios. Receipts identify pre-commit HEADef8b9af plus the
visual changes subsequently committed in477fc8b. The final application was built
at that pre-commit HEAD; no application source changed between build and commit.
Later report edits are metadata. Current binary/hash observations and final
source fingerprints are recorded separately from the initial manifest entries.

The new tool activates only the owned shell through the unchanged driver before
measuring/injecting splitter input. Original foreground/point guards remain.
Read-only GetWindowRect/GetClientRect/IsZoomed diagnostics distinguish actual
native state from UIA. Popup capture resolves a **separate owned HWND**, checks
its PID, then uses the existing scoped screenshot driver. No desktop-wide capture
or image fabrication is used.

| Follow-up run | Actual outcome and source |
| --- | --- |
| native-splitter-diagnostic-current | Initial9730f1e application; valid8×940 splitter rectangle, but target point unowned before activation; same guard failure preserved |
| native-splitter-activated-current | Initial9730f1e application; owned native80px drag actually executes; normal exit0; persisted fraction remains0.25, so original drag assertion FAIL |
| native-splitter-activated-baseline | Reference5e06594; identical executed drag/normal close and persisted fraction0.25; baseline behavior failure reproduced |
| layouts-native-diagnostics | Initial9730f1e; native failure state Normal720×430 confirms the rectangle assertion is not merely stale screenshot metadata |
| layouts-popup-current | Initial9730f1e; separate Document popup captured/inspected; re-fetching WindowPattern does not fix repeated-maximize failure |
| layouts-focused-current | Final477fc8b application snapshot; borderless toolbar normal/minimum inspected; owned focus does not fix repeated-maximize failure; original scenario remains FAIL |
| caption-maximize-current | Final477fc8b application snapshot; independent invocation of the owned caption Maximize button after UIA resize still fails original state/rectangle assertion; cause remains open |
| messages-layout-current | Final477fc8b; four check groups PASS; populated placements0/1/2, hidden and private profile reopen captured/inspected; native drag explicitly separate |
| messages-layout-baseline | Reference5e06594; same independent four groups PASS; matched fresh synthetic/profile states inspected, including separate Document popup |

Historical failed receipts and original assertions are retained. The two message
scenarios are independent successful checks, not a renamed successful version of
the failed unified resize/drag scenario. After actual activation, the native
splitter failure is now **OPEN_BASELINE_BEHAVIOR**, not just missing native input
evidence. Repairing resize/drag behavior remains outside B's visual-expression
permission. A-owned Content/MessagePane and command/status contracts remain open.

Actual inspected images total38, including the initial20. The new normal native
client is1016×491 within outer1032×530; maximized client1920×1009 within
outer1936×1048; minimum client704×391 within outer720×430. Higher native DPI and
matched legacy runtime remain unavailable. All owned test applications exited or
were cleaned by their finite supervisor; foreign processes were not affected.
