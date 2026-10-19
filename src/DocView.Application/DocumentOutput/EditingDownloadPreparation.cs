using DocView.Domain;

namespace DocView.Application;

/// <summary>Owns one immutable current-editor output; never grants Download rights or changes the draft checkpoint.</summary>
/// <remarks>The existing editing queue creates an independent artifact. Ownership transfers before validation,
/// so failure/cancellation retains cleanup here. Dispose only after all downstream finished borrows have drained.</remarks>
public sealed class EditingDownloadPreparation(EditingDocumentSaveSource source, DocumentSaveSelection selection) : IAsyncDisposable
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private IEditingArtifactLease? artifact;
    private bool attempted, disposed;
    /// <summary>Exact draft, revision and archive baseline captured by the editor.</summary>
    public EditingDocumentSaveSource Source { get; } = source ?? throw new ArgumentNullException(nameof(source));
    /// <summary>Captured included/selected pages and optional fragment; no remainder mutation is allowed.</summary>
    public DocumentSaveSelection Selection { get; } = selection ?? throw new ArgumentNullException(nameof(selection));

    /// <summary>Prepares once through the existing registry; returned lease is borrowed until this owner is disposed.</summary>
    public async Task<IEditingArtifactLease> PrepareAsync(DocumentEditingOwnerRegistry owners, CancellationToken token)
    {
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (attempted || Selection.RetainPageRemainder) throw new InvalidOperationException("Output capture already attempted or invalid.");
            attempted = true;
            return await owners.PrepareDownloadAsync(this, token).ConfigureAwait(false);
        }
        finally { gate.Release(); }
    }

    internal void Retain(IEditingArtifactLease candidate)
    {
        if (artifact is not null) throw new InvalidOperationException("Output already transferred.");
        artifact = candidate;
    }

    /// <summary>Joins preparation and retries retained output cleanup without replaying preparation or audit.</summary>
    public async ValueTask DisposeAsync()
    {
        await gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (disposed) return;
            if (artifact is not null) { await artifact.DisposeAsync().ConfigureAwait(false); artifact = null; }
            disposed = true;
        }
        finally { gate.Release(); }
    }
}
