# B13/B14 producer contracts — current package

## Completion native authority (08.10.2026; additive)

Existing save/acquisition/finished-output contracts remain compatible. B is
adding `INativeDocumentSaveRepository` under Application/DocumentSave with
`DiscoverArchivesAsync(actorId, token)` (the original effectful
`sp_АрхивыИзображенийЛокальные`, bounded32 rows, no retry),
`ReadArchiveAsync(archiveId, actorId, token)`, `CheckAsync(request, token)`,
`DispatchAsync(request, stage, ownedBasename, token)` and
`ReadCommittedAsync(journalEntry, token)`. Persistence owns exact original SQL
RPC/read semantics; Infrastructure owns physical staging and independent file
verification in the existing finite worker/private-artifact ownership system.
No repository method copies files or creates a second artifact/catalog store.
Discovery is separate from recovery: it can initiate original preliminary
replication and is never treated as a read-only probe. `IOriginalArchiveDiscoveryExecutor`
provides that one bounded RPC in DataAccess and preserves dispatch uncertainty.

`IDurableDocumentSaveArtifactVerifier.VerifyAsync(operationId, artifact, token)`
is additive to the existing artifact store. Native shutdown uses independent
private source evidence after the coordinator/views have drained; it does not
require archive Temp to remain after the original server move. Failed verification
retains preparation ownership. No archive cleanup or dispatch is authorized by transfer.

`IArchiveImageDiskOutput` / `ArchiveDiskOutputChoice` / `ArchiveDiskOutputInput`
provide native metadata selection and one owned Download submission. The port
borrows the existing provider, exposes no source stream/path authority, rereads
independent Download rights, and uses existing audit/physical mark/workflow.
`ReadChoicesAsync` is read-only; `ReadRelatedChoicesAsync` explicitly expands direct links of captured documents, returning unchecked choices with their own read origins. `ArchiveDiskOutputInput.Names` optionally captures exact base names by selected choice; empty names keep automatic naming. `RecoverCleanupAsync` cannot repeat an audit or
publication. A's Email/Print consumers continue through their own existing rights.
Current public limits:16 explicit documents/images, local fixed NTFS destination,
copy-name collisions, optional ordered pages for one image and native TIFF/PDF.
These limits are capabilities, not complete legacy/native output acceptance.

Native composition supplies the existing `DocumentSaveCoordinator` and existing
`IDocumentSaveAdmission/Server/Finalization` to consumers with
`DocumentSaveBackend.NativeArchive`. The existing simulator remains explicit
demo/test composition. Failed native admission/RPC never selects simulator.
Current actor/archive eligibility and exact destination revisions are reread;
uncertain results retain the original journal and prohibit content replay.
The installed master runtime does not grant native replacement CAS or ordinary
operator rights. Missing local Net/ACL and external forms remain explicit gates.

A continues through existing save consumers. B owns final shared factory/startup
wiring after exact A handoff; A must not add its own SQL/image rows or artifact
store. Native authority cannot be obtained from a standalone receipt or matching
scalar IDs. The complete phase/evidence matrix is in
`completion-2026-10-08.md`; exact checkpoint implementation/evidence and access
gates are recorded there. Native menus are connected for local new document,
new image and editor SaveAs; replacement/copy/consumer routes have separate gates.

All existing DocumentSaveRequest/Source/Coordinator, finished borrow, OutputPlan,
DiskOutputWorkflow and DiskOutputPorts signatures remain unchanged. A continues
using these existing contracts; Download is never Email/Print authority.

## Additive local finished-artifact bridge

Infrastructure will provide `FinishedLocalDiskOutputSource`, implementing the
existing `IDiskOutputArtifactSource`, with constructor:

```csharp
FinishedLocalDiskOutputSource(ProcessEditingArtifactProvider provider,
    DiskOutputRequest request,
    IReadOnlyDictionary<Guid, DocumentSaveArtifact> finishedByItem);
```

The trusted preparation owner supplies one exact sealed PDF/TIFF descriptor per
reviewed local plan item and keeps the corresponding existing artifact leases
alive until workflow cleanup finishes. This is a small immutable binding map,
not another artifact store. It contains no paths or archive authority. The owner
must produce the bytes from the reviewed page/options graph; the bridge checks
identity/format/page count and the provider's actual seal, not visual fidelity.

Acquisition requires the same request and plan-item object, uses the existing
internal B13 finished borrow and atomically transfers its already-open handle
and independent release hold into FinishedDiskOutputArtifact.BorrowLocal. Failed
transfer disposes only its own borrow. Existing workflow owns the transferred
lease; existing preparation owner still owns the original output lease. Cleanup
order is workflow/borrow, then prepared output, then provider.

