using System.Collections.Immutable;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Prepares an independent output-copy source from one exact live editor revision.</summary>
public sealed record CaptureEditingOutputCopy(long ExpectedRevision, ImmutableArray<Guid> Pages) : EditingRequest, IEditingRevisionRequest;

/// <summary>Owns exact finished editor bytes and the original revision observer, without archive save authority.</summary>
public sealed class EditingOutputCopyCapture : IAsyncDisposable
{
    private readonly DocumentEditingSubscription observer;
    private readonly long revision;
    private bool disposed;
    internal EditingOutputCopyCapture(IEditingArtifactLease artifact, DocumentEditingSubscription observer, long revision)
    { Artifact = artifact; this.observer = observer; this.revision = revision; }
    /// <summary>Borrowed sealed source; the copy owner retains it through every downstream reader.</summary>
    public IEditingArtifactLease Artifact { get; }
    /// <summary>Original caller's current graph revision/availability; later edits cannot silently retarget this copy.</summary>
    public bool IsCurrent => !disposed && observer.Current is { IsClosed: false, State.Availability: DocumentEditingAvailability.Available } current && current.State.Graph.Revision == revision;
    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    { if (disposed) return; await Artifact.DisposeAsync().ConfigureAwait(false); await observer.DisposeAsync().ConfigureAwait(false); disposed = true; }
}
