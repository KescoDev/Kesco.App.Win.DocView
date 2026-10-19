using DocView.Imaging.Contracts;

namespace DocView.Infrastructure;

/// <summary>Trusted standalone runtime configuration, separate from native database/archive and operational logs.</summary>
/// <remarks>Composition selects local private roots and a marked stand archive, never arbitrary UI paths.
/// Null private roots select the corresponding per-user protocol defaults; TEMP fixtures retain exact scope
/// validation. SourceCodePage is an explicit captured TIFF profile, not a guessed document encoding.</remarks>
public sealed record StandDocumentSaveRuntimeOptions(string WorkerExecutable, string EditingWorkspaceRoot,
    string StandRoot, int ActorId, int ArchiveId, StandSaveDirectory Directory, string? CatalogRoot = null,
    string? JournalRoot = null, string? ArtifactRoot = null, int? SourceCodePage = null)
{
    /// <summary>Optional explicit simulator fault port used by acceptance tests; native composition never consumes these options.</summary>
    /// <remarks>The runtime awaits the callback under its existing finite operation deadline. It is not a retry policy.</remarks>
    public Func<StandSaveFaultPoint, Guid, CancellationToken, Task>? Fault { get; init; }

    /// <summary>Validates immutable trusted paths/fixtures before any worker, catalog or source IO.</summary>
    public void Validate()
    {
        if (ActorId <= 0 || ArchiveId <= 0 || SourceCodePage is <= 0 ||
            string.IsNullOrWhiteSpace(WorkerExecutable) || !Path.IsPathFullyQualified(WorkerExecutable) || WorkerExecutable.Length > 2048 ||
            string.IsNullOrWhiteSpace(EditingWorkspaceRoot) || !Path.IsPathFullyQualified(EditingWorkspaceRoot) ||
            EditingWorkspaceRoot.StartsWith(@"\\", StringComparison.Ordinal) || EditingWorkspaceRoot.Length > 1900)
            throw new ArgumentException("Invalid standalone runtime configuration.");
        ArgumentNullException.ThrowIfNull(Directory); Directory.Validate();
        _ = PrivateArchiveStageProtocol.ValidateStandRoot(StandRoot);
        _ = PrivateStandCatalogProtocol.ValidateRoot(CatalogRoot ?? PrivateStandCatalogProtocol.DefaultRoot);
        _ = PrivateJournalProtocol.ValidateRoot(JournalRoot ?? PrivateJournalProtocol.DefaultRoot);
        _ = PrivateSaveArtifactProtocol.ValidateRoot(ArtifactRoot ?? PrivateSaveArtifactProtocol.DefaultRoot);
    }

    /// <summary>Excludes private filesystem scope and directory labels from accidental diagnostics.</summary>
    public override string ToString() => nameof(StandDocumentSaveRuntimeOptions);
}
