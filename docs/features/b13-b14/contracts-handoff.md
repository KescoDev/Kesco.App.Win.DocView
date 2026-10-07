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
