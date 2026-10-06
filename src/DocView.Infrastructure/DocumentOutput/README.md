# DocumentOutput — local filesystem adapter

`LocalDiskOutputPublisher` accepts only explicitly approved unsynced fixed local
Windows directories. It registers opaque destinations, retains active reservations,
streams `FinishedDiskOutputArtifact` into exclusive same-directory staging, checks
exact length, flushes/closes, calls the final guard and moves with no overwrite.
Races advance `_copy_N` and repeat the guard. Windows filename rules stay here;
unsupported names/long paths are refused rather than silently repaired.

`FinishedDiskOutputArtifact.BorrowLocal/BorrowArchive` accepts an already opened,
async read-only pinned file plus the trusted owner's hold-release callback. It
never opens a UI path, replaces source bytes, renders pages or executes audit.
Existing B12/B13 technical reader access remains an explicit integration gate.

Two owned async executor pumps, eight admitted jobs, two destination leases,
32 registrations, 64 KiB copy buffers, max 2 GiB artifact / 4 GiB reserved staging
and 4096 probes bound resources. Every job has a two-minute cooperative deadline.
Metadata/rename/delete/open run off caller context; no Task.Run per operation or
abandoned writes. Directory registration close waits at most 30 s, reports
CleanupRequired if holds remain, and retains the closed registration. Publisher
disposal refuses unresolved leases, preserves its executor for cleanup/reconciliation,
and can be retried after recovery; it never forcibly deletes active targets.

Cleanup identifies the exclusive staging by volume/file ID and deletes through
that verified native handle. It never deletes a source, final, or foreign replacement.
An uncertain commit retains a read-only identity pin, SHA256 and bounded attempt
metadata. Explicit `ReconcileAsync` verifies pinned file ID and streamed hash,
without Exists/length-only inference or replay. Then workflow recovery can release
the reservation. This evidence is process-local, not durable after process/power loss.

All opt-in fault hooks expose private technical paths only to the trusted adapter/test
owner. Default composition has no hook. Never log hook context, raw exceptions,
filenames, reason, artifact contents/hash or filesystem paths. Counters and typed
issues are safe observations. No new logging framework/dependency is introduced.

See [integration guide](../../../docs/features/document-output-filesystem/integration-guide.md),
[validation](../../../docs/features/document-output-filesystem/validation.md) and
[performance](../../../docs/features/document-output-filesystem/performance.md).
