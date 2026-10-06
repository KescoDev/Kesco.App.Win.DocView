# DocumentOutput — Domain

`OutputPlanBuilder.Build` validates an immutable `OutputSelection` against completed
current `OutputItemFacts`, returning one `OutputPlanResult`. Exact attachment order,
editor page order, original source indices, PDF/TIFF choice and per-page colour /
annotation / stamp intent are captured using existing editing types. Local original
files have registered GUID identities and no fake archive IDs or page graph.

Application owns facts reads and artifact leases; Domain owns only bounded metadata.
Plan is not permission to publish. No path, stream, pixels, codec, SQL, settings,
audit, WPF, logging or transport is used here. Print rights exist independently;
Print plans return PrintContractRequired until B16 adds the full neutral filter /
copies / layout request, even when supplied facts claim adapter support.

Contract/evidence and deferred test matrix:
[`docs/features/document-output-planning`](../../../docs/features/document-output-planning/implementation-assignment.md).

B14.02 adds `DiskOutputRequest` (Download plan, opaque destination, attempt identity,
confirmed CopyName intent), pure `DiskOutputReleaseReview`, and typed per-item
publication/cleanup receipts. OS collision probing and reserved-name policy remain
in the publisher. These types own no filesystem resource and do not establish DB
audit or permission to release. Skipped denotes an unattempted item; single-editor
replace/decline dialogs are not added to the archive Download contract.
See [disk contract](../../../docs/features/document-output-disk/implementation-assignment.md).

B14.03 adds closed cleanup/owner/name/capacity diagnostics and observable owner
state/recovery results. Outcome factories enforce Cancelled only with Cancelled,
Skipped only for unattempted admission/stop, and Unknown only for commit/protocol
ambiguity. Platform names and native file identity remain outside Domain. Executed
planning/receipt tests and local adapter validation are recorded in the
[filesystem handoff](../../../docs/features/document-output-filesystem/handoff.md).
