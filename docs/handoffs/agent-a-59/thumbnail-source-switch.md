# Thumbnail source switch — verified correction for B59

A product base: `04c06a31bc1d177778f835bae8eea36aa4338f07` (product `74d3647a`). B checked pin: `2cee833167c7b5aa57d6da1260209f160f3f4011`.
Both contain thumbnail lane blob `76a6a5d605894587bba5565cc78daac10346bc36`.

## Cause and correction

`SetViewportAsync` cancels the active read before replacing `demand`, `visible` and `completion`. Cancellation of the catalog's `WaitAsync(token)` can resume the pump inline. It can then use the old demand/rows during a partially installed source transition. The immediate assertion after `SetViewportAsync` fails even before the old provider is released. This is cancellation reentrancy, not a SQL or codec failure.

[Exact patch](thumbnail-source-switch.patch) captures the superseded read, installs the complete new demand/rows/completion/cache state, and only then cancels that captured read. Same-source offscreen cancellation follows the same order. `CancelPending` clears demand and completes its waiter before cancellation, so inline continuation cannot restart obsolete work. No scheduling delay, extra SQL, decoder change or retry is introduced.

B is sole editor of `src/DocView.Presentation.Core/Content/ViewportThumbnailViewModel.cs` under ownership59/2. A has **not changed that product file in its branch**. The patch was applied only in a detached verification worktree. B should apply the exact patch to its lane and publish its product pin; this handoff is not an integration merge or all-surface GUI acceptance.

## Evidence

Unpatched A base plus split assertion: **120/121**, one failure immediately after source switch (old row already has pixels).
Patched same base: **121/121**. Expanded regression: **123/123**, zero skips, Managed, actual worker TIFF/PDF cases included by the existing focused filter.

Expanded tests in `tests/DocView.Tests/ThumbnailSql56Tests.cs` cover image10/page4 -> image11/page4 and image11/page5, require exactly one decode of the new image/page, and require old rows to remain empty before and after releasing the old provider. `ClearDuringImagePreparationDoesNotRestartOldDemand` checks immediate and drained state, no decode and no extra image load.

[Machine-readable evidence](../../audits/agent-a-sql-page-rotation-59-2026-10-13/source-switch-proof.json) records private artifact directories, source/helper/patch hashes and process-release evidence. All three supervisors exited normally; no forced cleanup. The original unpatched failure remains an honest product gate until B applies the patch. Main branch protected/user files and preservation stash were untouched.

Applied B navigation-core handoff remains pinned to `e08ac2e66a6f34284b4e690facabece47cd0172d`. A page-local rotation and zero-SQL display lifecycle are unchanged. Actual revocation/document changes still require `DocumentContentCatalog.InvalidateDisplay`; normal layout/focus/page selection must not invalidate it.
