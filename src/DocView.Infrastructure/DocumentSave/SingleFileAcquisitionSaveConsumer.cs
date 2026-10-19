using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Infrastructure;

/// <summary>Один ограниченный упорядоченный набор удерживаемых файлов в существующем пути фиксации, подготовки, сохранения и устойчивого восстановления.</summary>
/// <remarks>All dependencies are borrowed. The trusted review callback resolves the original captured target
/// context and confirms requisites; it must never dispatch. Every source is prepared before a single B13
/// dispatch. Handles are consumed while A's acquisition owner retains them, never deleted here.</remarks>
public sealed class SingleFileAcquisitionSaveConsumer : IAcquisitionSaveConsumer
{
    private readonly ProcessEditingArtifactProvider provider;
    private readonly DocumentSaveCoordinator saves;
    private readonly int actorId;
    private readonly DocumentSaveBackend backend;
    private readonly Func<AcquisitionRequest, LocalDocumentSaveSource, CancellationToken, Task<DocumentSaveRequest?>> review;

    /// <summary>Связывает подтверждённого исполнителя и механизм без открытия файлов и получения архивных прав.</summary>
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
        if (request.Files.Length > 16) return Refuse(request, DeliveryIssue.Capacity);
        if (sources.IsDefault || sources.Length != request.Files.Length) return Refuse(request, DeliveryIssue.SourceChanged);
        var held = ImmutableArray.CreateBuilder<(FileStream Source, string Format)>(sources.Length);
        for (int index = 0; index < sources.Length; index++)
        {
            if (sources[index] is null || sources[index].File != request.Files[index] ||
                sources[index].Content is not FileStream input || !input.CanRead || input.CanWrite || !input.CanSeek || input.Length != request.Files[index].Length)
                return Refuse(request, DeliveryIssue.SourceChanged);
            string? format = NativeSourceFormat.FromPath(request.Files[index].RelativeName);
            if (format is null) return Refuse(request, DeliveryIssue.Unavailable);
            held.Add((input, format));
        }
        token.ThrowIfCancellationRequested();
        using var registration = provider.RegisterHeldImports(held.MoveToImmutable());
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
        string envelope;
        try { envelope = ProtectedAcquisitionCapture.Protect(request); }
        catch (DeliveryRefusalException refusal) { return Refuse(request, refusal.Issue); }
        var result = await saves.SubmitAsync(capture with
        {
            AcquisitionFingerprint = fingerprint,
            AcquisitionRecoveryEnvelope = envelope
        }, token).ConfigureAwait(false);
        return Map(request, result);
    }

    /// <inheritdoc />
    public string RecoveryAuthority => $"b13:{(int)backend}:{actorId}";

    /// <inheritdoc />
    public async ValueTask<DeliveryReceipt> ReconcileAsync(AcquisitionRequest request, CancellationToken token)
        => (await ReconcileWithEvidenceAsync(request, token).ConfigureAwait(false)).Receipt;

    /// <inheritdoc />
    public async ValueTask<DeliveryReconciliation> ReconcileWithEvidenceAsync(AcquisitionRequest request, CancellationToken token)
    {
        var fingerprint = DocumentSaveAcquisitionCorrelation.Fingerprint(request);
        // Отказ или отсутствие наблюдения не доказывают отсутствие изменений от предыдущей операции.
        if (request.ActorId != actorId) return new(new(request.IntentId, DeliveryState.Unknown, DeliveryIssue.Unconfirmed));
        var result = await saves.RecoverAcquisitionAsync(request, backend, token).ConfigureAwait(false);
        var receipt = Map(request, result);
        // RecoverAcquisitionAsync проверяет исполнителя, механизм и отпечаток исходного журнала до возврата фазы.
        // Только конечное Aborted доказывает отсутствие отправки; обычные отказы до допуска этого не доказывают.
        bool terminal = result.OperationId == request.IntentId && result.Backend == backend &&
            result.Phase == DocumentSavePhase.Aborted && result.Outcome == DocumentSaveOutcome.NotStarted &&
            receipt.State == DeliveryState.NotStarted;
        return new(receipt, terminal ? new(request.IntentId, fingerprint, RecoveryAuthority) : null);
    }

    private DeliveryReceipt Map(AcquisitionRequest capture, DocumentSaveResult result)
    {
        if (result.OperationId != capture.IntentId || result.Backend != backend)
            return new(capture.IntentId, DeliveryState.Unknown, DeliveryIssue.Unconfirmed);
        // DeliveryCoordinator считает Accepted конечным состоянием и не запрашивает производителя повторно.
        // Оставляем согласование доставки открытым, пока сохраняется обязанность очистки, удерживая фактический зафиксированный
        // рабочий результат в исходном журнале вместо вымышленного освобождения ресурсов.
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
