# B-UI-01-SHELL comparison — REVIEW / partially BLOCKED

Implementation snapshot: `9730f1e5150d80c703340c3a9cb81f14a426065d`.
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
| Main toolbar | Source Flow groups and separators; old WPF30px ToolBar with blue overflow chrome | Compact wrapping system-background panel, original icons/tooltips and existing commands. Search / Properties / Refresh–Grouping–Filter / Messages / Send / Links–Catalog–Work / Undo–Redo. Existing menu Properties command is borrowed once; no extra registration or handler. Standard WPF button borders still differ from source renderer: open review detail |
| Toolbar completeness | Source has window, scan, save, print, export and additional image commands | Unsupported commands are not fabricated or enabled. Existing menu routes retained. Missing main-toolbar counterparts/artwork need A/coordinator disposition, BUI-S03 |
| Folder tree / document list | Source tree above messages/list;183px tree,8px splitter,48px initial message track | Existing layout/default tracks preserved. Virtualized list and paged navigation retained; pager glyph buttons now27×23. At old720×350 the document grid disappeared; new minimum720×430 retains a visible row/header and pager. This is a size correction, not an assertion that all nested content is unclipped |
| Main document split | Source resource309px left,8px splitter/right | **DIV-052** remains maximized initially and25/75; no309px restoration. Persist/restore and user settings unchanged. Native drag/restore remains unverified: guards rejected input in both reference and current probes, BUI-S05 |
| Messages | Source InfoGrid moves between list, side and bottom through runtime composition | Existing placement0/1/2 and hide behavior passed WorkspaceDisplay. All three before/after layouts inspected. Embedded MessagePane paging row consumes space in48px track; sender/date/body clipping remains visible at minimum and in some populated states. Exact A-owned correction request BUI-S02 |
| Document region | Source variantList / signDocumentPanel / conversationTree / image tools | Current content tabs, textual page toolbar, thumbnail lane and preview differ. Actual synthetic image rendered and selected document state inspected; no production image or electronic/signature parity claim. A-owned scope request BUI-S01 |
| Status | Source multiple status panels | Existing observable status, cancellation/error affordances retained. Count/page/time panel mapping remains a contract question, BUI-S03; no invented timer/state |
| Repeated maximize | Transform.Resize followed by WindowPattern.Maximize | Both detached reference and exact current snapshot fail the same20s rectangle assertion. This proves the observed baseline failure, not whether its cause is WPF, automation or application behavior. BUI-S04 needs investigation outside visual expressions |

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
The screenshots named `document-menu.png` capture the owning window, excluding
the separate popup HWND: their filenames do not prove menu popup inspection.
Menu command availability was checked through UIA; actual popup visual capture
is pending. Existing disabled demo Properties reflects the missing SQL-backed
factory, not a functional regression or evidence of production enablement.

## Acceptance gates

Resolve BUI-S01–S05, review WPF toolbar/theme details and obtain equivalent legacy
runtime/client-area evidence. Native125/150/200% DPI and long-caption coverage
remain BLOCKED without matching authorized stand setup. Functional green tests
do not dispose of those visual differences. No new DIV or agent-selected
exception is presented as user approval. Final status is REVIEW / partially
BLOCKED; coordinator acceptance remains outstanding.
