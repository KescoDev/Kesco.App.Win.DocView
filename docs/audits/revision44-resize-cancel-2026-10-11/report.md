# Revision44 — focused GridSplitter cancellation correction

Task: `docs/tasks/image-premerge-blockers-2026-10-11.md`, R44-1.
Base source/task: `c72a1beaaaf36c797e3ecec72b174a180adf60af`.
The legacy visual follow-up `528163cd` remains included.

## Cause and correction

In .NET 10 WPF, `GridSplitter.OnDragCompleted` applies preview offsets even
when Thumb's completion is cancelled. Framework `OnKeyDown(Escape)` clears
the native resize data first. Calling `Thumb.CancelDrag` in either old
PreviewKeyDown handler bypassed that native cancellation path.
Source reviewed: [WPF v10.0.0 GridSplitter](https://github.com/dotnet/wpf/blob/v10.0.0/src/Microsoft.DotNet.Wpf/src/PresentationFramework/System/Windows/Controls/GridSplitter.cs).
The actual runtime informational version is recorded in each sequence receipt.
Installed runtime: 10.0.12-servicing.26422.108. Its informational source SHA
was not available at the public raw-source URLs; the mechanism comparison
uses the published v10.0.0 source and is verified against the actual installed
runtime by the native WPF negative control and event-sequence regressions.

`CancelablePreviewGridSplitter` preserves the standard WPF control/style and
invokes the protected framework Escape handler before Thumb completion. A
derived class handler processes cancelled completion before the base
GridSplitter class handler, covering lost capture and direct Thumb cancellation.
Focus loss completes the already-cancelled framework resize as a cancelled
Thumb gesture. No private WPF field reflection or synchronous UI wait is used.

Both old resize interception paths are removed: Track no longer consumes
PreviewKeyDown; the editor's annotation/popup Escape handler lets an active
splitter event continue untouched. A bubbling fallback handles a different
focused child. Native focus loss also cancels immediately, including focus
moving to the main host command band outside the preview surface.

Track cancels on visibility loss and Window.Closing, while the adorner still
exists; Unloaded is the final idempotent fallback. Cancelling only in Unloaded
was too late when the containing subtree had already lost its adorner. Event
handlers detach from the owned window on unload and reattach on reload.
Existing Begin/Cancel/Commit diagnostics and resize deferral use the actual
cancelled DragCompleted outcome. Ordinary mouse release still commits.
Thumb.CancelDrag can raise duplicate cancelled completions by reentering
through lost capture before clearing IsDragging. Track consumes one outcome
per active gesture; the regression asserts exactly one Begin/Cancel pair.

## Changed file → focused check

| File | Check |
|---|---|
| Content/CancelablePreviewGridSplitter.cs | Real WPF native adorner/resize data; Escape then release; next normal drag; lost capture; focus loss; unadapted GridSplitter negative control. |
| Content/ImageResizeGesture.cs | Deferral released, cancelled completion classified; detach/unload/Window.Closing; reload; no retained capture. |
| Content/DocumentContentSurface.cs | Actual main-host and independent-viewer surfaces, geometry/selection/scroll anchors/detail generation/full-page frame preserved on cancel. |
| DocumentEditor/DocumentEditorSurface.cs | Actual editor, same cancellation checks and untouched annotation/popup handling outside a splitter gesture. |
| GuiProof/ResizeCancellationProof.cs | Routed mouse/key events execute actual Thumb/GridSplitter class handlers; separate close lifecycle; actual custom WorkspacePanelSplitter cancel and following keyboard commit. |
| GuiProof/ThumbnailPresentationProof.cs | Main/viewer checks, resource/grid proof, optional exact-owned physical pilot. |
| GuiProof/PhysicalResizeProof.cs | Bounded physical pilot supports preview and editor; requires exact own foreground before input. |
| GuiProof/Program.cs | Gated sequence invocation and typed geometry/runtime receipts, existing real-worker GUI checks retained. |

The custom WorkspacePanelSplitter source is unchanged. Its proof covers the
held cancel state and subsequent keyboard commit; it is not a physical
displacement measurement. No imaging/codec/protocol/cache implementation
changed. Unchanged unit/codec suites were not rerun merely for this UI fix.

## Validation and remaining gates

Final source-focused GUI proofs passed 49 checks each on a 1000-page TIFF
(Managed worker) and a 1000-page PDF (Native worker). Both GUI Release builds
passed. These proofs exercised the final corrected presentation source with
immutable previous Quality03 workers; the newly published executable routes
still require B's independent pinned-package acceptance.

See `validation.json` for exact evidence, checks and package pins. Sequence
tests use actual WPF routed mouse/key events and mouse capture, not OS physical
input. They exercise real native GridSplitter resize/adorner state, and an
unadapted standard GridSplitter reproduces the original commit-on-cancel bug.
The proof flushes preceding explicit zoom/render before recording cancel
anchors; cancellation retains detail generation and the full-page frame.
Fixtures have simulated metadata/authorization and real immutable workers;
source archives remain read-only. No SQL/save/mail/printer production acceptance
is inferred.

The bounded physical pilot stopped before SendInput with
`OWNED_PHYSICAL_INPUT_UNAVAILABLE`: Windows did not grant exact own foreground.
That run remains a failure/environment gate. Agent B must perform independent
targeted physical preview/editor proof on the new immutable pair, before the
new menu-route output pilot and agreed final matrix. R44-2 and coordinator merge
acceptance remain open; existing Full/heavy/PDF/Wang/atomic-output and external
domain/equipment gates are not closed by these focused checks.

Intermediate build/probe/candidate failures remain in their original evidence
roots. The adorner-ordering failure discovered by the unload regression was
fixed with early visibility cancellation. A transient private identity-file
sharing violation in the stand wrapper was retried with a fresh invocation.
Successful final invocations prove normal owned-tree exit and mutex return.

## Menu handoff (unchanged visuals)

Use the owned page or thumbnail surface to open the corresponding ContextMenu:

- `Editor.PageMenu` or `Editor.ThumbnailMenu`
- `Editor.Download.Menu` → `Editor.DownloadAll` / `Editor.DownloadSelected`
- `Editor.NativeSave.Menu` → `Editor.NativeSaveAll` / `Editor.NativeSaveSelected`
- `Editor.Mail.Menu` → `Editor.MailAll` / `Editor.MailSelected`
- `Editor.Print.Menu` → `Editor.PrintAll` / `Editor.PrintSelected`

Wait for menu.Opened, then expand the group and locate the leaf in the owned
popup tree. Both menus use the same guarded command instances, with separate
visual MenuItems. Selection/revision snapshots are captured on opening.
Selected actions require included selected pages; current-revision/access/
transport guards are retained. Layout/popup opening itself invokes no output.
Do not directly search a closed editor visual tree or invoke hidden commands.

New Managed/Native publications use one clean pinned source/tree, shared private
.NET runtime, and omit DeploymentProbe. Old Quality03 packages are immutable.
See `packages.json` in the final handoff for locations/manifests/runtime identity.
Integration/main is not modified. Full-page cache OFF, Managed default, schema
checks OFF, SQL patterns and protected host restrictions remain unchanged.

## Final publication handoff

Product source: `6f7dde074093c17384d3c4422380e16ebbcdfd9d`.
Product tree: `48af091cc9cf57c71ad2f95dbf16f971729214ef`.
Both publications were built from clean tracked source, then their package
inventories were independently reverified against file hashes.

| Backend | Immutable directory |
|---|---|
| Managed | `C:\docView_migration\publish\DocView-Revision44-Managed-6f7dde07-20261011-172610` |
| Native | `C:\docView_migration\publish\DocView-Revision44-Native-6f7dde07-20261011-172610` |

Adjacent `.zip`, `.sha256`, `.manifest.sha256`, `.tiff-manifest.json` and its
hash are retained. `packages.json` pins archive/inventory/receipt/backend,
main/worker/native DLL/resource provenance and private runtime hashes. Each
distribution contains one private .NET 10.0.12 runtime shared by its apphosts;
DeploymentProbe is absent. Upstream runtime binary verification is not claimed.

New package worker GUI proofs passed 49 checks each: Managed TIFF1000 and
Native PDF1000, using the same corrected source-built WPF probe. This is not
an assertion that the published `DocView.exe` itself was exercised by that
probe. The worker hashes differ from previous Quality03 packages; old worker
evidence is not repinned. New identities and real-worker routes were checked.
The fresh new-package physical pilot also stopped before SendInput at the
exact-owned foreground check, and remains BLOCKED.

Local evidence and tested-source hashes:
`C:\docView_migration\artifacts\DocView-A-Resize44-71a79854341d4c8f9508a6ca9ae1bdc8`.
Original invocation roots/receipts remain intact. All final successful GUI
and publication invocations exited normally, proved their own process-tree
completion and returned their unique local mutexes. No foreign process was
terminated.

R44-1 source correction and immutable handoff are complete within this scope.
R44-1 physical published-main acceptance, R44-2 menu pilots and coordinator
merge review are pending B/coordinator. The separately queued console filters
task is not started; its prerequisite exact merge has not been assigned.
