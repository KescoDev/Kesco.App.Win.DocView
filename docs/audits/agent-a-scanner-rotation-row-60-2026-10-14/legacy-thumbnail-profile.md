# Legacy thumbnail comparison profile — Agent A, 2026-10-14

User follow-up: match legacy thumbnail dimensions, retain 1000 pages for reverse scrolling, eliminate unrelated editor lane updates.

- Viewer and editor now request 110x110 bounds, preserving aspect ratio. Canonical rotation uses the same square bounds.
- Thumbnail cache only: 64 MiB / 1024 entries. 1000 worst-case square BGRA frames occupy 48,400,000 bytes. Full-page cache unchanged. Editor factory bucket is shared between its owners; this is a bounded 1000-page single-document guarantee, not unlimited retention across windows.
- Editor replaces obsolete thumbnail cache identities for the same owner/page, so repeated edits do not consume capacity with stale versions.
- WPF editor lane checks immutable page-array identity, selected IDs, thumbnail collection identity and availability before updating. Full-page/status notifications with unchanged lane state return without scanning all pages/rebinding containers. Selection lookup uses a dictionary rebuilt on reorder; metadata setters skip unchanged objects.
- Existing base-only layers, SQL0 navigation and worker isolation retained. This matches output dimensions and the requested 1000-page warm-retention case, not all legacy internals: PDF still rasterizes directly to requested bounds rather than legacy intermediate 18-DPI raster; asynchronous scheduling/prefetch remains current.

Validation: 63 targeted tests passed, 0 failed/skipped (Managed build). Includes 1000-page forward/reverse viewer traversal for TIF/PDF with no additional decode/reader calls, editor 1000-frame reverse cache traversal with FullPageCache OFF and 100 replacements of one page, canonical rotation after actual 1024-entry eviction, existing SQL/display/retention regressions. Synthetic renderers/cache regressions, not a codec throughput benchmark.

WPF combined build passed, 0 warnings/errors with warning output disabled: detached validation base 39039d15dce9f198bca0b478480a4c00232a2ea0 plus this change in %TEMP%/docview-a60-legacy-thumbnails-validation. Standalone A build still has the three known absent B menu dependencies; next R60-I01 assignment addresses integration. No GUI/real corpus performance claim in this pass. No GUI processes or stand guard acquired. Existing untracked files untouched.