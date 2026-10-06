# B-UI-01-SHELL comparison — REVIEW / partially BLOCKED

The previously private38 actual shell PNGs are now explicitly curated in
[the repository bundle](../evidence/b-ui-01-corrections-20261006/README.md), together
with dialog pairs, a real before Found capture and corrected rule busy/chooser
evidence. Original attribution/limits remain. Product shell content is unchanged
from477fc8b; new sourceecf8550 only fixes rule enabled inheritance. The bundle is
published in B's branch at98afd3d; coordinator review remains pending. Its images
are [excluded from future integration trees](../integration-exclusions.md), with
immutable review links preserved. See [correction response](../corrections.md).

Current implementation snapshot: `477fc8bf52c619718d22b29fe870a3f1e7c7014b`;
initial shell snapshot: `9730f1e5150d80c703340c3a9cb81f14a426065d`.
The initial dialog checkpoint is preserved separately in [handoff](../handoff.md).
This report does not establish complete MainWindow visual parity or acceptance.
Legacy comparison is **SOURCE_REFERENCE_ONLY**: no matched legacy runtime was
available. Actual before/after WPF screenshots were inspected; their hashes,
state and precise source identities are in [the manifest](evidence-manifest.json).

## Source and scope

Legacy application pin `cda8bc4eb27e7c72189ed40781b1d10cbebf1537`:
`Forms/MainFormDialog.cs`, `.Designer.cs`, `.resx`, `.ru.resx`, and
`Grids/InfoGrid.cs` in `Kesco.App.Win.DocView`. The Designer's Flow toolbar and
NoBorderToolStripSystemRenderer are at lines1412–1414; runtime placement uses
`SetInfoPlace` (line5198), visibility uses `On_ShowMessage` (line1306).
Inherited `FreeDialog` reference is in `Kesco.Lib.Win.Win` at
`c745f94502d1e9129b499b00e6842abab8ee1d1a`.
Embedded `Controls/DocControl.cs/.resx/.ru.resx` is in
`Kesco.Lib.Win.Document` at `cde65781b44a50b6abeef150baec2e23688e6cbd`;
its runtime variant list, signature panel and conversation tree matter beyond
the MainForm Designer. Sources were read without modifying legacy.

The assigned shell baseline is `b2932ba0212052392787758ba763191a73214175`.
The detached reference checkout at `5e0659429fadc45292d8128a9b2d7c3cf3956ae0`
has the same four MainWindow blobs. B changed only visual expressions in
MainWindow.cs, MainWindow.Layout.cs and MainWindow.DocumentMenu.cs;
MainWindow.Display.cs is unchanged. The local helper's summary was updated.
Other partials, embedded controls, command factories and common resources remain
A-owned. No handlers, bindings, command registrations, capabilities, layout
settings fields, persistence or SQL paths were changed.

## Region and command map

| Region | Source / previous WPF | Current result and remaining disposition |
| --- | --- | --- |
| Menu and frame | Source system background and inherited compact font; WPF previously used default typography | Explicit local Microsoft Sans Serif11 DIP and system background; existing menu captions/order retained. WPF theme/frame differences remain REVIEW, not an approved exception |
| Main toolbar | Source Flow groups and separators; old WPF30px ToolBar with blue overflow chrome | Compact wrapping system-background panel, original icons/tooltips and existing commands. Search / Properties / Refresh–Grouping–Filter / Messages / Send / Links–Catalog–Work / Undo–Redo. Existing menu Properties command is borrowed once; no extra registration or handler. Permanent button borders removed; transparent backgrounds preserve system hover/focus treatment. Native96 screenshot inspected; other theme/DPI rendering remains unaccepted |
| Toolbar completeness | Source has window, scan, save, print, export and additional image commands | Unsupported commands are not fabricated or enabled. Existing menu routes retained. Missing main-toolbar counterparts/artwork need A/coordinator disposition, BUI-S03 |
| Folder tree / document list | Source tree above messages/list;183px tree,8px splitter,48px initial message track | Existing layout/default tracks preserved. Virtualized list and paged navigation retained; pager glyph buttons now27×23. At old720×350 the document grid disappeared; new minimum720×430 retains a visible row/header and pager. This is a size correction, not an assertion that all nested content is unclipped |
| Main document split | Source resource309px left,8px splitter/right | **DIV-052** remains maximized initially and25/75; no309px restoration. Persist/restore and user settings unchanged. Explicit owned activation resolves the earlier input guard failures. Actual80px native drag completes in reference and current, but left fraction stays0.25; confirmed baseline behavior issue BUI-S05 remains open |
| Messages | Source InfoGrid moves between list, side and bottom through runtime composition | Existing placement0/1/2 and hide behavior passed WorkspaceDisplay. All three before/after layouts inspected. Embedded MessagePane paging row consumes space in48px track; sender/date/body clipping remains visible at minimum and in some populated states. Exact A-owned correction request BUI-S02 |
| Document region | Source variantList / signDocumentPanel / conversationTree / image tools | Current content tabs, textual page toolbar, thumbnail lane and preview differ. Actual synthetic image rendered and selected document state inspected; no production image or electronic/signature parity claim. A-owned scope request BUI-S01 |
| Status | Source multiple status panels | Existing observable status, cancellation/error affordances retained. Count/page/time panel mapping remains a contract question, BUI-S03; no invented timer/state |
| Repeated maximize | Transform.Resize followed by WindowPattern.Maximize | Detached reference and current fail the same20s rectangle assertion. Current native diagnostic remains Normal720×430; re-fetching the pattern, activating the owner, and a separate caption-button invocation do not resolve it. Baseline failure is confirmed; application versus automation cause remains unknown. BUI-S04 needs owner investigation |

