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
