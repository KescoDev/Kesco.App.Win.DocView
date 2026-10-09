using DocView.Domain;

namespace DocView.Application;

/// <summary>Owns one exact finished editor output for Email or Print, independently of Download authority.</summary>
/// <remarks>Reuses the existing neutral captured-graph preparer and its reservations; its historical Download name
/// does not confer Download permission or create a Download audit. The output is independently owned, with no dirty
/// checkpoint, archive save or reread of original bytes. Mutation/freeze/close of the draft invalidates later release.
/// The transport producer still must recheck its own original SQL rights/audit and drain borrows before Dispose.</remarks>
public sealed class EditorTransportOutputCapture : IAsyncDisposable
{
    private readonly EditingDownloadPreparation output;
    private readonly SemaphoreSlim gate = new(1, 1);
    private DocumentEditingSubscription? observer;
    private bool attempted, disposed;
    /// <summary>Captures immutable origin, archive baseline, exact draft revision and page/crop options only.</summary>
    public EditorTransportOutputCapture(EditingDocumentSaveSource source, DocumentSaveSelection selection, OutputTransport transport)
    {
        if (transport is not (OutputTransport.Email or OutputTransport.Print)) throw new ArgumentException("Email or Print transport required.");
        if (selection is null || selection.RetainPageRemainder) throw new ArgumentException("Independent output selection required.");
        selection.Validate(); output = new(source, selection); Transport = transport;
    }
    /// <summary>Closed intended release channel; never interchangeable with Download.</summary>
    public OutputTransport Transport { get; }
    /// <summary>Original authority/revision capture, not a server commit or current release permission.</summary>
    public EditingDocumentSaveSource Source => output.Source;
    /// <summary>Exact stable included/selected pages and optional fragment.</summary>
    public DocumentSaveSelection Selection => output.Selection;
    /// <summary>Exact selected/cropped graph retained before physical preparation; no checkpoint or mutation.</summary>
    public DocumentEditingSnapshot? CapturedGraph { get; private set; }
    /// <summary>Thread-safe observed graph validity; each producer combines this with fresh transport authority.</summary>
    public bool IsCurrent
    {
        get
        {
            var current = Volatile.Read(ref observer)?.Current;
            return !Volatile.Read(ref disposed) && current is { IsClosed: false } && current.State.Availability == DocumentEditingAvailability.Available &&
                current.State.Graph.Revision == Source.GraphRevision;
        }
    }
    /// <summary>Prepares once through the sole editor consumer; the returned physical lease is borrowed until disposal.</summary>
    public async Task<IEditingArtifactLease> PrepareAsync(DocumentEditingOwnerRegistry owners, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(owners);
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (attempted) throw new InvalidOperationException("Transport capture already attempted.");
            attempted = true;
            observer = await owners.ObserveTransportOutputAsync(Source, token).ConfigureAwait(false);
            if (!IsCurrent) throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            CapturedGraph = DocumentSaveGraphPolicy.Capture(observer.Current.State.Graph, Selection);
            var artifact = await output.PrepareAsync(owners, token).ConfigureAwait(false);
            if (!IsCurrent) throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            return artifact;
        }
        finally { gate.Release(); }
    }
    /// <summary>Joins preparation and retains cleanup ownership until both revision registration and output drain.</summary>
    public async ValueTask DisposeAsync()
    {
        await gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (disposed) return;
            await output.DisposeAsync().ConfigureAwait(false);
            if (observer is not null) { await observer.DisposeAsync().ConfigureAwait(false); observer = null; }
            disposed = true;
        }
        finally { gate.Release(); }
    }
    /// <summary>Suppresses document metadata from incidental logging.</summary>
    public override string ToString() => nameof(EditorTransportOutputCapture);
}
