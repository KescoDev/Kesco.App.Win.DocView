# A-DEV-05 — workspace composition and display facts

Preimplementation analysis,07.10.2026; own branch codex/agent-a-development,
base b59db30289cd28f59a4a37297ad07cee44bb3c5b.
[Active package](../tasks/agent-a-desktop-completion-8h.md),
[stand lease](../tasks/desktop-night-coordination-2026-10-06.md).
A-DEV-04 is published with its exact785f8e8 full2169/GUI4 receipts; do not rerun
that gate for this presentation package. Coordinator merge790ca27 preserves all13
reviewed blobs exactly and compiles cleanly. Revision5 reserves31 B Views;
LegacyParityVisuals and CommandIcons remain immutable. Preserve unrelated root
DocumentEditingHostService.cs. No coordinator documents or B tools edits.

## Read source and existing facts

Legacy readonly cda8bc4: MainFormDialog.Designer1419–1456 establishes source command
groups; MainFormDialog7514–7526 adapts the common tools height and hides embedded
view tools,7625 controls view-tools visibility. DocumentImageEditorControl1003–1012
uses editable page combo/selection/Enter,1083–1102 orders thumbnail/previous/page/
next/zoom/rotate,2242–2255 maps PageUp/PageDown and Ctrl+B/Ctrl+N. Modern preview
already has independent First/Previous/Go/Next/Last/rotate/zoom/thumbnail commands,
transition cancellation, variant metadata, page budget and window-local scroll.
No operation can be removed merely to fit the source picture.

DocControl750–839: upper fixed whole section contains variants left and signatures
right; signatures are conditionally collapsed. Current modern variants top /
signatures bottom is not this composition. Preserve transferred typography/frames,
existing lazy signature activation, scrolling and rights commands; adjust their
placement and bounded measurement only. The document keeps useful space at minimum.

InfoStyle62–87 compares message DateField with grid.ImageTime, then current
employee and read flag: old/equal timestamps silver; newer unread other sender
MediumBlue, newer unread own default; newer read other CornflowerBlue, own DimGray.
MainFormDialog7951/8060 uses DocControl.ImageDate; DocControl3054 binds actual
selected variant CreateTime. Modern SelectedImage.SavedAt is already available;
ArchiveShell.OwnEmployeeId is the authorized own root identity, not selected owner.
SqlMessageReader20/63 already shifts message SentAt by local current UTC offset
whole hours, while SqlDocumentContentReader94 retains raw saved UTC timestamp.
No new SQL read/write is allowed. Core display facts must compare in that existing
time basis; no View can infer actor from sender/folder or substitute document date
for missing selected-image time. Electronic/missing image context requires explicit
unavailable neutral styling until a verified corresponding creation-time fact exists.

PropertiesDBDocDialog541–552/580–581: bounded creator/editor label, UsersURL link,
local display dd.MM.yyyy HH:mm:ss; absent/sentinel dates are not printed. Modern
Original.SavedBy/ModifiedBy/SavedAt/ModifiedAt and bounded labels are already loaded;
LocalAuditDate currently uses general format g and UTC-to-local conversion. Format
only can use explicit portable formatter; stored values/concurrency predicates stay
unchanged. Product UserDialog URL remains deferred. A local readonly audit card
can show only these existing ID/name/role/date facts and explicitly unavailable
contact/profile capability; no new directory/server/browser probe.

## One implementation block

1. Each DocumentContentSurface creates its own command band for its own preview.
   Host mode attaches the fresh previously-unparented band to that window's global
   tools area; it never moves one control across windows or stores global commands.
   Explicit DataContext and surface-owned closing/disposal preserve bindings,
   editing visibility and command cancellation. Main and child use that contract;
   default internal mode remains for existing support hosts. Page combo is editable,
   lazily indexed/recycled; selecting a page/Enter uses the same Go command.
   Retain all existing boundary controls and source page keyboard actions without
   stealing text entry/editor shortcuts or promoting unsupported write commands.
2. Upper content header arranges variants left / lazy signature pane right, with
   finite height/width and independent scroll; minimum preserves image viewport.
   Render context/variant switches retain existing selection, rights and subscriptions.
3. Add portable message display facts/state from already-authorized actor and actual
   selected image. Main/child producers update on context/variant/clear/close; rows
   remain readonly, page ownership unchanged, no marks/writes. Use exact legacy
   color rule only with trusted comparable facts. Source80-DIP sender column remains
   recognizable at normal size; narrow host stacks readable sender/time/body rather
   than splitting long words into arbitrary tiny columns. Pixel recycling/paging
   and unread emphasis remain. Full long text is reachable, selectable and inspectable.
4. Portable audit format/captured local-card command and owned WPF readonly card;
   use existing selection lifetime/close/cancel ownership. Preserve transferred
   metadata composition and bounded names, enable no browser/contact capabilities.
   Document intentional differences before implementation in legacy-divergences.
5. Finish all logic/UI before new focused tests/GUI. Intermediate build/format and
   existing risk tests allowed. Test page/command ownership, independent hosts,
   stale/cancelled context, known/unknown time/actor/color, audit format/missing/date
   and captured card/lifetime. New tools only workspace-composition; hold common
   Global\\DocView.AgentAB.StandLease atomically throughout GUI/SQL fixture and own
   process drainage. If busy continue code, never kill/alter another owner's input.
6. One connected main/child GUI batch: global tools/page selection/keys, variants/
   lazy signatures, three message placements and long rows, audit dates/local card,
   minimum/normal/maximized/manual restore, switch/cancel/close. Private screenshots,
   first failures and actual exits; no repeated old matrix or full suite for docs.
   Final docs/audits/agent-a-desktop-completion-handoff.md, source/test/report SHAs,
   returned31-view freeze/lease, exact completed/unavailable pieces, ready forms.
   Ordinary own-branch publication/remote verification then15min idle polls only.

## Gates

Implementation/validation completed07.10.2026 for the available presentation
scope; [exact handoff](../audits/agent-a-desktop-completion-handoff.md) separates
product/test/tool/report snapshots, first failures and remaining limitations.
No production/visual acceptance is implied. New portable tests and connected
leased Demo/SQL/SQL-child scenarios follow the completed logic/UI, as planned.

No main-window stand save/delete or native/master/merge/physical deletion,
DataAccess/Persistence/schema/RPC, production composition, B14/browser/new URL,
full-page-cache default, global helper/style/resource or B public-contract churn.
Preserve default maximized25/75, manual viewport intent and safety160/80/64.
S04/F06/cold-read stay open unless a specific reproduced changed-code cause is fixed.
No production/higher-DPI/matched-runtime acceptance inferred from stand evidence.
