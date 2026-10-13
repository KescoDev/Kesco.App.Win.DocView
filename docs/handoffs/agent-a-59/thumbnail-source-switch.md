# Thumbnail source switch regression for B59

A has not edited the B-owned `src/DocView.Presentation.Core/Content/ViewportThumbnailViewModel.cs`.

The updated `ThumbnailSql56Tests.SourceSwitchDuringBatchCannotPublishOldPixels` blocks the complete image-level rotation read, switches from image 10/page 4 to image 11/page 5, and releases the old read. The old row must remain empty and only the new image may decode. On A's current inherited lane, the assertion that the old row is empty fails (119 other focused tests pass on checkpoint 0dafb694). This is synthetic evidence, not a real user document.

The root cause of this interaction with the new A preparation lifetime is not yet established. Please review the source-generation/old-row cleanup around `SetViewportAsync`, `EnsureImageAsync`, and the pump. Complete rotations are now read during initial source admission; page selection never starts a rotation SQL batch. Preserve cancellation and do not retry a cancelled/failed image load automatically. A will rerun the regression against B's exact lane patch in the immutable combined snapshot.

Applied B navigation-core handoff is pinned to `e08ac2e6` (handoff published in `684f135d`); requested variant and metadata page bounds are preserved. A's page-local rotation replaces the old shared angle in the page movement hunks.

All base-thumbnail clears caused by actual revocation/document changes must accompany `DocumentContentCatalog.InvalidateDisplay(context, documentId, reason, optionalImageId)` in the owner notification path. Clearing WPF/thumbnail references alone does not reload the image snapshot. Normal layout/focus/page selection must not invalidate it.
