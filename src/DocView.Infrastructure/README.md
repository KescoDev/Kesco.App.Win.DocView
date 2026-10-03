# DocView.Infrastructure

DocumentViewRuntimeOptions reads the internal startup boolean
`DocumentView.FullPageCacheEnabled` and optional `DOCVIEW_FULL_PAGE_CACHE_ENABLED`
override. No menu/settings toggle or reload timer. ProcessPageRenderer validates
cached source evidence through its isolated worker: same opaque copy identity,
read-only handle size/creation/last-write stamps and bounded header checks, no
native page decode or whole-file hash. Metadata evidence is not a checksum.
[Cache contract and limits](../../docs/features/document-page-cache.md).

JsonSignaturePreferencesStore is the bounded local MessageOnEndSign implementation.
One semaphore serializes genuine async stream I/O and atomic file replacement; blocking
filesystem metadata starts on one owned worker. Composition disposes it after chooser
shutdown. Legacy profile import belongs to B19; it does not modify database/history.

B10: LoopbackWebSelectionListener owns bounded HTTP routes/capabilities;
its WebSelectionEndpoint also validates embedded-channel proposals through the same
Application session. OwnedBrowserProcess owns private bounded stdio, Chromium job,
deadlines and observed queues; no DB credentials enter its OS environment.
ElectronicFormCreationPolicy builds separate new-type/child editor handoffs with
explicit allowed HTTP(S) origins and bounded encoded query parameters. It fixes
ambiguous id/docid/contractid concatenation (DIV-079); no navigation implies saving,
and no URI/page contents are logged. Production URLs remain deferred.

ElectronicFormNavigationPolicy replaces global query substitution with allowed
typed URI parameters. Browser controls live in separate Browser.Wpf/Host assemblies.
Contracts and actual Chromium loopback GUI verified; production URLs deferred:
[B10 progress](../../docs/features/document-content-progress.md).

LegacySearchXmlAdapter normalizes ten old image-distribution XML families from
RepairOldSearchOptions using bounded, DTD-free node parsing. Preserves unknown
criteria and ambiguous families; no DB writes or query execution. Tested by
LegacySearchXmlTests. SearchXmlAnalyzer composes it before parsing document IDs
(AND/OR), date boundaries/missing dates and work membership into Domain predicates.
Both work names preserve explicit employees under DIV-009; no current identity is
injected during XML repair. Empty is resolved by the executing provider. Every invalid
or unsupported condition remains in the review for explicit DIV-008 confirmation.
No SQL or persistence side effect occurs here. SearchXmlExecutionTests covers
semantics, limits and controller integration; the full criterion catalog is pending.
DistributionSearchTests covers grouped SpreadOut/NotSpreadOut parsing after repair:
one invalid subfilter makes the whole group reviewable, never silently less restrictive.
Title/number XML becomes DocumentTextCriterion. The audited title override uses
contains in both legacy modes; number uses prefix-or-suffix regardless of intext,
and an empty number requires mode=no. New typed conditions default to contains.

JsonFileLoggerProvider is the sole Microsoft ILogger provider injected by Program.
Serilog's bounded non-blocking async sink writes shared size-rolled JSONL parts
inside local-day directories beside the exe by default, with fourteen-day retention.
DailyDirectoryFileSink owns the file consumer's current daily logger and safely
cleans only marked expired directories/reserved parts, without recursive deletion.
StartupCommandLine applies launch overrides after JSON/env, before WPF/database
creation. The optional owned diagnostic console receives sanitized Debug events
on an independent bounded queue without widening the file level/category policy.
DocViewLoggingComposition uses standard Microsoft compliance redactors and Telemetry
EnableRedaction before producer snapshots. Portable classified attributes live in
Application; RuntimeDiagnosticEvents uses generated fixed-template startup events.
SafeDiagnosticFields denies unreviewed field/type pairs; SafeLogState bounds state
and safely extracts exception metadata before sinks. SensitiveNames is supplementary.
ProductionErrorEmailQueue sends admitted Error/Critical HTML reports through
MailKit/TLS only with explicit valid production configuration. Complete method
stacks/inner chains omit raw messages/Data, SQL, credentials and document contents.
One owned off-UI shutdown drains mail/files with finite deadlines; safe counters
expose overload and sink/SMTP failure. See [logging](../../docs/logging.md) and
[ADR 0005](../../docs/adr/0005-common-logging.md); no per-feature/static logger.

The project references Application and its logging abstractions; Domain and
Application must not reference it. Persistence execution has its own DataAccess
assembly. LoggingTests verifies structured scopes and flush/ownership behavior.

