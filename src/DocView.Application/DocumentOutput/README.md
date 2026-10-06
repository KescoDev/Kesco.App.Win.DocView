# DocumentOutput — Application

`OutputPlanReview.Review(selection, factsRead, token)` accepts a completed typed
facts-read outcome and calls pure Domain planning. Cancel is cancellation;
unavailable/timed-out current observations require review and never use old rights.
The input graph is not replaced during review. This synchronous entry owns no
reader, timer, queue, retry, mutable state, logger or native resource.

The future B14 source owner must read the existing authorized archive/local facts
with finite I/O deadlines, supply exact support for the requested options, retain
artifact leases, and recheck before actual release. This slice does not wire B13,
SQL, files, mail, printer, settings, audit or WPF. Print plans remain gated pending
the B16 filter/copies/layout request contract; representing Print rights grants none.

See [contract and handoff](../../../docs/features/document-output-planning/implementation-assignment.md).

`DiskOutputWorkflow.ExecuteAsync` adds the isolated B14.02 two-phase disk boundary:
acquire a finished artifact, prepare destination/collisions, call the publisher with
a fresh source/rights guard, and release both leases under independent deadlines.
One batch per owner runs at a time; no duplicate queue, automatic retry or rollback.
Only the publisher's exact confirmed receipts enter `PublishedFiles`. Cleanup errors
remain separate; an uncertain commit stops later release and requires reconciliation.
For archive artifacts, the integration owner supplies already completed legacy audit
and mark preparation. This workflow never executes SQL or claims it wrote audit.

The original B14.02 slice provided interfaces and fakes without a concrete adapter.
B14.03 adds a local adapter as described below; production UI wiring is still absent.
Borrowed B12/B13 artifacts must retain existing owner leases without referencing
private coordinators. See the
[disk contract](../../../docs/features/document-output-disk/implementation-assignment.md)
and [legacy evidence](../../../docs/features/document-output-disk/legacy-analysis.md).

B14.03 hardens ownership: cleanup Failed/TimedOut retains at most one item's
artifact/destination leases, stops later items and quarantines new submissions.
`State`, `RecoverCleanupAsync`, `CloseAsync` and `DisposeAsync` expose that lifetime.
Recovery retries only idempotent cleanup; close cancels/drains the actual current
job. Closed quarantine remains recoverable, including after a failed disposal.
Every ProtocolViolation field stops release, including known prepublication faults.
Outcome factories reject contradictory cancellation/skipped diagnostics. A publisher's
known precommit cancellation under the workflow deadline becomes TimedOut rather
than a fabricated user cancellation. Confirmed Published still survives cleanup faults.

The concrete local adapter and executed suites now exist in the separate assigned
Infrastructure/test roots. Production UI/current-facts/audit-mark/native bridge remain
with Agent A. See [B14.03 handoff](../../../docs/features/document-output-filesystem/handoff.md).
