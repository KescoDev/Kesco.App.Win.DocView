# B59 navigation/core handoff to A

Ownership59/2 received at coordinator commit `fd760120c6afad7bb652ffc37ae04d957e84e9d0`. B stops editing PreviewViewModel and DocumentEditorViewModel. Existing B changes were committed before receiving this update and are preserved; this is an explicit patch handoff, not permission to import the moving B branch.

Base: `da411232467454c6442b000b3c693828f04dc943`. Patch source: `e08ac2e6` (resolve the full commit with Git). Patch: [navigation-core.patch](navigation-core.patch). It contains exactly three PreviewViewModel partials plus the separate `Ui59NavigationTests.cs`; no SQL providers, session contracts or protected host.

Apply selectively to A's new display/session lifecycle, retaining these behaviors:

- RequestedVariant is independent of the published SelectedVariant. Rapid requests may supersede an outstanding dirty transition guard; only the latest guard can publish, roll back intent, or initiate a render.
- A superseded variant completion cannot publish or start an older image load. Dirty guard rejection restores the accepted identity only when the rejected request remains latest.
- NavigationPageCount comes from image metadata while Frame is temporarily null, including after a failed page load. Page movement is calculated from requested NavigationPageIndex. Explicit retry of a failed requested page is allowed.
- Debug logs carry image/page/generation and publication/rejection/cancellation disposition without reading SQL for logging.

B's WPF patch invokes SelectVariantAsync directly for each actual selection instead of dropping repeats through an already-running AsyncUiCommand. It reconciles the list to RequestedVariant and uses NavigationPageCount/NavigationPageIndex. Preserve compatible public members or provide an exact WPF handoff before removing them. Thumbnail selection remains available while Frame is null.

Evidence: `C:\docView_migration\artifacts\b59-navigation-tests.txt`; focused Managed Release filter `Ui59NavigationTests|PreviewNavigation57Tests|DocumentViewerContentTests`: 29 passed, zero failed/skipped. The new failed-page-then-next-page regression initially failed before the metadata boundary fix. These are deterministic core tests, not actual keyboard/WPF acceptance. B continues the routed-input/focus proof independently.

No refresh/revalidation/SQL was added to WPF handlers. The new zero-SQL snapshot contract and per-page rotation belong to A. B will apply A's exact focus/rotation WPF handoff rather than copying A's product files.

## Final B59 WPF and A-thumbnail handoff acceptance

B product/helper `3defaaf0641be5bfa39a0ee0b4e964d7275087fc` now has actual MainWindow routed keyboard/control-selection proof: rapid Down/Up reversal, Right/Left across the electronic tile, stale render, failed page recovery and cleared source. The command band stays 23px throughout image loading/error and disappears for zero/multiple document selection. See [final report and 26 actual WPF checks](../../audits/agent-b-ui-forms-59-2026-10-13/report.md).

A handoff was read at `89bee1fa361458502ca10bb87f744473226e5587`. Its `thumbnail-source-switch.patch` applied exactly to the B-owned `ViewportThumbnailViewModel.cs` in commit `228b846c` (blob `76a6a5d6`→`b1c01a7c`). All new demand/visible/completion state is installed before cancellation can resume the old pump inline. A product files were not imported.

Focus/Activated review: MainWindow and child/picker activity handlers call UpdateState; WakeOverlays only emits a refresh for an already queued typed change receipt. No unconditional focus/source revalidation patch was needed. Preserve this distinction when integrating A's snapshot invalidation; normal page/thumbnail/layout/focus input must not generate SQL. B's report does not claim combined A+B SQL/rotation acceptance.
