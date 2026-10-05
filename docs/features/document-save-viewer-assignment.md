# B13 — standalone saved-content viewer

Assignment05.10.2026 before viewer logic. Follow [catalog owner](document-save-catalog-owner-assignment.md),
[save workflow](document-save-assignment.md) and existing B09/B12 reader/renderer contracts.
No native SQL composition or native source checkpoint is authorized by standalone IDs.

The explicit simulator context is captured by the renderer composition and checked
against the current catalog on every call. Root configuration cannot select a file;
document/image IDs plus the operation-owned canonical pointer select exact content.
Directory actor revocation, full image/property/pointer changes invalidate a result.
The neutral DocumentImage renderer request retains its captured ReadOrigin. Native
ProcessPageRenderer rejects simulator origins before any filesystem/process work;
the stand renderer requires its exact same-catalog origin. The marker adds no SQL
parameters, rows, authority or UI framework dependency, and cannot replace current
metadata authorization. Both main-image preview and variant rendering set it.
Read a bounded catalog list lazily; never load all document bytes or thumbnails.

Reuse ProcessEditingArtifactProvider's guarded immutable source preparation and
read-only page renderer. A viewer owns at most one current working source lease,
not a collection of full page rasters. Preparation copies/hash-checks exact canonical
content once when the selected rendition changes; repeated visible page/thumbnail
requests use the continuously guarded working file. Metadata/rights/pointer rechecks
still surround each page render. Full-page pixel cache remains disabled. Original
PDF/TIFF/native annotation content stays in the unmodified source copy.

One active/eight waiting render calls and a two-minute overall deadline (caller
content workflow may impose a shorter deadline); preparation/render workers have
their existing finite job limits and cancellation. Queue entries contain scalar
requests only. On rendition change dispose the old lease before opening another.
On close cancel/drain the owned active task, then release only the viewer's source;
the composition separately owns/drains the borrowed provider after all consumers.
No native archive filename guessing, implicit replication, file rewrite or canonical
deletion. Safe fixed preview failures and common typed diagnostics, without metadata,
paths, digests, annotations or raw exceptions.

Then source-shaped save/recovery MVVM visual composition. New B13 tests and finite
GUI run only after the whole assigned logic and visual. Acceptance must exercise
save → reopen → lazy pages → edit/save, old versions, same-size replacement,
revocation/close/cancellation/capacity/corrupt canonical content, real marked UNC
and compressed100MiB files. Compilation alone is not runtime/production parity.

Logic slice validation: focused format/verify and full Release build passed with
0warnings/errors10.01s. Existing architecture, main preview, variant/thumbnail,
full-page cache and process-renderer regressions52PASS/0SKIP46s. No new B13 viewer
runtime/UNC/performance/GUI acceptance yet; desktop composition remains next.
