# B51 — contract and ownership handoff before implementation

Coordinator task `3ef242b3`, baseline product `8b1832f3`; Agent B's B50 edits remain preserved locally.

DIV proposal (coordinator owns common registry): **B51-THUMBNAIL-BASE-ONLY**. User decision 12.10.2026 15:29–15:32: thumbnail renditions exclude separate DB/TIFF/Wang/PDF/draft overlays; baked-in source pixels/content stay. Full preview/output keeps layers. This is a default policy, with no UI switch and no metadata indicator query. Geometry-only viewport changes retain ready rows/frames/bitmaps and perform work only for added/stale pages.

The assigned thumbnail files alone cannot enforce the editor's worker purpose: `RenderEditingPage.Purpose` is consumed by `Application/DocumentEditingSession/DocumentEditingSession.cs`, which currently calls a renderer port without purpose. Similarly the archive renderer port currently lacks purpose.

Requested narrow ownership confirmation or exact additive integration by the existing owner:

- `src/DocView.Application/DocumentEditingSession/DocumentEditingSession.cs`: only RenderAsync dispatch, forwarding Thumbnail to a dedicated purpose-aware renderer; all authority/graph checks retained.
- `src/DocView.Application/DocumentEditingSession/DocumentEditingContracts.cs`: additive purpose-aware rendering port; old full-page method retained.
- `src/DocView.Application/DocumentEditingSession/EditingRenditionCache.cs`: thumbnail key excludes overlay-only state, retains base-page geometry and artifact identity; cache buckets remain separate.
- The Application `IImagePageRenderer` port declaration: additive thumbnail rendering port with explicit unsupported admission for implementations that cannot guarantee base-only output.

Worker plan: explicit `PageRequest` purpose and reply/frame policy acknowledgement; skip Wang/PDF annotation loading before decode, preserve all source checks. Production transport validates acknowledgement so old workers cannot silently populate a base-only cache with layered pixels. No change to default Managed/full-page cache OFF.

No protected host access, no changes to A-owned desktop/editor lifecycle. Independent assigned viewport/worker implementation can proceed. Unapplied routing remains **INTEGRATION_PENDING**, never claimed PASS.

Implemented additive ports live in `Application/Content/ThumbnailRenderingContracts.cs`; existing port declaration files need no edits. `ProcessPageRenderer` implements `IThumbnailImagePageRenderer`; `ProcessEditingArtifactProvider` implements `IEditingThumbnailArtifactRenderer`.

Exact shared session dispatch requested (replace only the `frame ??= await renderer.RenderAsync(...)` expression in Render):

```csharp
frame ??= request.Purpose == DocumentRenderPurpose.Thumbnail
    ? renderer is IEditingThumbnailArtifactRenderer thumbnails
        ? await thumbnails.RenderThumbnailAsync(artifact, renditionPage, request.MaxWidth, request.MaxHeight, token).ConfigureAwait(false)
        : throw new NotSupportedException("Base-only thumbnail rendering is unavailable.")
    : await renderer.RenderAsync(artifact, renditionPage, current.Annotations?.GetValueOrDefault(page.Id), annotationView,
        request.MaxWidth, request.MaxHeight, token).ConfigureAwait(false);
```

The session must also validate `frame.Purpose == PageRenderPurpose.Thumbnail` for a Thumbnail request before publication/cache adoption. Core independently checks this acknowledgement. Existing full-page dispatch stays unchanged.

Two additional editor-owned stitches need confirmation/apply by their owner:

- `DocumentEditorViewModel.Annotations.cs`: `annotationViewRevision++; InvalidateRenderedPage(); InvalidateThumbnails();` — remove only `InvalidateThumbnails()` for a visibility-filter change; base-only thumbnails do not depend on that filter.
- `EditorViewportLoadCoordinator.cs`: retain pending thumbnail work for pages still in the new viewport, cancel only discarded pages/base changes; Core rows/pixels are retained, but this coordinator's current whole-request cancellation can still abort retained in-flight editor requests. Its file is absent from B51's transferred list.

The common viewer viewport now has one sequential pump that supports changing visible/prefetch demand while retaining a still-needed in-flight page. No unbounded concurrent rendering is introduced.

Additional concrete adapter stitches found during end-to-end tracing:

- `Application/Content/DocumentSessionRegistry.cs`, `BoundedRenderer`: implement `IThumbnailImagePageRenderer`; delegate to the inner thumbnail port under its existing `capacity` and linked `lifetime`/caller token. An unsupported inner port must explicitly refuse, never forward full-page pixels. Without this wrapper update the production session masks the new capability.
- `Infrastructure/DocumentSave/StandDocumentPageRenderer.cs`: implement the additive thumbnail port using `ProcessEditingArtifactProvider.RenderThumbnailAsync` under its existing stand-only source ownership. Explicit demo `Simulation/Content/SimulatedDocumentContent.cs::SimulatedContentRenderer` should acknowledge Thumbnail only for its existing synthetic base pixels.

These files were not in B51's exact transferred list. No parallel edits made; requesting narrow ownership confirmation or owner-applied exact routing. Production viewer and editor integration cannot be declared complete until these stitches are applied.

## Reviewable source checkpoint

Implementation is now published in `65385ff5`, final narrow diagnostics/tests in `54e51e8e`. See [B50/B51 report](../../audits/agent-b-found-tiff-50-2026-10-12/report.md). Actual dual worker IPC, standalone WPF layer display and viewer retention pass. Final targeted matrix is36 PASS/3 FAIL/0 skip; the three existing editor thumbnail tests expose the unforwarded purpose/old cache+scheduler route. No failure is deleted or marked skip. Assigning/applying the listed exact stitches is required before B51 production acceptance; no product-wide PASS requested.
