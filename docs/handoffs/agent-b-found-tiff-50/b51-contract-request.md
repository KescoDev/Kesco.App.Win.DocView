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
