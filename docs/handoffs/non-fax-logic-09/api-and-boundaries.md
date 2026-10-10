# A-LOGIC-COMPLETION-09: exact handoff to B and coordinator

Product `61934475dd3836a35d1731d73b42c8527730825b`, tree `cf8ed80d49dd969cebeb21cbcea8ef131b435a50`. All patches here are **unapplied**. Do not merge a moving A/B ref. `patch-pins.json` records the exact baseline blob of each file. Reconcile changed B blobs rather than overwriting B's visual work. No canonical registry or protected host source was edited.

The three MainWindow business handlers are implemented and exercised through the actual owned MainWindow with controlled factories. B must bind their menu entries in `MainWindow.Layout.cs`; `main-menu.patch` is the minimal source patch. It adds scanner-to-current-document, reset columns and Help; `main-help-key.patch` adds the observed per-window F1 route in B-owned MainWindow.cs (actual OS/global keyboard acceptance remains separate). The scanner factory captures original origin/document before its target read. Its current native target contract supports an unsigned existing **image-backed** document. Do not claim imageless scanning is implemented. Help uses original Documents `URLs.КодURL=1`, separate from automatic news/code2/ShowNews. Reset columns resets all non-fax saved profiles through the existing preference queue; it does not reset unrelated layout/link preferences or mutate SQL settings.

`DocumentEditorViewModel.FitSelectionCommand` accepts the existing `EditorCropIntent`. It requires a current page/revision and measured viewport; it changes this view's zoom/scroll only. `selection-menu.patch` contains the captured-context binding for this command. Its remaining additions depend on the selection-output constructor patches below; apply the seven patches as one reviewed bundle, or isolate the single zoom entry.

Fragment output uses:

```csharp
EditorArchiveCopyCapture expected = editor.CaptureArchiveCopy(false); // before every await
DocumentSaveSelection choice = new(editor.State!.Graph.Format,
    [fragment.Page], [], Fragment: fragment.SourceBounds);
await nativeSave.ShowSelectionAsync(owner, editor, expected, choice, token);
```

The expected capture binds the exact editor owner/draft/key/revision/local page selection. Native actor and access reads cannot replace that intent. `CaptureArchiveSelection` then validates stable page IDs, fragment/source coordinates and current graph. Fragment preparation uses the existing sole-consumer queue and archive NewDocument flow. No graph crop, dirty checkpoint or source overwrite is performed. The actual owned native fragment entry is tested; the **registered fragment UI route remains unconnected until integration**.

`DocumentEditingRuntime.ConfigureNativeSelectionSave` is configured in Program and `CreateSelectionSaveAction` exposes the typed delegate. The optional parameter appended by `selection-surface-api.patch` and `selection-window-api.patch` preserves all existing callers. `selection-window-composition-A.patch` and `selection-embedded-composition-A.patch` are the A-side constructor composition changes that cannot compile until B's constructors exist; they are deliberately not applied independently. The window closure is resolved at invocation, not before window construction. Existing `Local`/`ViewAction` owns cancellation and captured menu revision; preserve the native entry join on close.

Apply-check the full bundle against these exact baselines before review. These patches have not been built/applied as integrated product and do not prove menu clicks. B owns captions, UiTextCatalog/localization and visual/UIA parity. New captions include Help, scanner-add, reset-columns, selection zoom and fragment save. No fax caption or new visual root is requested.

**SavePart remains a real implementation gap.** Portable `CaptureArchiveSelection`/`CaptureArchiveSubset` resolves the chooser's captured stable IDs and retains the explicit remainder flag. Native preparation has no `DocumentSaveRemainders` owner; the stand does. Native `ShowSelectionAsync` therefore refuses `RetainPageRemainder=true` synchronously, before actor/access/archive discovery. Do not wire an enabled native SavePart action to this entry. Required A work is native owned remainder retention/review/restart/cleanup composition; B supplies the existing chooser/remainder view binding after that contract exists. ADR0007 source-remainder overwrite remains disabled, even after retention is connected. Do not silently discard the retained output or recapture page numbers against a reordered graph.

Other exact code gaps are in the closure ledger: crop-to-stamp **catalog maintenance**, rather than placement, and an imageless native scanner target without a placeholder image ID. Original callback ReprintArgs and full multi-form PrintDoc acceptance are separate source/device gates, not established by the recording receipt-based print consumer.

Recovery adds optional `DocumentSaveJournalEntry.AbortIssue` without changing the positional constructor or result outcome. New readers accept historical Aborted records without the field and return None; existing safe reasons survive restart and cleanup unchanged. Do not backfill a guessed reason. A pre-change strict reader may reject a new record containing the field: downgrade of such journals is not claimed compatible. No raw path, source metadata, actor/DB secret or exception text is stored in AbortIssue.