Archive sources are refused: native audit plus actual mark preparation is a
separate capability. This API must not be used by A as an Email/Print preparation
or authorization shortcut. No application-facing source path/byte-array API,
second journal/store or new SQL write is introduced.

## Additive local image-folder use case and presentation port

`ILocalImageDiskOutput : IAsyncDisposable` exposes
`Task<OutputSelectionItem> ImportAsync(EditingImportSelection, string, CancellationToken)`,
`Task<OutputPlanResult> ReviewAsync(OutputSelection, CancellationToken)`,
`Task<LocalImageDiskOutputResult> ExecuteAsync(OutputSelection, DiskOutputDestination, CancellationToken)`
and `Task<LocalImageDiskOutputRecovery> RecoverCleanupAsync(CancellationToken)`.
The result contains Review, nullable Batch, Issue and CleanupRequired. Recovery
contains CleanupCompleted and immutable per-item reconciliation observations;
original batch receipts remain unchanged. Missing receipt is not proof of rollback.
This local-only owner consumes explicit image-folder imports, holds snapshots until
close and refuses any archive-source substitution. No A consumer must adopt it.

The portable presentation uses `ILocalImageDiskOutputInteraction` for explicit
picker registrations: `Task<LocalImageDiskOutputImport?> PickSourceAsync(CancellationToken)`
and `Task<DiskOutputDestination?> PickDestinationAsync(string, bool, CancellationToken)`.
Import contains an owned IEditingImportRegistration and display name; destination
registration remains owned by composition until workflow cleanup. No file I/O in
ViewModels/views. Existing public producer interfaces remain unchanged.

## Local Email/Print finished consumers after exact A merge

Additive Infrastructure adapters (no changes to A interfaces):

* `FinishedLocalMailPreparation(ProcessEditingArtifactProvider provider, MailDraft draft,
  IReadOnlyDictionary<Guid, DocumentSaveArtifact> finishedByItem,
  Func<CancellationToken, ValueTask<OutputFactsReadResult>> currentFacts)` implements IMailPreparation.
* `FinishedLocalPrintPreparation(ProcessEditingArtifactProvider provider, PrintRequest request,
  IReadOnlyDictionary<Guid, DocumentSaveArtifact> finishedByItem,
  Func<CancellationToken, ValueTask<OutputFactsReadResult>> currentFacts,
  Func<Guid, CancellationToken, ValueTask<PageFrame>> preview)` implements IPrintPreparation.
* `FinishedLocalPrint : IPreparedPrint` exposes immutable ordered
  `ImmutableArray<FinishedLocalDeliveryArtifact> Artifacts`; each entry contains
  ItemId, already-open read-only Content, Length and ContentType.

The trusted preparation owner must prepare exact options/layout before constructing
these bindings and retain original artifact leases through consumer release. The
adapters transfer the existing finished handle/hold, never reopen paths or store
bytes. They verify provider seals and binding metadata, not driver/layout fidelity.
Independent current Email/Print facts are mandatory on reads and acquisition;
Download rights/audit are never used. Archive inputs and electronic forms are
refused before borrowing: native audit/mark/form contracts remain separate.
Partial acquisition returns a refused prepared owner retaining every acquired hold
for DeliveryCoordinator cleanup; failed release retains the same owner. Preview is
a borrowed finite native-render port, with no synthetic fallback in these adapters.

## Held incoming-file admission (additive producer contract)

`ProcessEditingArtifactProvider.RegisterHeldImport(FileStream source, string format)`
returns the existing `EditingImportChoice`. It borrows an already-open, read-only,
seekable Windows file handle; formats are existing TIF/PDF/JPEG/PNG/BMP identifiers.
The acquisition owner must retain that stream through the awaited B13 preparation
and dispose only after its consumer completes. This API never closes that stream,
reopens its Name/path or grants archive permission. Unconsumed registrations are
disposed normally and share the existing sixteen-registration bound.

On OpenImportAsync, the adapter duplicates the exact held handle into its own
deadline/job-limited preparation worker. That worker owns the duplicate, copies
with the existing 128 KiB bound and inspects actual bytes into the same private
artifact store/lease/cleanup protocol. Original stream position is not an input
selection; preparation reads the complete exact held file. The caller must not
concurrently read or reposition the borrowed handle. Existing path-based picker
registration and all save consumer signatures remain compatible. Unsupported
platform/stream/format or malformed native content refuses before dispatch.
For an overlapped source handle, the worker derives its synchronous read handle
using Windows ReOpenFile on the pinned duplicate, not a pathname; both child
handles remain worker-owned. This preserves identity even if the name is replaced
and does not move asynchronous I/O onto the UI. Sharing/access conflicts refuse.
See the [Windows object-handle contract](https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-reopenfile).

## Acquisition correlation and original B13 recovery

