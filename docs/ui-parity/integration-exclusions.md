B-UI-05 update 2026-10-07: **260 exact PNG exclusions** = historical236 unchanged
plus24 SIMULATED_LAYOUT review PNGs, pinned to `fe5f3187cbb4981d44b54826b8852529fb072175`.
See [adaptation handoff](dialog-adaptation/handoff.md) and
[pinned image links](dialog-adaptation/review-links.csv). These detached client
renders are not native GUI/DPI acceptance. Preserve the B copy and exclude the
whole new evidence bundle from integration/main; product icons remain included.
Current whitelist revision8 reserves30 Views; SearchDocumentPicker belongs to A.
Earlier scope/publication paragraphs below remain historical.

Publication update: the latest user instruction authorizes ordinary push only to codex/agent-b-legacy-ui. B-UI-04 package798b534 and evidence2192fce are published and verified; actual remote verification is recorded in [publication.json](dialogs-final/publication.json). Earlier local-only statements below describe the initial handoff.

B-UI-04 update2026-10-07: 236 exact PNG exclusions = historical172 unchanged +64 new review PNGs at local immutable evidence2192fce73b03a1d5ab7afdb2814574dcc4be38af. See [completed-dialogs handoff](dialogs-final/handoff.md) and [review links](dialogs-final/review-links.csv). New pinned GitHub URLs are unpublished under the latest user AGENTS no-push rule. Preserve B evidence until acceptance; omit every review PNG from final integration/main, retain product assets. Current whitelist revision5 assigns31 completed Views/local menu visuals to B and returns18 paths to A. Historical publication/scope statements below keep their original time.

Publication receipt: package `5d3c17a97655e7a3c87b43e5f093107330d2308f` pushed and verified only in
`codex/agent-b-legacy-ui`. [Receipt](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/5d3c17a97655e7a3c87b43e5f093107330d2308f/docs/ui-parity/workspace/handoff.md) links the published handoff;
actual command/remote verification is recorded in `docs/ui-parity/workspace/publication.json`.

B-UI-03 update2026-10-06: **172 exact PNG exclusions**, historical130 unchanged
plus42 new workspace pictures at immutable evidence commit
`f0c661bb099907029cb563f138022db7e5475716`. [Workspace review](workspace/handoff.md)
and [pinned links](workspace/review-links.csv) retain actual inspection, source/binary
attribution and failures. This immutable evidence snapshot is published in the verified5d3c17a package.
Exclude these paths from final integration/main before publication and retain
the B evidence copy until acceptance. No screenshot container was created;
product icons/assets remain. Current revision4 reserves49 visual View paths
for B, including the four MainWindow Views and three transferred surfaces;
functional ownership remains with A. Historical scope statements below retain
their original time and do not override the current task.

# B review images — integration exclusion handoff

Update2026-10-06, B-UI-02: the CSV now covers **130 PNGs**: the historical73 below
plus57 metadata images pinned to published evidence commit2929e05. New review index:
[metadata evidence](evidence/b-ui-02-metadata-20261006/README.md). New images/URLs
were published only to codex/agent-b-legacy-ui after the explicit user push request.
The exclusion/retention rules apply equally to them. Current B ownership is the
42-view metadata/dialog whitelist; MainWindow was returned to A at20d71a3.
The paragraphs below preserve the earlier snapshot/history, not current ownership.

Coordinator instruction: `3d24fb9f1e56c2707dbb582a4b1ff80fd4068841`, implementing
the user's 06.10.2026,20:49 MSK direction in
[ownership](../tasks/development-ui-ownership.md).

All73 review PNGs are preserved in `codex/agent-b-legacy-ui`, separately from
product resources, under `docs/ui-parity/evidence/b-ui-01-corrections-20261006/`.
Their immutable source commit is
`9d00a6470a7f5e92ef61c0bdb134639611c61c76` (first publication at98afd3d).
[Exact exclusions](integration-exclusions.csv) enumerate every repository path,
Git blob, SHA256 and immutable review URL. Capture product/tool/dirty-tree
attribution remains in the [visual manifest](evidence/b-ui-01-corrections-20261006/manifest.json);
the evidence commit is not substituted for a screenshot's actual capture source.

The text [review index](evidence/b-ui-01-corrections-20261006/README.md) now links
each PNG to that immutable GitHub commit/path. These links survive exclusion of
the images from an integration tree. Text reports, receipts, hashes and manifests
may remain in that tree; they contain no embedded images. No ZIP/PDF/HTML/base64
image container exists among B's tracked review artifacts.

Coordinator owns integration. Before publishing an integration commit:

1. Reconcile the CSV against the actual B diff and manifest, including any later
   evidence additions; this list is a snapshot, not authorization to omit checks.
2. Exclude all listed PNGs and any later screenshot/image containers from the
   prepared final tree of `codex/docview-rewrite` and `main`. Verify the final
   tree before publication, without first publishing pictures and cleaning later.
3. Preserve real application icons/assets, product code and allowed text reports.
   Keep this B branch/evidence commit available until review materials are safely
   retained; do not delete the only copy before acceptance.

B has not merged another branch, removed evidence or rewritten history. This
instruction applies to final trees; it does not promise removal of historical
Git objects. Current task remains B-UI-01 revision2/SHELL; no new UI batch or
functional ownership transfer was issued. R01 is implemented at ecf8550 and
tested at7b2ad12; coordinator acceptance and the previously reported gates remain
open. This handoff only changes review metadata and links; no build or GUI suite
was rerun for these documentation changes.

Focused metadata verification passed:73 CSV/manifest rows match all tracked
review PNGs and their immutable Git blobs/SHA256;99 image URLs are commit-pinned;
five retained text links resolve. No image containers or embedded image payloads
were found in B's tracked review documents. Product/test/tool changes:0.
