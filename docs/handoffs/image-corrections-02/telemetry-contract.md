# Revision41 additive diagnostics

Protocol version remains 1. Both TIFF implementations use the same opt-in
`DOCVIEW_CODEC_INTERVALS=1` policy, default OFF. No backend label is taken from
that variable. The worker reports its compiled identity.

The optional `TiffRequestDiagnostics.LibraryCalls` contains a Stopwatch clock,
at most 32 actual call intervals, total call count, dropped count, completeness
and `SelectedTiffApiUntilSnapshotIncludingIoCallbacks.NotWholeAction` scope.
Completeness applies only through the snapshot to selected TIFF boundaries.
It does not include calls after the response snapshot, PDF/Core operations,
process initialization, parent IPC or whole-action coverage. Missing diagnostics
are UNKNOWN; an empty, complete opt-in capture means no selected call occurred
in that captured interval. `Returned` means the API returned, including an API
error return; `Threw` means its wrapper observed an exception.

Native intervals surround the actual shim P/Invoke and include marshalling and
library-owned callbacks. Managed intervals surround the actual LibTiff.NET API;
the optional existing Deflate path labels actual .NET Zlib calls separately.
Neither is exclusive codec CPU. Nested intervals must be unioned, not summed.
No measured library share of a complete GUI action is asserted.

The existing stage array additionally projects `SelectedLibraryApiUnion` with
the total completed-call count and union wall ticks across **all** selected API
calls, including intervals omitted by the 32-event budget. Nested boundaries
are counted once in this union. Its aggregation is explicitly
`UnionSelectedApiIncludingIoCallbacksUntilSnapshot`; a start plus union ticks
is not a contiguous occupied time range. An active selected call at snapshot
withholds the union stage and adds `SelectedLibraryApiUnionActiveCall` to Missing.
Individual interval loss and aggregate selected-boundary coverage are distinct;
the union does not establish whole-action or PDFium/Core coverage.

The existing parent logger receives primitive Events2105 (stage), 2106 (direct
interval) and 2107 (capture summary), including StartTick, DurationTicks and
Frequency. `CommandId` is the worker diagnostic operation GUID, while existing
OperationId/RequestId scopes retain parent identities. Editing preview and ready
headers now use the same forwarding path as the ordinary content renderer.
Protected file policy retains these closed primitive fields; no paths, SQL
values, image bytes or arbitrary objects were added to its allowlist.

The collector must establish the enclosing GUI action/request mapping and
cross-process Stopwatch clock compatibility before subtracting times or
assigning whole-action shares. The direct tests establish containment inside
their local caller interval and actual file retention of request/command joins,
not exhaustive cross-process GUI coverage. Existing collector loss remains a
separate completeness condition.

Resize Begin/Commit/Cancel/Unchanged observations carry a view-owned operation.
Editor and thumbnail final geometry batches inherit it as ParentId; superseded
document/controller or editing revision/page must not inherit the old cause.
SuppressedCount describes geometry-demand suppression, not cancelled decoder
calls. Already-running work is permitted to finish under existing freshness
checks. A final geometry equal to the existing demand causes no fresh decode.

Printing keeps the existing refusal and cleanup semantics. Typed IssueCode is
logged within the existing command correlation. An absent selected queue emits
Step=PrinterSelection, Outcome=Unconfigured. This is a conditional diagnostic,
not a finding that all original B failures had that cause.

B source `0e0083e1` independently identifies the original ID-search timeout as
an absent toolbar route: Menu.Document / Menu.FindDocument is the actual entry.
No product search workaround was introduced. Corrected B keyboard splitter
pilot passed; original timeout is not evidence of a product hang.