Additive `DocumentSaveRequest.AcquisitionFingerprint` and
`DocumentSaveJournalEntry.AcquisitionFingerprint` are nullable SHA256 strings.
Existing requests/records remain valid without them. Acquisition composition uses
`DocumentSaveAcquisitionCorrelation.Fingerprint(AcquisitionRequest)` on the exact
ordered actor/mode/target/source-version capture, including its random intent ID.
The fingerprint is private correlation metadata, not an authorization token; no
filenames or contents are added to the journal. It is immutable through phases.

`DocumentSaveCoordinator.RecoverAcquisitionAsync(AcquisitionRequest capture,
DocumentSaveBackend backend, CancellationToken token)` uses the existing queue,
journal and recovery probe. Actor, backend and fingerprint must match before any
probe/result is exposed. Missing/mismatched historical correlation stays Unknown;
there is no source reopening, guessed receipt or replay after owner/window restart.
Existing plain RecoverAsync remains unchanged for its original trusted owners.

`SingleFileAcquisitionSaveConsumer(ProcessEditingArtifactProvider provider,
DocumentSaveCoordinator saves, int actorId, DocumentSaveBackend backend,
Func<AcquisitionRequest, LocalDocumentSaveSource, CancellationToken,
Task<DocumentSaveRequest?>> review)` implements IAcquisitionSaveConsumer. It
borrows dependencies, registers one exact held native file, awaits an explicit
review callback (null means cancelled), binds original intent/fingerprint and
calls the original coordinator. The callback performs capture/review only and
must not dispatch a save. Unsupported multi-file selections refuse atomically;
there is no partial batch disguised as a single save. Reconcile calls the
correlated B13 API and never needs the original file handle. Sources are never
deleted, and simulator results are never converted to native archive authority.

`DocumentSaveResult.CleanupRequired` is an additive boolean observation, default
false for existing construction. B13 sets it when either owned preparation or
staging release fails; a confirmed save remains committed but must not be treated
as released resources. Recovery retries original cleanup without dispatch.
The acquisition consumer propagates this as DeliveryIssue.CleanupFailed, including
proven pre-dispatch refusals, so a new import cannot bypass retained cleanup.

For the incoming view's explicit requisites review, Presentation.Core adds
`DocumentSaveCaptureSource(Guid OperationId, LocalDocumentSaveSource Source,
EditingOutputFormat Format)` and optional `DocumentSaveDialogServices.CaptureSource`.
The existing save view then performs the same type/person/warning/current review,
but returns `DocumentSaveViewModel.CapturedRequest` in a distinct Captured state.
It never calls SubmitAsync, reports a save result or consumes/disposes the borrowed
registration. The outer acquisition consumer owns that registration and performs
the original single submission after the actual review window closes. Ordinary
save/fax/editor dialog behavior is unchanged; mixed source modes are refused.

For B18's existing registered fax source, additive
`DocumentSaveDialogServices.CaptureFaxOperationId : Guid?` enables the same
capture-only review while retaining AcquiredFaxSource and mandatory fax/message
defaults. It requires a nonempty ID and an existing acquired fax; local capture
and editor sources cannot be mixed. The outer owner calls FaxSaveWorkflow with
CapturedRequest after the dialog actually closes, retains the operation for
recovery and owns its runtime until actual feature-window shutdown. This is a
composition seam, not a second save engine or a native fax-server capability.

## Ordered held-file batch preparation

Additive `ProcessEditingArtifactProvider.RegisterHeldImports(
ImmutableArray<(FileStream Source, string Format)> sources)` borrows 1–16 distinct
read-only held Windows files in captured order. One registration uses the existing
selection budget. Preparation inspects every source, then combines complete native
page graphs through the existing output worker/store before B13 can dispatch.
TIFF-only batches retain TIFF; any PDF input selects a PDF intermediate. The user's
final TIFF/PDF choice remains the ordinary B13 preparation choice. All intermediate
leases have the same bounded provider ownership/cleanup. Originals remain borrowed.
SingleFileAcquisitionSaveConsumer retains its existing type/API for compatibility
but supports the bounded batch through this additive registration. Reconciliation
binds the existing exact ordered acquisition fingerprint and still never reimports.

## Discoverable original recovery after restart

Additive nullable `DocumentSaveRequest.AcquisitionRecoveryEnvelope` and the same
property on DocumentSaveJournalEntry hold a bounded Windows-current-user protected,
compressed acquisition capture. Maximum 4096 base64 characters; no plaintext
filenames, descriptions or contents enter the phase journal. The Infrastructure
codec authenticates/decompresses with a 128 KiB bound, validates the immutable
fingerprint and actor, and rejects foreign/corrupt/oversize envelopes before use.
This envelope is correlation metadata in the original save journal, not another
save store or an authorization token.

