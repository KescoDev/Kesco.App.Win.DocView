using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Infrastructure;

/// <summary>One exact held incoming file into the existing B13 capture, preparation, save and durable recovery pipeline.</summary>
/// <remarks>All dependencies are borrowed. The trusted review callback resolves the original captured target
/// context and confirms requisites; it must never dispatch. Multi-file merge remains an explicit unavailable
/// capability. Source handles are consumed only while A's acquisition owner retains them, never deleted here.</remarks>
public sealed class SingleFileAcquisitionSaveConsumer : IAcquisitionSaveConsumer
{
    private readonly ProcessEditingArtifactProvider provider;
    private readonly DocumentSaveCoordinator saves;
    private readonly int actorId;
    private readonly DocumentSaveBackend backend;
    private readonly Func<AcquisitionRequest, LocalDocumentSaveSource, CancellationToken, Task<DocumentSaveRequest?>> review;

    /// <summary>Binds an authenticated actor and backend, without opening files or acquiring archive rights.</summary>
    public SingleFileAcquisitionSaveConsumer(ProcessEditingArtifactProvider provider, DocumentSaveCoordinator saves,
        int actorId, DocumentSaveBackend backend,
        Func<AcquisitionRequest, LocalDocumentSaveSource, CancellationToken, Task<DocumentSaveRequest?>> review)
    {
        this.provider = provider ?? throw new ArgumentNullException(nameof(provider));
        this.saves = saves ?? throw new ArgumentNullException(nameof(saves));
        this.review = review ?? throw new ArgumentNullException(nameof(review));
        if (actorId <= 0 || !Enum.IsDefined(backend)) throw new ArgumentException("Captured actor and backend required.");
        this.actorId = actorId; this.backend = backend;
    }

    /// <inheritdoc />
    public async ValueTask<DeliveryReceipt> ImportAsync(AcquisitionRequest request, ImmutableArray<IIncomingFileRead> sources, CancellationToken token)
    {
        var fingerprint = DocumentSaveAcquisitionCorrelation.Fingerprint(request);
        if (request.ActorId != actorId) return Refuse(request, DeliveryIssue.Denied);
        if (request.Files.Length != 1) return Refuse(request, DeliveryIssue.Unavailable);
        if (sources.IsDefault || sources.Length != 1 || sources[0] is null || sources[0].File != request.Files[0] ||
            sources[0].Content is not FileStream input || !input.CanRead || input.CanWrite || !input.CanSeek)
            return Refuse(request, DeliveryIssue.SourceChanged);
        string? format = NativeSourceFormat.FromPath(request.Files[0].RelativeName);
        if (format is null) return Refuse(request, DeliveryIssue.Unavailable);
        token.ThrowIfCancellationRequested();
        using var registration = provider.RegisterHeldImport(input, format);
        var source = new LocalDocumentSaveSource(registration.Selection);
        DocumentSaveRequest? capture;
        try { capture = await review(request, source, token).ConfigureAwait(false); }
        catch (OperationCanceledException) { return Refuse(request, DeliveryIssue.Cancelled); }
        if (capture is null) return Refuse(request, DeliveryIssue.Cancelled);
        if (capture.OperationId != request.IntentId || capture.ActorId != actorId || capture.Source != source ||
            (capture.DestinationOrigin is SimulatorDocumentContext) != (backend == DocumentSaveBackend.SimulatorArchive) ||
            request.Mode == AcquisitionMode.NewDocument && capture.Intent.Mode != DocumentSaveMode.NewDocument ||
            request.Mode == AcquisitionMode.AddToCurrent && (capture.Intent.Mode != DocumentSaveMode.NewImage || capture.Intent.DocumentId != request.Target!.DocumentId))
            return Refuse(request, DeliveryIssue.Invalid);
        var result = await saves.SubmitAsync(capture with { AcquisitionFingerprint = fingerprint }, token).ConfigureAwait(false);
        return Map(request, result);
    }

    /// <inheritdoc />
    public async ValueTask<DeliveryReceipt> ReconcileAsync(AcquisitionRequest request, CancellationToken token)
    {
        _ = DocumentSaveAcquisitionCorrelation.Fingerprint(request);
        // A denied/missing observation cannot establish that an earlier operation had no effects.
        if (request.ActorId != actorId) return new(request.IntentId, DeliveryState.Unknown, DeliveryIssue.Unconfirmed);
        return Map(request, await saves.RecoverAcquisitionAsync(request, backend, token).ConfigureAwait(false));
    }

    private DeliveryReceipt Map(AcquisitionRequest capture, DocumentSaveResult result)
    {
        if (result.OperationId != capture.IntentId || result.Backend != backend)
            return new(capture.IntentId, DeliveryState.Unknown, DeliveryIssue.Unconfirmed);
        // DeliveryCoordinator treats Accepted as terminal and does not query the producer again.
        // Keep delivery reconciliation open while B13 retains cleanup, preserving its actual committed
        // business result in the original journal rather than fabricating released resources.
        if (result.IsComplete && result.CleanupRequired)
            return new(capture.IntentId, DeliveryState.Unknown, DeliveryIssue.CleanupFailed);
        if (result.IsComplete)
            return new(capture.IntentId, DeliveryState.Accepted,
                !result.CleanupRequired && result.Issue == DocumentSaveIssue.None ? DeliveryIssue.None : DeliveryIssue.CleanupFailed,
                $"b13:{(int)backend}:{capture.IntentId:N}");
        if (result.Outcome is DocumentSaveOutcome.NotStarted or DocumentSaveOutcome.Rejected)
            return Refuse(capture, result.CleanupRequired ? DeliveryIssue.CleanupFailed : result.Issue switch
            {
                DocumentSaveIssue.Denied => DeliveryIssue.Denied,
                DocumentSaveIssue.Conflict => DeliveryIssue.SourceChanged,
                DocumentSaveIssue.Cancelled or DocumentSaveIssue.None => DeliveryIssue.Cancelled,
                DocumentSaveIssue.Busy => DeliveryIssue.Busy,
                DocumentSaveIssue.TimedOut => DeliveryIssue.TimedOut,
                DocumentSaveIssue.CapabilityUnavailable => DeliveryIssue.Unavailable,
                _ => DeliveryIssue.PreparationFailed
            });
        return new(capture.IntentId, DeliveryState.Unknown, DeliveryIssue.Unconfirmed);
    }

    private static DeliveryReceipt Refuse(AcquisitionRequest request, DeliveryIssue issue) => new(request.IntentId, DeliveryState.NotStarted, issue);
}
