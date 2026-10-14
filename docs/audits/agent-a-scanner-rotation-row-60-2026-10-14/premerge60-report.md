# A R60-I01 — pinned handoff application and combined validation

2026-10-14. A product/helper d161e1780a947c3e96d30c90a25aac04c9aaa284; applied handoff e8a3ca33. B pinned product 4aa24ad18e3d32df46cd1ec5f46af3f22eda7f7a includes clipboard67ff6649 and notification failure isolation. Combined local validation commit22ce68ae594593cd876a42a64a4cabf53a4276c7, tree488ffc251f070f6a29a2c71c7914fbc383345da5. B product files exist only in the detached combined checkout, not A commits. Integration untouched.

## Applied artifact map (from B4aa24ad1)
- MenuConsumerHosts60.cs -> src/DocView.Presentation.Wpf/MainWindow/MainWindow.MenuConsumers60.cs.
- secondary-menu-consumers.patch -> DocumentLinksWindow.cs, SimilarDocumentsWindow.cs.
- typed-form-composition.patch -> Program.cs.
- typed-form-shutdown.patch -> MainWindow.cs (drain before workspace disposal).
- end-work-host.patch -> MainWindow.MenuWork60.cs (existing captured batch workflow, endWork flag). Applied with whitespace normalization because CRLF context differed; no semantic adaptation.
- page-count-display-A80210635.patch -> Application Content DocumentContentCatalog.cs/Display59.cs/ThumbnailImageLoad.cs, Core ViewportThumbnailViewModel.cs/PreviewViewModel.cs, WPF ThumbnailLane.cs. Canonical rotation/individual offsets and newly requested110x110 profile retained.
- ArchiveMetadataDisplay60Tests.cs -> tests/DocView.Tests/ArchiveMetadataDisplay60Tests.cs.

Old early menu handoffs and old page-count-display.patch were not applied again. Physical count is display-session state; database metadata is unchanged and no new DB writes/dialogs are introduced. Private import/edit integrity stays strict.

## Actual validation
- Combined Native Release WPF and GUI helper build PASS. 140 targeted tests PASS, plus14 host tests PASS;0 failures/skips. Includes both directions of SQL/physical count mismatch, navigation/thumbnail bounds and unchanged reader counters; notification storage failure/cancellation/recovery; clipboard/typed policies; scanner/cancellation; per-page rotation;1000-page cache and page edit retention.
- Final actual WPF scenarios PASS in Legacy, Light, Dark.50 recorded checkpoints per theme include diagnostic key-event observations (not50 independent assertions). Native keyboard is injected only after verifying our HWND and keyboard focus; modifiers are released in finally. Ctrl+C single/multiple/empty, Shift+Down, Ctrl+Space, F2/Ctrl+F2, F6, Ctrl+W and TextBox clipboard are exercised through normal WPF event routing. Save/subset use explicit synthetic counter commands to prove dispatch exactly once; this does not claim real save/export acceptance.
- Routed right-click retains multi-selection; header menu visibility/reset/stale profile checks remain. Existing captured-host checks cover stale refused file action, properties and two real-worker local editors with deduplication.
- Real editor lanes:100 unrelated editor notifications produce0 additional lane projections, in each of two windows; actual worker thumbnails satisfy110x110 bounds.
- Native Shift+Down exposed a missing initial anchor for programmatically selected rows. A-owned DocumentRowSelection60 now initializes the range anchor from the current selected row. Final native Shift/Ctrl tests pass.
- All three supervised runs exit normally; no forced cleanup; process-tree observations29/27/27. Active DB count0, no global wait cursor, per-invocation mutex returned. No DocView/probe processes remain. STAND_RELEASED.

## Evidence limits / remaining registry
- Source/helper and structured scalar receipts are committed in premerge60-receipts.json. Local raw logs/TRX/screenshots remain under %TEMP%/docview-a60-premerge-*; final GUI directories legacy-7/light-1/dark-1. Earlier failures retained: foreground acquisition, initial range/keyboard injection timing, incomplete synthetic Save command registration. No production documents included.
- Initial Native Debug build failed linking zlibstatic.lib (configuration-specific native dependency name); required Native Release build/tests/GUI succeed. Debug native configuration remains a separate build limitation, not a Release PASS.
- This closes the missing A-owned product artifact application and provides current combined verification for review; it does not claim complete legacy menu parity. Loop host remains absent; outer-scanner/picker host coverage, delete/read admitted facts and existing-child universal picker parity remain OPEN per coordinator registry. Existing stale-after-await scanner host safeguards are retained and host tests pass; final GUI stale-file action uses captured guard refusal, not a new controlled pending-save interaction.
- Production SQL/UNC/server typed-form and real save/write acceptance remain NOT_RUN. B supplied synthetic typed-form/CF_HTML evidence is retained at its pin; no SignalR investigation or distribution was started.
- User follow-up110x110, bounded1000-page retention and editor projection optimizations are in fa5829a3; legacy-thumbnail-profile.md describes remaining renderer/scheduler differences.

Protected host was not read/modified/hashed; local untracked files preserved. Await coordinator review after ordinary push to A branch.