Additive `DocumentSaveJournalEntry.CleanupPending` defaults false for historical
records. New admitted operations set it before the first durable journal write.
Completed/Aborted records remain discoverable while it is true. Original owned
release and a conditional same-terminal-phase journal transition clear it; failure
retains it. A terminal record is moved to the existing journal's terminal area only
after cleanup is recorded. ReadPendingAsync includes these cleanup-pending records.
The immutable acquisition envelope survives all phase/cleanup transitions.

Private incoming composition retains one trusted actor/session scope across window
and process reopen. Startup discovers original pending records, validates protected
captures and uses the existing B13 recovery/completion view before admitting new
input. It does not infer prior effects from a source filename or create a new
request to reconcile an old operation. Native composition requires its separately
configured original authority; the private demo scope does not enable native SQL.
The isolated codec follows Microsoft's [CryptProtectData](https://learn.microsoft.com/en-us/windows/win32/api/dpapi/nf-dpapi-cryptprotectdata)
and [CryptUnprotectData](https://learn.microsoft.com/en-us/windows/win32/api/dpapi/nf-dpapi-cryptunprotectdata)
contracts, with current-user scope, forbidden prompts and owned LocalFree cleanup.

## Physical archive release metadata

Additive Imaging.Contracts `NativeArchiveReleaseMark(int LogId, int ImageId,
int EmployeeId, string Transport = "D")` validates positive real identities and
only legacy disk D/email E codes. Its Value is exactly
`00714D50-<log:X4>#<transport>-<image:X4>-<employee:X4>`. This is private metadata,
never authority, SQL input or diagnostic content. NativeOutputPlan and
NativeOutputBegin gain nullable ReleaseMark properties; existing constructors
and unmarked plans stay compatible. SourcePreparationReply gains nullable
ReleaseMark read-back evidence on Ready only. Parents require an exact match;
an old/ignoring worker cannot produce a marked artifact receipt.

Additive `ProcessEditingArtifactProvider.PrepareMarkedNativeOutputAsync(
DocumentEditingSnapshot graph, ImmutableArray<IEditingArtifactLease> sources,
NativeArchiveReleaseMark mark, CancellationToken token)` uses the same admission,
registered private target, worker and cleanup ownership as ordinary preparation.
The caller must already have confirmed the original audit and current rights.
The worker writes ImageDescription in every included classic TIFF directory or
appends the mark to PDF Keywords, then independently reopens/hashes and reads it
back. Original documents remain unchanged. This operation supplies no fake audit
and does not itself enable native archive/UI release.

The PDF metadata adapter uses PDFsharp Core 6.2.4 (MIT, isolated Imaging only,
no drawing API). Its [reader](https://github.com/empira/PDFsharp/blob/v6.2.4/src/foundation/src/PDFsharp/src/PdfSharp/Pdf.IO/PdfReader.cs)
loads indirect objects before returning, permitting a rewrite of the exclusively
owned private stream without another temporary store. Admission is at most 64 MiB
and 1024 pages inside the existing 512 MiB/five-minute native job. Encrypted,
signed and interactive-form PDFs are refused before metadata modification.
Independent PDFium reopen verifies Keywords and original page geometry/count;
focused native tests additionally compare appearance/layers and source hashes.
Larger/broader PDFs explicitly refuse this mark capability. TIFF modification
retains raw tag entries/strip offsets and uses bounded directory buffers.

Additive `ArchiveDiskReleaseFacts(ProcessEditingArtifactProvider provider,
IDocumentContentReader content, DocumentReleaseAdmission admission,
DocumentReadContext origin, IReadOnlyDictionary<Guid,
(DocumentImageMetadata Image, IEditingArtifactLease Lease)> sources)` implements
IDiskOutputReleaseFacts. Existing exact-origin content reads compare the complete
captured image record, current catalog availability and the held provider seal;
independent fresh release rights come from the existing admission primitive.
No edit permission is substituted for Download, no new SQL query/workflow exists,
and captured ContentVersion is retained only while all these facts still match.

Additive `AuditedArchiveDiskOutputSource(ProcessEditingArtifactProvider provider,
DiskOutputRequest request, ArchiveDiskReleaseFacts facts,
DocumentReleaseAdmission admission, IReadOnlyDictionary<Guid,
IEditingArtifactLease> sources, int employeeId, string machineName,
string destinationDirectory)` implements IDiskOutputArtifactSource/IAsyncDisposable.
It binds one exact bounded archive batch, freshly reviews before the original
five-target audit, retains its actual admitted/unknown result, rechecks after it,
prepares/read-backs marked bytes and transfers the existing finished handle/hold.
The existing DiskOutputWorkflow performs another final fresh review before the
publisher effect. One acquisition/audit attempt per item: Unknown never receives
an invented identity or automatic retry. AuditObservations exposes safe original
typed observations; successful/failed preparation cleanup retains owned leases
until release/close succeeds. Ports/held original leases are borrowed. Native
composition still requires actual source origin, configured original SQL adapters,
authenticated employee and a trusted matching destination registration/directory.

This initial ArchiveDiskReleaseFacts binding represents an immutable unchanged
archive snapshot (EditingRevision=0), with explicit page/options capture. An active
edited graph requires its own current-editor revision observation; nonzero revisions
are refused as unsupported rather than treating a captured revision as fresh.

## Inspected UDC Return into the original B13 owner

Source inspection confirms the optional second number in legacy UDC filename
`#document#type.tif` is passed as `printed` to DocImageDALC.DocImageInsert, hence
`@КодПечатнойФормы`, **not** `@КодТипаДокумента`. MainFormDialog's first number is
the existing document ID. Type=0 follows NewImage; positive Type follows PrintedForm
with that exact current form ID. Native printer profile/job/callback correlation
and the unavailable-document legacy fallback require their configured authority.

Additive `HeldUdcSaveRequestFactory(ProcessEditingArtifactProvider provider,
UdcReturnRequest captured, FileStream heldSource, DocumentSaveBackend backend,
Func<UdcReturnRequest, LocalDocumentSaveSource, CancellationToken,
Task<DocumentSaveRequest?>> review)` implements IUdcSaveRequestFactory/IAsyncDisposable.
It binds one exact inspected callback, independently verifies held TIFF bytes/page
count, borrows that existing sealed snapshot, and retains a real local registration
through the original UdcReturnWorkflow submission. The review callback captures
requisites/current target only, never dispatches. Wrong actor, target, operation,
form mapping, backend, format or partial-page selection refuses before save.
CapturedRequest retains the original immutable request for exact-owner recovery.
Close follows UdcReturnWorkflow drain, retries owned snapshot/hold cleanup, and
never closes/deletes/moves the caller's original file. There is no second save store.
Native Return remains disabled without the real successful job/inspected callback
binding; a picked filename, simulated print receipt or source version is insufficient.
The initial in-process producer bridge did not provide native fresh-process UDC
recovery. The durable composition below now supplies that connection; real UDC v6
job/profile/callback acceptance remains USER_DEFERRED, not a tested-driver claim.

### Durable actual UDC dispatch and native Return composition

`FileUdcJobStore` persists original `UdcPrintCapture`/actor/printer/request SHA256,
one-way DispatchStarted, real JobId and one-way ReturnStarted in current-user
DPAPI metadata. Capacity4096,16KiB plaintext, strict bounded JSON, per-intent exclusive
local file handle, reparse-ancestor refusal, durable flush before atomic replace.
No capture eviction, artifact store, SQL table, shared agent mutex or printer write.
`UdcPendingJob.IsValid` now requires the exact canonical nonce basename;
`TryReadIntent` only derives an exact protected-journal lookup, never save authority.

`DurableUdcPrintAdapter` supplies an additive B-owned IPrintAdapter/IPrinterCatalog
wrapper. It captures the actual request created by A's PrintViewModel at Submit,
not the initial window draft GUID. Before entering the original isolated adapter
it durably records capture/dispatch. Only actual observed numeric spooler IDs are
bound; another job/actor/target/form cannot replace them. Restart Reconcile queries
the original nonce job title without Submit/audit. Close drains retained adapters,
failed cleanup retains its same owner for explicit retry. A consumer/view files
are unchanged. Original Print rights, fresh native facts, LogPrint and layout apply.

Native Program enables this wrapper only with DOCVIEW_NATIVE_UDC_ENABLED=1 in
addition to explicit DOCVIEW_NATIVE_PRINTER. Submission still requires
DOCVIEW_NATIVE_PRINT_ENABLED=1. No queue/profile/callback settings are rewritten.
PrintFeatureFactory's existing Return callback now routes an accepted original
intent to NativeDocumentSaveDesktop. Legacy single quoted OutFile argument also
routes after authenticated workspace initialization; it cannot use current selection.
Private metadata root: LocalApplicationData/DocView/NativeUdc/<actual actor>.

Native Return holds the per-intent lease through inspection/review/save/cleanup,
validates original actor/executable/queue/path and the actual completed job/v6
profile/held TIFF, and uses fresh explicit DocumentNodeContext(original document)
reads before/after capture-only native rendition review. Type0 is NewImage; positive
Type is exact PrintedForm, subject to the existing native capability gates.
`UdcReturnAdmissionFactory` durably records ReturnStarted after reviewed request
validation, immediately before original UdcReturnWorkflow→B13 Save. Repeat callback
or restart with that barrier reads only original actor/backend/doc/form/mode journal
and calls exact B13 Recover. Missing journal after a barrier remains unresolved;
no reconstructed request, fallback new document, Print/Save/audit replay or deletion.
The original callback TIFF survives. Failed source cleanup retains the desktop owner
and lock until retry; parent close joins it before the shared provider is disposed.

DIV-146 documents this original-job-only capability. Disappeared/completion-unproven
spooler jobs, external unregistered legacy basenames, printed replacement without
native authority and real driver/profile behavior remain explicit gates. Numeric
job alone is submission evidence, not completed-file/save proof. Native UDC v6
acceptance remains user-deferred; available tests use actual Windows DPAPI/local
sharing/held TIFF worker and explicit fake spooler/simulator target authority.

## Connected archive mutation review, before implementation

Additive Presentation.Core `DocumentArchiveReviewKind` contains Merge,
DocumentDelete and ElectronicFormDelete. `DocumentArchiveReviewOutcome` contains
Cancelled, Conflict, Denied and CapabilityUnavailable; none is a mutation success.
`IDocumentArchiveReviewInteraction : IDocumentMergeChoiceInteraction` adds
`Task<bool> ConfirmDeletionAsync(DocumentArchiveReviewKind kind,
DocumentMergeFacts target, CancellationToken token)`, returning only explicit Yes.
`DocumentArchiveReviewViewModel(kind, first, second, IDocumentSaveTargetCatalog,
interaction, ILoggerFactory)` owns review/confirmation and independent fresh
full-facts reads with ten-second deadlines. Second is required only for Merge.
It exposes the existing optional MergeChoice, captured First/Second, Outcome,
Status and ConfirmCommand. Dispose cancels and joins its commands and choice.

Default optional `IDocumentSaveStandInteraction.CanReviewArchiveMutations=false`
and `ReviewArchiveMutationAsync(kind, token)` preserve existing implementers.
The connected stand uses actual selected catalog captures and a separate second
chooser; review never changes the first target or creates an operation. Known
images/persons/signatures are shown; links/memberships/messages/financial/form
transfer inventory remains explicitly unknown. Explicit accepted choices are
rechecked for both targets, then report unavailable master capability. Document
and electronic-form deletion have distinct captured prompts and no write port.
The missing master procedure body and form trigger's ambient transaction effects
remain native gates. No synthetic successful merge/delete receipt is introduced.

## B-MERGE-R08 terminal acquisition recovery, before implementation

Additive `DeliveryTerminalEvidence(IntentId, Fingerprint, Authority)` represents the original
producer's verified terminal absence of business effects, not a query refusal.
`DeliveryReconciliation(Receipt, TerminalEvidence = null)` carries that observation.
`IAcquisitionSaveConsumer.ReconcileWithEvidenceAsync(request, token)` defaults to
the existing query with no evidence. Only the B13 consumer opts in, after matching
the original actor/backend/ordered capture against its journal and observing
`Aborted` with `NotStarted`. Missing, denied, unconfirmed and nonterminal records
cannot create evidence. Existing mail/print/fax reconciliation stays unchanged.

`IAcquisitionSaveConsumer.RecoveryAuthority` defaults to null (no terminal proof).
B13 binds its stable private authority key to backend and actor, independently of
the acquisition fingerprint. Persisted evidence cannot be reused by another backend.
`DeliveryCoordinator.ReconcileVerifiedAsync(id, fingerprint, query, token, authority)` checks
the original dispatched delivery capture, validates the correlated evidence, and
durably CAS-records `DeliveryAttempt.VerifiedNotStarted` (default false) and
`TerminalAuthority` (default null). CAS refusal
or storage failure returns Unknown. It never prepares or submits sources. The
existing delivery journal persists this additive field; no new save store exists.
A clean verified terminal receipt can be reopened without replay; retained cleanup
requires another explicit recovery/cleanup action against its original owner.
Acquisition recovery exposes NotStarted/CleanupFailed for explicit reconciliation,
blocks new import until cleanup succeeds, and admits a new intent only through
BeginNewImport. An old intent remains reserved even after terminal refusal.

## B-MERGE-R08-R2-WIRING desktop composition, before implementation

The existing DemoIncomingDesktop wrapper forwards the complete evidence query to
its original lazy B13 consumer after EnsureAsync, using the unchanged capture and
cancellation token. Its RecoveryAuthority is available without starting initialization
and binds the same fixed simulator backend/actor used to construct that consumer.
No receipt-only query can manufacture terminal evidence. No new public contract,
producer, store or recovery workflow is introduced. The regression uses the actual
wrapper and AcquisitionFeatureFactory/window with a private controlled original B13
admission/cleanup fault; any fixture substitution is identified in its receipt.

Additive collision contract (2026-10-08): ArchiveDiskOutputInput.Collision defaults
to CopyName; explicit Replace/Skip/Cancel use DiskOutputCollisionIntent. Skip emits
ExistingFileSkipped; collision Cancel stops later batch items as NotAttempted.
Caller cancellation keeps its existing per-item Cancelled results. Replace requires
local NTFS and exclusion of original archive roots; unknown UNC aliases deny it.
No transport rights or original audit semantics are combined.

Current-editor Download (2026-10-08): EditingDownloadPreparation captures the existing
draft ID/revision/baseline and DocumentSaveSelection, then transfers one independent
artifact through the original registry/session queue. It does not dispatch Save,
reset dirty/checkpoint, grant Download rights or introduce another artifact store.
ArchiveImageDiskOutput accepts this optional owner/registry; original source seal
and current archive metadata remain separate from prepared editor bytes. Output
facts bind the materialized lease and captured revision; original Download audit,
mark/read-back and finished holds stay unchanged. Related expansion is disabled
for this single captured editor intent. Cleanup joins preparation before disposing.
Native incoming/scanner composition after exact A merge: DOCVIEW_INCOMING_ROOT is an
explicit local/UNC source, no native simulator fallback. Native B13 consumer exposes
b13:NativeArchive:actor numeric authority before initialization and delegates original
protected reconcile evidence to SingleFileAcquisitionSaveConsumer. New-document
review captures held imports only; existing coordinator performs one native dispatch.
Scanner chooser uses actual native-print-worker/WIA discovery; capture default OFF,
DOCVIEW_WIA_CAPTURE_ENABLED=1 plus explicit device selection required. Scanner batch
retains its source across review; ordered transfer files are checked against actual
held metadata. B13 input remains bounded to 16 files per explicit import.

Native Email/Print composition (user-directed completion/logging): ArchiveMailPreparation
and ArchivePrintPreparation capture real archive metadata/seals and independent
CanEmail/CanPrint. No Download admission substitute. Email creates the original
image×recipient LogEmail matrix, marks each attachment with its final recipient's
actual LogID/#E, and transfers existing finished handles through A's consumer.
FileMailAuditIntentStore persists only DPAPI-protected intent/actor/fingerprint/
actual row IDs/correlation metadata; after restart the EWS callback updates those
original rows, never repeats INSERT/send. Pending audit after lost reply refuses.
ArchiveMailArtifactAccess is a technical facade on the same ProcessEditingArtifactProvider;
FinishedLocalDeliveryArtifacts keeps original single transfer/partial cleanup.
Email public plan/captured pages cannot be substituted; selected flags may change.
Native composer/history factories now use the actual main image/origin/actor, real
EwsMailboxClient and original SqlMailConversationCatalog. Parent close awaits child
drain, then preparation/EWS/HTTP disposal. AllowResponses is explicit (DIV-144),
with fresh native membership callback and captured history origin/image.

Functional additive seams: MailFeatureFactory composer/history optional cleanup
callbacks and MailHistoryWindow optional releaseSource argument. The latter is a
functional lifetime change to an A visual-whitelist view; no layout/style edits.
Coordinator/A should preserve this constructor seam when accepting visual work.
By the user's project-wide logging instruction EwsMailboxClient also has a final
optional ILogger argument; default NullLogger preserves existing callers/protocol.
Typed HTTP/protocol/stream failure events feed the common provider. No consumer
business flow, SQL pattern, retry policy or SOAP payload contract is changed.

Native fax shared integration now binds Program/MainWindow incoming/outgoing menu
to actual SqlNativeFaxAccess/SqlFaxWorkspaceStore and DirectoryFaxFileLocator.
Configure DOCVIEW_FAX_IN_FOLDER_ID / DOCVIEW_FAX_OUT_FOLDER_ID with actual positive
IDs from the authorized original view. Roots come only from that view, including
SID-dependent roles21/102 for incoming; filesystem and actual SQL write ACLs remain
independent. No sysadmin-derived grant or fabricated fax/archive identity.
NativeDocumentSaveDesktop owns NativeFaxSourceRegistry through save-queue shutdown
and durable transfer. It borrows original reads only during capture; its immutable
finished-hold denies write/delete and must not reacquire its already held reader.
Common capture-only save review retains mandatory message/defaults/transfer date;
FaxSaveWorkflow submits the original request, original SQL association finalizes it.
Acquisition facts remain FaxAcquisitionContext; saved document origin is native Work.
Additive DocumentFaxSaveFacts.SourceFileName is private read-only change evidence;
native SQL capture and final admission use the original FileName column. No write.
Native fax view reuse is functional composition only; FaxWindow layout untouched.
Pinned operation recovery never recaptures a file or submits Save a second time.
Native unsaved-fax Mail is connected as described below; telephony dispatch still
requires the original configured job/reconciliation contract. A filename or folder
visibility cannot enable either transport. Durable UDC binding is connected as
described above, with real driver acceptance separately deferred.

Under the user's common logging scope NativePrintProcess adds a final optional
ILogger<NativePrintProcess> argument; existing callers keep NullLogger behavior.
No A consumer/driver behavior is changed. Program and the B-owned scanner wrapper
pass the common logger; safe transport/cleanup causes are recorded before existing
closed refusal/Unknown conversion. Dependency RequestId scope preserves its parent
OperationId. Post-commit finalization/follow-up diagnostics retain confirmed masks
and actual safe causes, with no SQL retry or optional-action replay.

B file-sharing diagnostic extension: SourcePreparationReply, PrivateArchiveStageReply
and PrivateArtifactCleanupReply have optional FileFailureHResult (error-only Windows
HRESULT, validated by WorkerFileFailure). No success authority/version/backend/DB
pattern changed. HeldUdcSaveRequestFactory and LocalDiskOutputPublisher accept final
optional ILogger arguments. Consumer APIs remain compatible; parent operation scope
now survives nested editing preparation. Original Kesco.Log email XSLT is unchanged.

UI-THUMB-EMPTY is implemented/pushed in b06092a: 22 portable tests +20 real WPF
synthetic-port phases pass, private guard released. This functional change touches
shared viewer/editor only, not A's57 reserved views. UI-FAX-DISPLAY source inspection:
FaxPropertyEdiorControl/PropertiesFaxDialog merely host labels; actual FaxFillClass
uses local time + ObjectToString (midnight dd.MM.yyyy, otherwise current-culture
DateTime), archive-association captions from resources. FaxesStyle uses Saved as a
boolean presentation and raw Status for coloring, not a localized status dictionary.
No guessed mapping of -1 into a delivery receipt/status was introduced. FaxWindow
visual metadata remains reserved A; projection/layout follow-up remains separately
coordinated rather than changing its raw workflow identities or current A view.

## Final available-package handoff, 09.10.2026

Native Save's existing Work/Open/Message/Remember/Navigate choices now reach the
portable immutable request instead of disabled presentation controls. Open-in-new-
window is available only with ContinueOnDesktop; disabling Work clears navigation
and requires the original message choice. Mandatory acquisition message cannot be
unchecked. Choices freeze after capture/submission. Storage0 is the original
no-paper-original sentinel, never a positive OriginalStorageId: checking PaperOriginal
without a positive location still fails validation. SqlCatalogStore.Lookups.cs is
unchanged; the authorized zero row exists only on the test SQL server.

Both UDC startup callback and Print Return use ReturnUdcAndOpenAsync: confirmed actual
IDs may refresh/open the saved document. Optional navigation failure appends a safe
follow-up issue; resource cleanup failure retains owners and sets CleanupRequired on
an already observed B13 result. Neither failure discards committed IDs or permits a
second Print/Save. Real UDC v6 callback/job/driver acceptance remains user-deferred.

DIV-147 precedes the native fax-mail producer. NativeFaxMailPreparation borrows an
actual authorized held FaxFolder read only while capturing into the existing imaging
provider. It checks current fax identity/version and the original independent
unsaved Email bit before and after capture/preparation. It creates neither archive
identity nor LogEmail/#E. FileMailAuditIntentStore adds optional protected Fax metadata
and CaptureFaxAsync/ReadFaxAsync, binding original mail intent/actor/fax/version
before send; archive matrix/correlation behavior remains unchanged. NativeFaxMailTransport
passes the original EWS receipt and marks only matching Accepted outcomes through
SqlFaxMailResendMarker's original Status=-1 update. Restart reconciliation reads the
same protected capture and never sends again; mark failure preserves Accepted.

Program/NativeFaxDesktop create the existing A composer only when explicit native
EWS configuration and independent Email authority exist. Actual Closed completion
is awaited before releasing the borrowed original; parent close drains child,
delivery, source holds and preview owners. No original fax file is deleted. Native
fax folders/rows are absent on this stand, so this code is contract/real-file tested,
not native fax UI/EWS accepted. A consumer/layout changes are not part of this handoff.

Common-logging additions to A-owned adapter code are final optional logger arguments
on DirectoryIncomingFileSource and SqlFaxMailResendMarker; original caller behavior,
SQL statements and protocols are unchanged. Local incoming/fax reads report the
actual numeric sharing cause before Busy/Unavailable translation. Numeric FaxId is
an explicit safe diagnostic field; filenames, roots, sender/recipient and body are
absent. B13 presentation/owned-close failures now pass the actual exception into
the common safe provider, including original operation IDs where already available.
No raw exception text enters JSON or the byte-identical legacy Kesco.Log letter.
