using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Infrastructure;

/// <summary>Technical native Email preparation over the existing artifact provider, never a grant of transport rights.</summary>
public interface IArchiveMailArtifactAccess : IEditingArtifactProvider, IEditingArtifactCacheValidator
{
    /// <summary>Prepares exact pages with an already confirmed original LogEmail #E mark; keeps original read-only.</summary>
    Task<IEditingArtifactLease> PrepareMarkedNativeOutputAsync(DocumentEditingSnapshot graph,
        ImmutableArray<IEditingArtifactLease> sources, NativeArchiveReleaseMark mark, CancellationToken token);
    /// <summary>Transfers existing finished read handles; partial acquisition also returns its cleanup owner.</summary>
    ValueTask<IArchiveMailFinishedHold> AcquireMailFinishedAsync(
        ImmutableArray<(Guid Item, DocumentSaveArtifact Artifact)> bindings, CancellationToken token);
}

/// <summary>Existing finished streams retained through transport; a refused partial hold still requires release.</summary>
public interface IArchiveMailFinishedHold
{
    /// <summary>Closed acquisition result; no send is permitted unless None and all attachments are present.</summary>
    DeliveryIssue Issue { get; }
    /// <summary>Exact ordered read-only handles; caller never reopens paths or modifies stream bytes.</summary>
    ImmutableArray<FinishedLocalDeliveryArtifact> Artifacts { get; }
    /// <summary>Awaited idempotent cleanup; failed holds remain owned for explicit close retry.</summary>
    ValueTask ReleaseAsync(CancellationToken token);
}

public sealed partial class ProcessEditingArtifactProvider : IArchiveMailArtifactAccess
{
    /// <inheritdoc />
    public async ValueTask<IArchiveMailFinishedHold> AcquireMailFinishedAsync(
        ImmutableArray<(Guid Item, DocumentSaveArtifact Artifact)> bindings, CancellationToken token) =>
        await FinishedLocalDeliveryArtifacts.AcquireAsync(this, bindings, token).ConfigureAwait(false);
}
