# UI unification — reserved source and user additions

## UI-THUMB-EMPTY — explicit user request

User: hide the thumbnail strip when no selected document contains images, as in legacy. A identified `src/DocView.Presentation.Wpf/DocumentEditor/DocumentEditorSurface.cs`: `thumbnailColumn` starts at 150 DIP; splitter at 5; `ChangeThumbnailVisibility` currently checks only `show.IsChecked`; `Refresh` does not reconcile visibility with the current image context. These are B-reserved files, so A requested implementation by B in coordination issue #3, without competing source writes.

Required result: thumbnail lane AND splitter collapsed, both columns zero when selection has no current image/page document. Image context returning restores the remembered width only if the explicit user toggle remains ON. Empty context must not overwrite the remembered width with zero or turn the user's toggle back on. Do not use the count of already rendered thumbnail bitmaps: lazy load is not absence of images. Keep valid previous frame while loading another image if that is the accepted viewport transition contract; selection cleared/non-image selection must be distinguished from pending decode.

Available state seam for B: `DocumentEditorViewModel.State`, `Pages`, `ActivePage`, coupled to shell's selected image context/clear lifecycle. The predicate must represent that actual context, not merely a stale previous page. Legacy source: `DocumentImageEditorControl.IsButtonShowThumbnailsOn` preserves the user toggle and collapses `splitContainerPage.Panel1`; shell/DocControl controls image editor visibility for document kind. A must not infer the whole empty-selection behavior from the toggle setter alone.

Acceptance: startup empty; image → clear; image → document without images; back to image; toggle OFF across both transitions; two independent windows. Assert zero consumed lane/splitter width in empty contexts and retained selection/scroll/viewport no stale callback. Need exact B source SHA and evidence before marking this user addition closed.

Status: OPEN, implementation/evidence from B not received. Coordination: https://github.com/KescoDev/Kesco.App.Win.DocView/issues/3#issuecomment-6065437091 . This package does not implement this user addition.

## UI-FAX-DISPLAY — functional display mapping follow-up

`Fax/FaxWindow.cs` table renders existing bound status codes (0/-1 in synthetic cases), boolean `False`, and a culture-dependent date. The layout fix deliberately preserves those bindings. Functional owner should establish a source-backed mapping using legacy `FaxItem/FaxPropertyEdiorControl.Designer.cs` and `PropertiesDialogs/PropertiesFaxDialog.cs`, then expose localized display values without changing the raw workflow status. Do not guess labels from integer values. Verify incoming/outgoing/unknown states, false/true, ru-RU dates and retain sort/selection keys. No new mapping is claimed in this visual-only package.

## Reserved surfaces and verification gaps

The inventory explicitly marks MainWindow/editor/save/output/electronic-form/web-picker and host/OS dialogs as source inventory only. No indirect helper application or global styling was used. A has not established further concrete layout defects in those moving B-owned roots; their current native runtime acceptance remains with the owner. Mail HTML editing behavior is unchanged and is not presented as legacy rich-text parity.

Native high-DPI 125/150/200% checks and paired legacy runtime remain unverified. These require suitable test monitors/context and legacy launch configuration, not a change to another user's desktop. Existing minimum-size captures and supplementary raster files do not close these gaps.
