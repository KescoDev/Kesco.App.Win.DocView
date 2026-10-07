using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>One explicitly chosen local image, owning its unused opaque registration until import completes.</summary>
public sealed record LocalImageDiskOutputImport(IEditingImportRegistration Registration, string DisplayName);

/// <summary>Platform interaction and resource owner, borrowed by the portable output model.</summary>
/// <remarks>Paths remain UI input to the technical destination registry, never publication authority.
/// Disposal drains the use case before releasing destination registrations and native providers;
/// a failed disposal retains the same owner for a later explicit close.</remarks>
public interface ILocalImageDiskOutputInteraction : IAsyncDisposable
{
    /// <summary>Returns a cancellable explicit choice, without publishing output.</summary>
    Task<LocalImageDiskOutputImport?> PickSourceAsync(CancellationToken token);
    /// <summary>Validates and registers an explicitly confirmed unsynced local destination.</summary>
    Task<DiskOutputDestination?> PickDestinationAsync(string path, bool confirmedUnsyncedLocal, CancellationToken token);
}
