# B12 — выбор и move/resize заметок до WPF visual

Дополнение [annotations assignment](document-annotations-assignment.md).
Legacy CP1251 `DocumentImageEditorControl.TrySelectTiffAnnotationOrStamp`
3699–3800, `StartMoveOrThenFragmentSelect` 3639–3700,
`MoveOrRisizeExtraObject` 3890–3983 и `FinishMovingOrFragmentSelecting`:
reverse layer order, source rectangle hit, hidden groups ignored, nearest one
edge within max(10, min(width,height)/100) source pixels, tie order left/right/
top/bottom, move/resize bounded original page with minimum one pixel. Source
updates model/paint on mouse moves and holds timer/global drag state. Generic
DB stamp movement remains product-disabled and is not this note workflow.

Решение до реализации: [DIV-108](../legacy-divergences.md#div-108--жест-заметки-одна-ревизия-и-одна-операция-при-отпускании).

1. Portable owned interaction model borrows `DocumentEditorViewModel`; serialized
   presentation context, no WPF/native/IO/tasks/timer or pixel copies. Cached
   bounded metadata hit projection rebuilds only on frame/page/inspection/filter
   identity changes; pointer hit iteration is at most the admitted 4096 layers,
   no repeated sorting. Back-to-front order reversed, source half-open rectangle
   matching. Unknown geometry cannot be guessed; read-only known bounds can be
   selected but do not enable drag/edit. Current annotation filter applies.
2. Captured normalized displayed page point uses exact frame/page transform to
   source units; viewport adapter removes DIP/zoom/scroll only. Legacy edge test
   in pixel units for raster; PDF uses the existing metadata-only legacy grid
   `StampGeometry.PdfPageSpace` for tolerances/minimum edge distance. Source
   border identity is independent of later transformed cursor direction.
3. Begin selects current visible mark, captures page/frame/revision/mark/initial
   bounds/source anchor. CanEdit and current-authorized inspected frame required.
   Only editable bounds wholly inside original source permit drag. No shared
   graph/style/group/index/content/dirty/undo change on Begin/Update/Cancel.
4. Update computes absolute offset from captured anchor. Raster rounds offset
   to nearest pixel (away from zero at ties), avoiding per-event accumulated
   truncation; PDF preserves fractions. Move preserves size; resize changes
   only one chosen source edge and keeps opposite edge. Full original bounds
   enforced, minimum one source-grid pixel (or existing smaller PDF width),
   invalid/nonfinite input cancels, not a guessed rectangle.
5. Preview exposes candidate source and transformed displayed bounds as a
   temporary outline. It does not regenerate all page pixels on mousemove.
   End retains a revision-bound `EditorAnnotationMove` only for a meaningful
   difference; View submits through the existing observed async command once.
   Application rechecks revision/authority; one whole-action undo and preserved
   author/style/index. Click/no-op creates no history. Esc/unexpected capture
   loss cancels; normal release after End retains the intent until dispatch.
6. Frame/page/inspection/filter/selected mark/revocation/close invalidates the
   capture. Busy invalidates an active drag, not a completed current intent.
   Model disposal detaches its listener, never disposes borrowed editor/pixels.
   Style dialogs/new notes remain the existing captured intent path; this does
   not provide a fake archive Save or production stamp move.

После всей B12 logic/visual: overlap/order/half-open/filter/read-only, all D4/
nonzero crop, each edge/ties/tiny notes/full-source boundaries, raster subpixel
accumulation and PDF fractions, busy/revision/frame/selection/inspection changes,
undo/redo/group/style preservation, finite GUI move/resize/Esc/capture loss for
PDF/TIF. No new tests/GUI until that phase.

Logic foundation реализована в `EditorAnnotationInteractionViewModel`: bounded
metadata projection, source/display edge mapping, captured absolute drag,
transient outline, End intent и lifetime invalidation. Focused format/verify,
Release build 0 warnings/errors и четыре существующих ArchitectureTests PASS.
WPF adapter и новый gesture/service/GUI corpus ещё не подключены/не выполнены;
B12 InProgress, это не complete note-management parity.
