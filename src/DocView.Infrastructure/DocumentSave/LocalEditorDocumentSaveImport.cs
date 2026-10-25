using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>Owns an exact finished local editor capture as an ordinary one-shot archive-save import.</summary>
/// <remarks>The caller transfers capture ownership at successful construction, retains this owner before
/// awaiting initialization, and awaits disposal after the import consumer has drained. The registration
/// only unregisters an unused selection; it never releases the capture or its held reader. Unknown save
/// resources belong to the existing coordinator/preparation owners and require their normal durable handoff.
/// No archive identity, private path, save authority, source mutation or dirty checkpoint is fabricated.</remarks>
public sealed class LocalEditorDocumentSaveImport : IAsyncDisposable
{
    private readonly ProcessEditingArtifactProvider provider;
    private readonly EditingOutputCopyCapture capture;
    private readonly DocumentSaveArtifact descriptor;
    private readonly CancellationTokenSource lifetime = new();
    private readonly object sync = new();
    private Task? initialization, cleanup;
    private FinishedDocumentSaveArtifactBorrow? borrow;
    private FileStream? stream;
    private Func<CancellationToken, ValueTask>? releaseHold;
    private UnregisterOnlyRegistration? registration;
    private LocalDocumentSaveSource? source;
    private bool closing, borrowReleased, streamReleased, holdReleased, captureReleased;

    /// <summary>Transfers one owned immutable local capture without starting I/O or releasing it on validation failure.</summary>
    public LocalEditorDocumentSaveImport(ProcessEditingArtifactProvider provider, EditingOutputCopyCapture capture)
    {
        this.provider = provider ?? throw new ArgumentNullException(nameof(provider));
        this.capture = capture ?? throw new ArgumentNullException(nameof(capture));
        var artifact = capture.Artifact;
        descriptor = new(artifact.Id, artifact.PreferredOutput, artifact.NativePages.Length, artifact.Bytes, artifact.Sha256);
        descriptor.Validate();
    }

    /// <summary>Ordinary local save source, available only after successful initialization; contains no archive baseline.</summary>
    public LocalDocumentSaveSource Source
    {
        get { lock (sync) { RequireInitializedUnderLock(); return source!; } }
    }

    /// <summary>One-shot opaque registration; disposal only unregisters it and is safe to repeat independently of owner disposal.</summary>
    public IEditingImportRegistration Registration
    {
        get { lock (sync) { RequireInitializedUnderLock(); return registration!; } }
    }

    /// <summary>Actual finished format of the already selected, ordered and edited captured pages.</summary>
    public EditingOutputFormat Format => descriptor.Format;

    /// <summary>Number of finished captured pages; downstream selection indices refer to this copy only.</summary>
    public int Pages => descriptor.Pages;

    /// <summary>Whether the original caller still publishes the captured revision; this is not an archive permission check.</summary>
    public bool IsCurrent
    {
        get { lock (sync) return !closing && capture.IsCurrent; }
    }

    /// <summary>Refuses a changed or closed caller without substituting its latest graph or reopening its original file.</summary>
    public void RequireCurrent()
    {
        if (!IsCurrent) throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
    }

    /// <summary>Acquires a sealed reader and registers its held handle once through the existing import provider.</summary>
    /// <remarks>Repeated callers observe the same owned task; failure retains every acquired resource on this
    /// owner for explicit disposal/retry. A pre-cancelled call starts nothing. Initialization does not save,
    /// mark the editor clean, or guarantee the caller remains current during a later coordinator operation.</remarks>
    public Task InitializeAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(closing, this);
            return initialization ??= Task.Run(() => InitializeCoreAsync(token));
        }
    }

    private async Task InitializeCoreAsync(CancellationToken token)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token);
        RequireCurrent();
        borrow = await provider.BorrowFinishedSaveArtifactAsync(descriptor, linked.Token).ConfigureAwait(false);
        linked.Token.ThrowIfCancellationRequested(); RequireCurrent();
        var registered = borrow.Transfer((held, _, release) =>
        {
            var choice = provider.RegisterHeldImport(held, descriptor.Format == EditingOutputFormat.Pdf ? "PDF" : "TIF");
            stream = held; releaseHold = release;
            return new UnregisterOnlyRegistration(choice);
        });
        lock (sync)
        {
            registration = registered; source = new(registered.Selection);
        }
        linked.Token.ThrowIfCancellationRequested(); RequireCurrent();
    }

    private void RequireInitializedUnderLock()
    {
        ObjectDisposedException.ThrowIf(closing, this);
        if (initialization?.IsCompletedSuccessfully != true || registration is null || source is null)
            throw new InvalidOperationException("The captured local import has not initialized successfully.");
    }

    /// <summary>Drains initialization and releases only owned resources; failed cleanup stays retryable on the same owner.</summary>
    /// <remarks>The import consumer must finish before disposal. A caller must not drop this owner after
    /// a cleanup exception or close the shared artifact provider first. Disposing Registration alone is
    /// deliberately insufficient to release held bytes during a running/unknown save.</remarks>
    public ValueTask DisposeAsync()
    {
        lock (sync)
        {
            closing = true;
            if (cleanup is null || cleanup.IsFaulted) cleanup = Task.Run(CleanupAsync);
            return new(cleanup);
        }
    }

    private async Task CleanupAsync()
    {
        await lifetime.CancelAsync().ConfigureAwait(false);
        Task? pending;
        lock (sync) pending = initialization;
        if (pending is not null) try { await pending.ConfigureAwait(false); } catch { /* Observed; resources remain below. */ }
        registration?.Dispose();
        bool failed = false;
        if (!borrowReleased)
        {
            try { if (borrow is not null) await borrow.DisposeAsync().ConfigureAwait(false); borrowReleased = true; }
            catch { failed = true; }
        }
        if (!streamReleased)
        {
            try { if (stream is not null) await stream.DisposeAsync().ConfigureAwait(false); streamReleased = true; }
            catch { failed = true; }
        }
        if (!holdReleased)
        {
            try { if (releaseHold is not null) await releaseHold(CancellationToken.None).ConfigureAwait(false); holdReleased = true; }
            catch { failed = true; }
        }
        // Capture disposal releases its artifact: never start it while an incomplete borrow/reader can
        // still wait on that artifact's reader gate. A failed preceding step is retried on this owner.
        if (borrowReleased && streamReleased && holdReleased && !captureReleased)
        {
            try { await capture.DisposeAsync().ConfigureAwait(false); captureReleased = true; }
            catch { failed = true; }
        }
        if (failed || !captureReleased) throw new IOException("Captured local import cleanup is incomplete; retain this owner and retry disposal.");
        lifetime.Dispose();
    }

    private sealed class UnregisterOnlyRegistration(EditingImportChoice choice) : IEditingImportRegistration
    {
        private readonly EditingImportChoice inner = choice;
        public EditingImportSelection Selection => inner.Selection;
        public void Dispose() => inner.Dispose();
    }
}