## Actually inspected states

Russian native96DPI: maximized Work with empty selection and selected synthetic
document1001; normal1032×530; old minimum720×350 versus current720×430;
Catalog/person/type with document1002; Found/saved-query results; message
placements0/1/2. Catalog before/after has the same synthetic selection/route and
dimensions; transient focus and message timing differ. WorkspaceDisplay uses its
own reordered-column/sort profile, so it is compared only with its matching
before run, not the fresh-profile native probes.

Geometry reports describe **outer window rectangles**, not legacy client areas.
Maximized observed outer size is1936×1048, normal1032×530. The legacy resource
client area1016×490 is a source fact, not a measured equivalent runtime capture.
The older screenshots named `document-menu.png` capture the owning window,
excluding the separate popup HWND: their filenames do not prove popup inspection.
Separate owned `document-menu-popup.png` screenshots were subsequently captured
and actually inspected in both `messages-layout-baseline` and
`messages-layout-current`. Existing disabled demo Properties reflects the missing SQL-backed
factory, not a functional regression or evidence of production enablement.

New native measurements distinguish outer/client dimensions: normal1032×530 has
client1016×491; maximized1936×1048 has client1920×1009; minimum720×430 has
client704×391. They do not supply a matched legacy runtime. Fresh selected1001
message placements0/1/2, hidden and restored-hidden profiles were captured and
inspected in both reference and current; both independent scenarios pass while
retaining the visible A-owned message wrapping/clipping differences.

## Evidence index

Paths below are relative to the private root in validation. App/Document pins
are the exact legacy pins listed above; all legacy screenshot entries are
BLOCKED because runtime evidence was not obtained.

| Area | Legacy source / pin | Actual legacy screenshot | Before WPF screenshot | Current WPF screenshot | Difference / change | Final evidence | Status |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Frame/toolbar | MainFormDialog Designer/resx; App pin | BLOCKED | native-splitter-baseline-after-wait/work-maximized-empty-selection.png | layouts-focused-current/work-maximized-empty-selection.png | Compact font, flow groups, system background, borderless buttons | Final six existing GUI pass; inspected image and toolbar geometry | REVIEW_SOURCE_REFERENCE_ONLY |
| Document menu | MainFormDialog Designer/ru.resx; App pin | BLOCKED | messages-layout-baseline/document-menu-popup.png | messages-layout-current/document-menu-popup.png | Existing command order/availability retained; popup appearance now inspected | Separate PID-validated popup capture, not owner-only PNG | REVIEW_SOURCE_REFERENCE_ONLY |
| Tree/list minimum | MainFormDialog resx; App pin | BLOCKED | baseline-full-after-wait/work-minimum.png | layouts-focused-current/work-minimum.png | Old350px minimum hides list;430px retains grid/pager | Actual native minimum measurements and inspected pair | REVIEW_SOURCE_REFERENCE_ONLY |
| Messages0/1/2/hidden | SetInfoPlace/On_ShowMessage and InfoGrid; App pin | BLOCKED | messages-layout-baseline/messages-{0,1,2,hidden}.png | messages-layout-current/messages-{0,1,2,hidden}.png | Existing placements retained; embedded text wrapping/clipping remains | Both independent layout/profile scenarios pass; all listed images inspected | REVIEW; BUI-S02 OPEN |
| Profile reopen | MainFormDialog runtime layout settings; App pin | BLOCKED | messages-layout-baseline/restored-profile.png | messages-layout-current/restored-profile.png | Hidden setting restores on fresh process | Profile fields asserted and actual reopen screenshots inspected | REVIEW_SOURCE_REFERENCE_ONLY |
| Manual document split | MainFormDialog split composition; App pin | BLOCKED | native-splitter-activated-baseline/manual-splitter.png | native-splitter-activated-current/manual-splitter.png | Both native drags execute but fail to change fraction | Both normal exit0, persisted fraction0.25; original assertions fail | BUI-S05 OPEN_BASELINE_BEHAVIOR |
| Image/electronic/variant controls | DocControl; Document pin; DocumentImageEditorControl at8e6c4548e66ddbacf6d53a8b7fdf020c3d6f46a2 | BLOCKED | before/Catalog/artifacts/catalog-person-type.png | after/Catalog/artifacts/catalog-person-type.png | Tabs and long text buttons still differ; no embedded edits | Source/runtime comparison request BUI-S01; user retains A ownership | BLOCKED_OWNER_SCOPE |
| Status/unsupported toolbar commands | MainFormDialog Designer/runtime; App pin | BLOCKED | baseline-full-after-wait/work-normal.png | layouts-focused-current/work-normal.png | Existing safe state retained; missing panel/command mappings require owner | BUI-S03 exact contract request | BLOCKED_CONTRACT |

The user's explicit follow-up keeps the image panel with A: B must not edit it.
`DocumentImageEditorControl.cs:999–1016` uses icon Previous/Next buttons with
tooltips; `Tools/ControlExtensions.cs:128` applies borderless button styling.
Current `Content/DocumentContentSurface.cs:143` constructs icon **plus caption**,
explaining the reported long text buttons. This is a precise BUI-S01 finding,
not permission to modify Content/CommandIcons or suppress supported commands.

## Acceptance gates

Resolve BUI-S01–S05, review WPF toolbar/theme details and obtain equivalent legacy
runtime/client-area evidence. Native125/150/200% DPI and long-caption coverage
remain BLOCKED without matching authorized stand setup. Functional green tests
do not dispose of those visual differences. No new DIV or agent-selected
exception is presented as user approval. Final status is REVIEW / partially
BLOCKED; coordinator acceptance remains outstanding.
