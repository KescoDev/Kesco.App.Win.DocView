# B13/B14 producer contracts — current package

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
