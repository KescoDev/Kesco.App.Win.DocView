using System.Collections.Immutable;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Review and actual publication are separate results; an absent receipt never proves rollback.</summary>
/// <remarks>CleanupRequired retains the existing owner even when some files were published. UI must show
/// individual batch outcomes and must not turn a partial/unknown result into a new automatic submission.</remarks>
public sealed record LocalImageDiskOutputResult(OutputPlanResult Review, DiskOutputBatchResult? Batch,
    DiskOutputIssue Issue, bool CleanupRequired);

/// <summary>Explicit later observations, separate from the immutable original batch receipt.</summary>
public sealed record LocalImageDiskOutputRecovery(bool CleanupCompleted, ImmutableArray<DiskOutputItemResult> Observations);

/// <summary>Window-owned local image-folder output, independent of archive identities, SQL audit and other transports.</summary>
/// <remarks>Only explicit image-folder picker registrations enter this route. Implementations retain inspected
/// immutable sources, prepare with the existing codec owner and keep quarantined cleanup until explicit recovery.
/// Caller owns each awaited operation and must successfully dispose this owner before its artifact provider.</remarks>
public interface ILocalImageDiskOutput : IAsyncDisposable
{
    /// <summary>Consumes an explicit opaque selection and returns metadata only; no output file is published.</summary>
    Task<OutputSelectionItem> ImportAsync(EditingImportSelection selection, string displayName, CancellationToken token);
    /// <summary>Reviews fresh source facts without creating an output, audit or settings write.</summary>
    Task<OutputPlanResult> ReviewAsync(OutputSelection selection, CancellationToken token);
    /// <summary>Prepares the exact reviewed pages/options then publishes to an already registered local destination.</summary>
    Task<LocalImageDiskOutputResult> ExecuteAsync(OutputSelection selection, DiskOutputDestination destination, CancellationToken token);
    /// <summary>Explicitly reconciles uncertain local effects and retries only owned cleanup, never publication.</summary>
    Task<LocalImageDiskOutputRecovery> RecoverCleanupAsync(CancellationToken token);
}
