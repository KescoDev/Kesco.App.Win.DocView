# A59 image display lifecycle / interface freeze

Base: `fd760120c6afad7bb652ffc37ae04d957e84e9d0`. A owns Application Content/Signatures, content/signature SQL, PreviewViewModel and editor partials except the protected host. B owns WPF and thumbnail lane. This is the implementation contract, not a claim of completed validation.

## Display loading and navigation

Keep existing public catalog render APIs and PreviewViewModel navigation APIs compatible. A adds an explicitly prepared image display snapshot to DocumentContentCatalog; PrepareThumbnailsAsync/initial image loading admits the snapshot before the image becomes ready. Snapshot key includes exact typed context, document, image and metadata/revision; it is owned by the content session, independent of full-page caching. It contains copy descriptors, every stored page rotation and lightweight existing-stamp metadata/artwork. It contains no decoded full-page bitmap and is never signing/write authority.

Once preparation completes, RenderAsync, RenderSourceAsync, RenderRegionAsync, ComposePageAsync and RevalidatePageAsync use that snapshot and file decoding/validation only. Existing thumbnail preparation borrows the same source and complete rotations; no SQL on first visit to a new page, zoom, rotation or cached full-page display. Missing/failed preparation produces an unavailable state; page clicks never retry database reads. Native SQL adapters load all rotations and stamp metadata/artwork in bounded image-level reads, independent of page count. Signing/mutation preflight retains its fresh SQL lifecycle.

Explicit refresh, confirmed content/rotation/signature change, access revocation or an actual external change notification invalidates the snapshot. Invalidation advances a generation; concurrent loads coalesce, stale completions cannot publish. B must not cause refresh on Activated/focus or reselecting the same document/image absent a queued change. Preserve genuine notifications and selection/position. A exposes the minimal invalidation entry point in the catalog and retains RefreshContextAsync as the preview refresh entry point.

## Page rotation and publication identity

Existing requested NavigationPageIndex is authoritative during an in-flight render; PageIndex/Frame describe the last successfully published page. Keep the requested target when old rendering completes late. B should use NavigationPageIndex for selection reconciliation, and wait for a coherent published frame before using image geometry. A integrates exact B-owned navigation handoff patches only in A files.

View rotation is a page-local offset from that page's stored rotation. ChangePageAsync/GoToPageAsync restore the target page's own offset. RotateAsync/RotateLeftAsync change only the latest requested page; four turns normalize to zero. Variant/page scope belongs to the view, not a shared session; separate windows cannot share view offsets. Editor physical rotations continue to use stable editing page identities and existing undo/redo operations. No SQL or source mutation for viewer rotation.

## WPF boundary / handoff request

B applies focus/Activated fixes and any WPF navigation/bindings changes. Please publish exact base SHA, paths and patches in `docs/handoffs/agent-b-59/navigation-and-focus.md`. Do not edit A-owned VM/session files concurrently. Initial snapshot loading must remain a real awaitable image-load phase, and UI should show its loading/error state before accepting page commands. Base-only thumbnails remain separate from full display stamp/file annotation layers.

Focused regression and immutable combined UI verification follow implementation. SQL120/deadline, cache defaults and publication profile remain unchanged.
# Additional read-provider scope

The retained main-preview compatibility port also needs an image-level rotation read. Exact additional path recorded before editing: `src/DocView.Persistence.SqlServer/Archive/SqlStandImageCatalog.cs`. This is read-only image display; existing local archive discovery and public lookup remain intact. Production SQL will issue one complete rotation query, not one per page.
