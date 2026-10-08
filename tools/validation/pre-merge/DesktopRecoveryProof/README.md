# Desktop terminal recovery regression

Build this project and the existing `../Supervisor` in Release, then run
`../Test-DesktopRecoveryWiring.ps1 -ArtifactDirectory <fresh-private-TEMP-root>`.
Do not run builds or tests concurrently with this Windows scenario.

The independent outer owned-tree supervisor and unchanged StandLeaseGuard hold
the session-local lease. The inner supervisor admits the proof before RUN under
the existing 1 GiB / 16-process job; each original journal call uses its real
bounded native worker. Actual normal process exit and zero job membership are
required before job disposal. Only owned processes may be cleaned up.

Both processes construct the production DemoIncomingDesktop through reflection,
run its actual lazy initialization, and create its real IncomingFilesWindow through
AcquisitionFeatureFactory. Real DirectoryIncomingFileSource and FileDeliveryAttemptStore
remain in place. The fixture replaces only the already-created concrete consumer
with SingleFileAcquisitionSaveConsumer borrowing the same runtime artifact provider
and original ProcessDocumentSaveJournal, but controlled private admission, preparation,
staging/cleanup and reviewed-requisites callbacks. The original DocumentSaveCoordinator
creates Aborted through its normal second-admission refusal; no terminal evidence is
fabricated. The fixture then loses that abort reply, refuses cleanup twice and allows
explicit cleanup. The 128-byte synthetic input is deliberately not a codec fixture.

The first actual window checks Unknown -> proven NotStarted/CleanupFailed -> clean
NotStarted; real buttons admit a fresh action only at the last step, with a different
intent and no original preparation/dispatch replay. A generic receipt-only query,
missing/wrong/malformed captures and evidence-free refusals remain Unknown. The next
process recovers the protected original capture and reopens its actual delivery attempt
through the cold wrapper, checking stable authority before any initialization and
actual UI eligibility. The original save journal stays in its unique TEMP scope;
the original delivery store stays in its configured private LocalAppData demo
scope. Neither is committed. The proof retains callback assertions independently
of the workflow's conservative dependency-exception-to-Unknown boundary.

This proves the exact desktop wrapper/factory/window seam. It does not claim that
the main menu can inject a pre-dispatch cleanup fault or that the requisites dialog
was driven for this synthetic abort. Run the existing
`../../b13-b14/Test-DocViewIncomingRestart.ps1` separately for the actual main menu,
requisites dialog and Accepted reply-loss/restart path. No production SQL, native
transport capability, full-page cache activation, viewport/PDF matrix or performance
benchmark is included.
