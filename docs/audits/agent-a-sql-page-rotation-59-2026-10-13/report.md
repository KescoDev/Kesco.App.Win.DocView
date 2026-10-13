# Agent A — SQL-PAGE-ROTATION-59

Status: **IMPLEMENTED_SCOPED; combined GUI/SQL acceptance OPEN**. No overall PASS is claimed.

Product: `74d3647a16b7968b9847ab2d31a83d45998a0549`, tree `4df98b0617ad1b921d3c3f1b0249b7ea2484ecf3`. Initial implementation checkpoint: `0dafb69430688317a35a667f46e92c38c496375c`. Task/ownership base: `fd760120c6afad7bb652ffc37ae04d957e84e9d0`. Initial contract: `a2a47f7e0e28ee5f04db0a2badaf4732745d0786`. B navigation handoff applied selectively from `e08ac2e66a6f34284b4e690facabece47cd0172d`, published in `684f135d`; B's product branch was not merged. Additional SQL provider path was recorded before editing in the A handoff. Protected host remains its original blob, verified by Git metadata only.

## A59-01 — display reads

The image-load snapshot contains exact origin/revision, available copy descriptors, complete sparse stored rotations, and lightweight existing-stamp metadata/artwork. Full-page rendering, source rendering, ROI, overlay composition and cached-page validation use it without SQL. Hydration failures remain settled until explicit invalidation; ordinary page/focus/layout actions cannot retry them. Session release cancels and drains owned preparation before renderer disposal. No eager full-page bitmap loading, polling, TTL refresh or hidden delayed SQL was added.

The real SQL provider classes are exercised through a recording `IDatabaseExecutor`, registry, PreviewViewModel and render pipeline. The executor serves synthetic rows; this is **not** a live SQL Server trace.

| Action | Previous supplied trace | New synthetic provider pipeline |
|---|---:|---:|
| Initial document/image | 20 calls, including focus/details | 5 display calls, independently of 3 vs 1000 pages |
| First visit to page 2 | 7 display calls | 0 |
| Page 3 plus focus return | 7 display + 6 focus-related | 0 in A VM; routed WPF focus still needs combined proof |
| First visit to page 4 | 7 display calls | 0 |
| Return, rotate, zoom, thumbnails, same-context reselection | Not isolated in trace | 0 |
| Explicit refresh / confirmed stamp change | Legitimate reload | One replacement snapshot |

Initial display inventory: `Content.Catalog`, `Content.ImagePage`, `Content.Copies`, `Content.ImageRotations`, `Stamp.DisplayImage`. There are no per-page copy/image/stamp rechecks and no full signature/property/person/finance projection in the viewer display path. Mutation/signing services retain their fresh preflight checks. The retained main-preview SQL compatibility port also hydrates rotations with a set read; non-SQL legacy compatibility providers can enumerate metadata during initial admission only.

Actual Native and Managed workers render three distinct synthetic TIFF/PDF pages with no extra executor calls. Stamp tests cover artwork on an unvisited page, a page without stamps, confirmed removal, and base-only thumbnails. Physical full-page cache tests cover ON/OFF, evidence changes, eviction and cancellation; cache defaults are unchanged.

Budgets: 4096 existing stamps, 64 MiB encoded artwork per image, 128 MiB across one content catalog, 400000 stored rotation rows across that catalog, and at most 1024 admitted image identities. These are metadata/artwork bounds, not raster preloading. Registry session/lease/decoder bounds and existing raster limits remain. SQL limits payload materialization using per-artwork length and an image-wide aggregate; unsupported/over-budget layers fail rather than silently disappear. The SQL2008 parser accepts the new queries. A multi-call load is not a transactionally locked database snapshot; actual notifications/explicit refresh retire it.

Archive editor read rendering uses loaded availability and complete rotations. Ordinary page renders do not reread properties. Physical editing operations, save/output/stamp preflight and explicit revalidation still use fresh authority; denial/conflict clears pixels. Stored rotations are temporary physical-source rendition transforms, never edits inserted into the saved graph.

## A59-02 — page rotation

Viewer offsets belong to window, typed origin, document, exact image revision and page. Moving pages uses the target page's offset rather than the last rendered page's angle. Returning restores that page; switching variant/version/window does not transfer it. Stored rotation remains separate. Four clockwise turns and clockwise/counterclockwise cancellation are covered. Revision refresh preserves page/zoom/scroll while resetting old revision offsets. The compatibility main-preview port resets offsets on explicit refresh because it lacks revision metadata.

Editor physical transforms continue to use stable page GUIDs/source page identities through reorder and undo/redo. Existing graph/save semantics are retained. B's requested/published variant handoff and metadata navigation bounds are installed in the A-owned model; failed page navigation can proceed without a current frame.

## Verification and remaining gates

Focused A59 core: **47/47 Managed and 47/47 Native**, no skips; includes actual owned worker TIFF/PDF decoding. Broader Managed regression on checkpoint `0dafb694`: **119/120**, no skips; the final additional main-image-notification regression is covered by the 47-test core run. The remaining failure is `ThumbnailSql56Tests.SourceSwitchDuringBatchCannotPublishOldPixels`: an old row retains a frame after a source switch during complete-image preparation. This is not relabelled as PASS or removed from the filter. The B-owned thumbnail lane was not edited; [exact handoff](../../handoffs/agent-a-59/thumbnail-source-switch.md) publishes the reproduction.

Native WPF Release build on checkpoint `0dafb694`: zero errors, one inherited CS9124 warning. Supervisors use unique Local mutexes, finite deadlines, owned process identities and explicit release. Test failures exit normally with nonzero status; no forced cleanup occurred. Private local evidence paths, test counts and helper hashes are in report.json. No publication was rebuilt for this task.

Open gates:

1. Resolve the source-switch regression with B's exact thumbnail-lane patch, then rerun it in an immutable combined snapshot.
2. Combined routed mouse/keyboard/focus GUI proof for main/child/picker/local/external/scanner surfaces, including rotation during fast navigation. Current deterministic models/worker tests are not all-surface UI acceptance.
3. Quiet live SQL-stand executor/Profiler proof for the user's exact sequence and separately correlated real notifications; record actual initial-load elapsed time and payload volume. Synthetic provider counts do not establish remote SQL wall-clock latency or schema execution compatibility.
4. Coordinator review of the implemented snapshot lifecycle and the ownership handoff. A now waits for that review rather than merging moving B/integration refs.

Existing untracked user files and prior local edits in the preservation stash remain untouched. No schema/DDL, production-data write, signing/save authority change, central SQL120/executor/deadline edit, WPF edit, protected-host read or integration push was performed.

## Source-switch follow-up

Cancellation reentrancy is diagnosed and the precise B-owned lane patch is verified: **123/123 focused Managed tests**, no skips. This includes same-page and different-page source switches and clear during preparation. See [handoff](../../handoffs/agent-a-59/thumbnail-source-switch.md) and [proof](source-switch-proof.json). Gate 1 now requires B to apply the verified patch and publish its product pin; A has not overwritten the B-owned product file. GUI/live SQL/coordinator gates remain open. All owned test processes exited and the Local guard was released.
