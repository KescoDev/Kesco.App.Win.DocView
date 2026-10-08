using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>One exact held UDC callback through native TIFF inspection, capture-only review and original B13 submission.</summary>
/// <remarks>Caller independently establishes printer profile/job/callback authority and owns the original stream.
/// This producer borrows ports, owns an existing provider snapshot/finished hold/registration, and never moves or
/// deletes the original. Close follows UdcReturnWorkflow drain; retained cleanup is retryable. No second save store
/// or filename-based permission. Native callback/profile and fresh-process identity remain separate configured gates.</remarks>
public sealed class HeldUdcSaveRequestFactory : IUdcSaveRequestFactory, IAsyncDisposable
{
    private readonly ProcessEditingArtifactProvider provider;
    private readonly UdcReturnRequest captured;
    private readonly FileStream original;
    private readonly DocumentSaveBackend backend;
    private readonly Func<UdcReturnRequest, LocalDocumentSaveSource, CancellationToken, Task<DocumentSaveRequest?>> review;
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly CancellationTokenSource lifetime = new();
    private IEditingArtifactLease? inspected;
    private HeldSnapshot? held;
    private EditingImportChoice? registration;
    private bool closing, attempted;

    /// <summary>Binds an externally established exact callback and borrowed read-only object handle; performs no I/O.</summary>
    public HeldUdcSaveRequestFactory(ProcessEditingArtifactProvider provider, UdcReturnRequest captured, FileStream heldSource,
        DocumentSaveBackend backend, Func<UdcReturnRequest, LocalDocumentSaveSource, CancellationToken, Task<DocumentSaveRequest?>> review)
    {
        this.provider = provider ?? throw new ArgumentNullException(nameof(provider)); this.captured = captured ?? throw new ArgumentNullException(nameof(captured));
        original = heldSource ?? throw new ArgumentNullException(nameof(heldSource)); this.review = review ?? throw new ArgumentNullException(nameof(review));
        var identity = UdcFileIdentity.Parse(captured.FileName);
        if (!Enum.IsDefined(backend) || !original.CanRead || !original.CanSeek || original.CanWrite || captured.IntentId == Guid.Empty ||
            captured.FileVersion == Guid.Empty || captured.ActorId <= 0 || captured.Pages is < 1 or > DocumentEditingState.MaximumPages ||
            identity is null || identity.DocumentId != captured.DocumentId || identity.TypeId != captured.TypeId)
            throw new ArgumentException("Exact held UDC callback required.");
        this.backend = backend;
    }

    /// <summary>Original reviewed request for existing-owner recovery; not a native restart or permission token.</summary>
    public DocumentSaveRequest? CapturedRequest { get; private set; }

    /// <inheritdoc />
    public async ValueTask<DocumentSaveRequest> CreateAsync(UdcReturnRequest callback, CancellationToken token)
    {
        if (!await gate.WaitAsync(0, token).ConfigureAwait(false)) throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token); deadline.CancelAfter(TimeSpan.FromMinutes(2));
        try
        {
            if (closing) throw new DocumentSaveOperationException(DocumentSaveIssue.Cancelled);
            if (callback != captured) throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            if (CapturedRequest is not null) return CapturedRequest;
            if (attempted) throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            attempted = true;
            using var inspectChoice = provider.RegisterHeldImport(original, "TIF");
            inspected = await provider.OpenImportAsync(inspectChoice.Selection, deadline.Token).ConfigureAwait(false);
            if (inspected.PreferredOutput != EditingOutputFormat.Tiff || inspected.NativePages.Length != captured.Pages)
                throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
            var descriptor = new DocumentSaveArtifact(inspected.Id, EditingOutputFormat.Tiff, inspected.NativePages.Length, inspected.Bytes, inspected.Sha256);
            await using var borrow = await provider.BorrowFinishedSaveArtifactAsync(descriptor, deadline.Token).ConfigureAwait(false);
            held = borrow.Transfer((stream, _, release) => new HeldSnapshot(stream, release));
            registration = provider.RegisterHeldImport(held.Stream, "TIF");
            var source = new LocalDocumentSaveSource(registration.Selection);
            var request = await review(captured, source, deadline.Token).ConfigureAwait(false)
                ?? throw new DocumentSaveOperationException(DocumentSaveIssue.Cancelled);
            request.Validate();
            if (request.OperationId != captured.IntentId || request.ActorId != captured.ActorId || request.Source != source ||
                request.Intent.DocumentId != captured.DocumentId || request.Selection.Format != EditingOutputFormat.Tiff || request.Fax is not null ||
                request.Selection.Fragment is not null || !request.Selection.EditingPages.IsEmpty || request.Selection.RetainPageRemainder ||
                !request.Selection.ClientPageIndices.IsEmpty && !request.Selection.ClientPageIndices.SequenceEqual(Enumerable.Range(0, captured.Pages)) ||
                (request.DestinationOrigin is SimulatorDocumentContext) != (backend == DocumentSaveBackend.SimulatorArchive) ||
                (captured.TypeId == 0 ? request.Intent.Mode != DocumentSaveMode.NewImage || request.Intent.PrintedFormId is not null :
                    request.Intent.Mode != DocumentSaveMode.PrintedForm || request.Intent.PrintedFormId != captured.TypeId))
                throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
            CapturedRequest = request; return request;
        }
        finally { gate.Release(); }
    }

    /// <summary>Stops/joins factory work and releases only owned registrations/holds/snapshots; repeated close retries unfinished steps.</summary>
    public async ValueTask DisposeAsync()
    {
        closing = true; lifetime.Cancel();
        if (!await gate.WaitAsync(TimeSpan.FromMinutes(3)).ConfigureAwait(false)) throw new DocumentSaveOperationException(DocumentSaveIssue.DependencyFailed);
        try
        {
            registration?.Dispose(); registration = null;
            if (held is not null) { await held.ReleaseAsync().ConfigureAwait(false); held = null; }
            if (inspected is not null) { await inspected.DisposeAsync().ConfigureAwait(false); inspected = null; }
        }
        finally { gate.Release(); }
    }

    private sealed class HeldSnapshot(FileStream stream, Func<CancellationToken, ValueTask> release)
    {
        internal FileStream Stream { get; } = stream;
        private bool streamClosed, holdReleased;
        internal async ValueTask ReleaseAsync()
        {
            bool failed = false;
            if (!streamClosed) { try { await Stream.DisposeAsync().ConfigureAwait(false); streamClosed = true; } catch { failed = true; } }
            if (!holdReleased) { try { using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10)); await release(limit.Token).ConfigureAwait(false); holdReleased = true; } catch { failed = true; } }
            if (failed) throw new DocumentSaveOperationException(DocumentSaveIssue.DependencyFailed);
        }
    }
}
