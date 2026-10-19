using System.Collections.Immutable;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Exact native archive image choice captured through original visibility and property readers.</summary>
/// <remarks>No write or release authority. Full metadata is reread before original acquisition and publication;
/// captions, numeric IDs and editing permission never replace independent Download rights.</remarks>
public sealed record ArchiveDiskOutputChoice(Guid Id, DocumentReadContext Origin, DocumentImageMetadata Image,
    int? MainImageId, DocumentPropertySnapshot Properties)
{
    /// <summary>Suppresses document requisites in incidental diagnostics.</summary>
    public override string ToString() => nameof(ArchiveDiskOutputChoice);
}

/// <summary>One immutable disk-output input; directory text is resolved only by the technical registration owner.</summary>
public sealed record ArchiveDiskOutputInput(ImmutableArray<Guid> Selected, string Directory, bool ConfirmedLocal,
    string Reason, EditingOutputFormat? Format, ImmutableArray<int> Pages)
{
    /// <summary>Independent explicit approval for an existing UNC destination; does not weaken local NTFS capability checks.</summary>
    public bool ConfirmedNetwork { get; init; }
    /// <summary>Optional exact base names by selected choice, without extensions. Empty values keep automatic names.
    /// Names are reviewed by the existing output planner; paths are never accepted as file names.</summary>
    public ImmutableDictionary<Guid, string> Names { get; init; } = ImmutableDictionary<Guid, string>.Empty;
    /// <summary>Explicit destination collision choice; default preserves original copy-name behavior.</summary>
    public DiskOutputCollisionIntent Collision { get; init; } = DiskOutputCollisionIntent.CopyName;

    /// <summary>Suppresses user paths and reason in incidental diagnostics.</summary>
    public override string ToString() => nameof(ArchiveDiskOutputInput);
}

/// <summary>Owned native archive selection/output seam; one submission and original audit observations per instance.</summary>
public interface IArchiveImageDiskOutput : IAsyncDisposable
{
    /// <summary>Loads a bounded, explicit image inventory without acquiring files, auditing or filtering away denied choices.</summary>
    Task<ImmutableArray<ArchiveDiskOutputChoice>> ReadChoicesAsync(DocumentReadContext origin, ImmutableArray<int> documentIds, CancellationToken token);
    /// <summary>Explicitly expands direct links of already captured documents, preserving each related read origin.
    /// Returns only newly captured choices, without selecting them, auditing or acquiring content.</summary>
    Task<ImmutableArray<ArchiveDiskOutputChoice>> ReadRelatedChoicesAsync(ImmutableArray<int> documentIds, CancellationToken token)
        => Task.FromException<ImmutableArray<ArchiveDiskOutputChoice>>(new NotSupportedException("Related selection is unavailable."));
    /// <summary>Captures pages/order/format; original audit and physical mark precede guarded independent publication.</summary>
    Task<DiskOutputBatchResult> ExecuteAsync(ArchiveDiskOutputInput input, CancellationToken token);
    /// <summary>Retries only cleanup through the original workflow, never audit/preparation/publication.</summary>
    Task<bool> RecoverCleanupAsync(CancellationToken token);
}