ProcessPageRenderer implements IImagePageRenderer using one owned Windows job and
child process, asynchronous binary pipes, bounded responses and a 20-second deadline.
It serializes requests; cancellation kills the active owned child, never another
call's worker while waiting for the gate. No native codec is loaded in this assembly.
ArchiveImagePath preserves ID-derived legacy filenames. ProcessRendererTests verifies
real decoding, malformed/missing-file recovery, active/queued cancellation and shutdown.

LegacyNotificationParser maps bounded ASCII SQL packets (11/12/14) to Application
invalidation hints. UdpNotificationSource owns a single cancellable IPv4 socket,
filters the configured sender IP and awaits receive without polling. The caller owns
its run task and disposes the source. It neither registers SQL subscriptions nor
changes firewall rules. WPF composes it through the neutral receiver port. NotificationTests covers parser
rejection, real loopback delivery and cancellation/socket release.

UdpNotificationSource also implements the neutral INotificationReceiver contract.
UdpNotificationReceiverFactory exclusively reserves a configured IPv4 endpoint in
10300–11299; it does not guess interfaces, install native components or change the
firewall. NotificationSubscriptionSession owns the returned socket through SQL
cleanup. Bounded occupied/reserved-port search runs on the lifecycle worker.

SearchCriteriaXmlEditor owns bounded temporary XML trees behind ISearchCriteriaEditor. It preserves original source on read and unknown metadata on edits; fixed conditions cannot be changed. Compatibility normalization remains separate.

JsonWorkspaceDisplayStore implements IWorkspaceDisplayStore with bounded versioned
JSON and same-directory atomic replacement for OS-user/source display profiles.
The workspace controller serializes writes and owns tasks. This adapter owns streams
and temporary files, applies a five-second I/O deadline, and does not touch registry
or database settings. WorkspaceDisplayTests cover corruption, cancellation and isolation.

SelectedImageFileObserver owns at most sixteen fixed-local-drive FileSystemWatchers
for one selected image. A capacity-one selection/rebind queue owns metadata lookup
and watcher teardown; callbacks publish only document invalidations into the existing
notification queue. Remote paths, file-byte reads, replication and additional polling
timers are excluded. WebFormConfiguration reads bounded explicit trusted HTTP(S)
origins/fallback; empty configuration leaves production pages disabled on the stand.
B10 runtime/contract stand checks pass; see document-content-progress.md for production gates.

DesktopWebSelectionRuntime owns one broker and optional configured loopback
listener for the application lifetime. It starts local prefix registration off
the Dispatcher, refuses unconfigured origins, observes startup on close and
drains endpoints/listener before the broker. Missing port leaves external
selectors unavailable; it does not auto-connect or change machine URL ACLs.

B12 ProcessEditingArtifactProvider implements IEditingArtifactProvider with opaque
picker tokens, one active isolated copy/inspection and eight waiting preparations.
It owns a unique per-instance workspace, immutable local read guards and bounded
retained file/byte accounting. Failed partial cleanup remains registered; disposal
drains preparation and retries only owned files. EditingWorkerTransport verifies
framed metadata/receipt/zero exit and owns deadline/job termination for preparation
and private cleanup. Source paths and raw native errors never enter logs or UI.
TIF/PDF working sources build; other raster imports, edit renderer/writer,
shared-window composition and B12 tests/GUI remain pending in the assignment.
ProcessEditingArtifactProvider.Annotations adds the neutral selected-page metadata
port. It shares one active/eight waiting native budget with draft preview, holds an
owned cancellable artifact reader until actual worker exit and validates complete
Start/Mark/Ready/EOF before returning bounded portable state. Explicit nullable TIFF
source-codepage profile never guesses an unknown encoding. Text/labels/native bytes
are excluded from typed diagnostic events. Full layer renderer/output and B12 GUI
remain pending; successful inspection is not a persistence or fidelity receipt.

EditingWorkerTransport.Output sends versioned bounded PDF preparation frames,
adapting page batches to the 128 KiB byte cap and validating aggregate removal
metadata before serialization. The one-shot worker requires input Finish/EOF and
returns reopened native page metadata followed by Ready/EOF and actual zero exit.
One owned five-minute, 512 MiB job bounds native execution. Provider ownership,
current authority and stamp integration remain the next slice; this private IPC
does not expose a save command or a server receipt.

ProcessEditingArtifactProvider.Output implements the separate native preparation
port using exact provider-owned sealed sources. It holds ordered cancellable
source readers through worker exit, shares one-active/eight-wait preparation
admission, registers the output before dispatch and caps it by the remaining
retained-byte budget. Closed-output geometry/receipt/read-guard checks precede
lease transfer. Failed partials remain registered for finite cleanup/shutdown.
Only included native PDF pages with preserved colour and supported source-layer
policy are currently connected; TIFF, mixed/raster conversion, new AP and Burn
remain explicit unsupported capabilities. No archive/DB write belongs here.
