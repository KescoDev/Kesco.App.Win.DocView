using System.Diagnostics;
using DocView.Domain;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Фактический результат операции штампа, включая отказ из-за локальных правок и неопределённую внешнюю фиксацию.</summary>
public enum DocumentStampCommitOutcome
{
    /// <summary>Поставщик вернул проверенную фактическую серверную строку.</summary>
    Committed,
    /// <summary>Текущая возможность не разрешает размещение.</summary>
    Denied,
    /// <summary>Зафиксированный источник или проверка страницы изменились.</summary>
    Conflict,
    /// <summary>Существующий несохранённый черновик нужно сохранить через общий механизм до размещения.</summary>
    DraftDecisionRequired,
    /// <summary>Конкурирующая ограниченная операция владельца помешала допуску.</summary>
    Busy,
    /// <summary>Отмена замечена до передачи поставщику записи.</summary>
    Cancelled,
    /// <summary>Операция завершилась ошибкой без неопределённой записи.</summary>
    Failed,
    /// <summary>Запись могла зафиксироваться; перед новой попыткой нужна явная свежая проверка.</summary>
    Unknown
}

/// <summary>Завершение одной операции штампа; только Committed содержит фактическую квитанцию подписи.</summary>
public sealed record DocumentStampCommitResult(DocumentStampCommitOutcome Outcome, DocumentSignatureReceipt? Receipt = null);

/// <summary>Типизированная зарезервированная операция, общая для начального размещения указателем и явного восстановления истории с сохранением геометрии.</summary>
internal sealed record DocumentStampWriteRequest(DocumentSignatureSnapshot Baseline, DocumentStampPageReview Page,
    DocumentSignatureIntent Intent, DocumentStampWriteGuard Guard);

/// <summary>Граница восстановления истории; обычная вставка подписи не обходит проверки штампов БД.</summary>
public interface IDocumentStampHistoryRestorer
{
    /// <summary>Восстанавливает удалённый штамп своего исполнителя с текущими правами определения и исходной геометрией; без автоматического повтора.</summary>
    Task<DocumentStampCommitResult> RestoreAsync(DocumentSignatureSnapshot expected, DocumentPropertySignature removed, CancellationToken token);
}

/// <summary>Фиксирует одно зафиксированное предложение штампа через общее владение чистым источником и защищённый адаптер БД.</summary>
/// <remarks>Caller owns the awaited task and immutable proposal. One 30-second deadline includes registry/queue,
/// fresh review and the provider; no UI context or automatic retries. Cancellation completion also waits for
/// already-running finite queue work/owned cleanup, rather than abandoning a request that could write later.
/// Registry blocks new editors and uses an
/// existing owner's queue through the write. Dirty content is refused until a real B13 save has occurred.
/// Confirmed receipts survive late cancellation; uncertain results require explicit reconciliation.</remarks>
public sealed partial class DocumentStampCommitService(DocumentEditingOwnerRegistry owners, DocumentStampOverlayService overlays,
    DocumentSignatureService signatures, IDocumentStampPlacementStore store, ILogger<DocumentStampCommitService> logger,
    DocumentStampCatalogService catalog) : IDocumentStampHistoryRestorer
{
    /// <summary>Выполняет одну допущенную попытку размещения на чистом источнике; не открывает физический редактор подписанного изображения.</summary>
    public Task<DocumentStampCommitResult> CommitAsync(DocumentStampPlacementProposal proposal, CancellationToken token)
    {
        Validate(proposal);
        var draft = proposal.Draft; var placement = proposal.Placement;
        var geometry = new DocumentSignatureGeometry(draft.Definition?.Id, proposal.Page.Page, placement.X, placement.Y, 100, 0);
        var intent = new DocumentSignatureIntent(draft.Kind, draft.Baseline.Properties.ActorId, false, false, geometry);
        var guard = new DocumentStampWriteGuard(proposal.Page.Rotation,
            draft.Kind == DocumentSignatureKind.Stamp ? draft.Encoded : ReadOnlyMemory<byte>.Empty, draft.Definition?.Caption);
        return RunAsync(new(draft.Baseline, proposal.Page, intent, guard), token);
    }

    /// <summary>Управляет ограниченным допуском и завершением записи начального размещения и истории; закрытые геометрия и байты не записываются.</summary>
    private async Task<DocumentStampCommitResult> RunAsync(DocumentStampWriteRequest request, CancellationToken token)
    {
        using var limit = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromSeconds(30));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, limit.Token);
        var watch = Stopwatch.StartNew(); var outcome = DocumentStampCommitOutcome.Failed;
        var operationId = Guid.NewGuid();
        try
        {
            var result = await owners.CommitStampAsync(request, this, linked.Token).ConfigureAwait(false);
            outcome = result.Outcome; return result;
        }
        catch (OperationCanceledException) when (linked.IsCancellationRequested)
        { outcome = token.IsCancellationRequested ? DocumentStampCommitOutcome.Cancelled : DocumentStampCommitOutcome.Failed; return new(outcome); }
        catch (Exception error)
        {
            try { logger.LogWarning("Stamp admission failed with {ExceptionType}", error.GetType().Name); } catch { }
            return new(DocumentStampCommitOutcome.Failed);
        }
        finally
        {
            try
            {
                logger.LogInformation("Stamp placement {OperationId} ended {Outcome} for document {DocumentId} image {ImageId} in {ElapsedMs} ms",
                operationId, outcome, request.Baseline.Scope.DocumentId, request.Baseline.Scope.ImageId, watch.ElapsedMilliseconds);
            }
            catch { }
        }
    }

    /// <summary>Принимает явно проверенный свежий снимок подписания после Unknown; не повторяет установку и не удаляет штамп.</summary>
    /// <remarks>Parent must first show the refreshed signatures/result to the user. This verifies that review again,
    /// then lifts only the local uncertainty gate. An old frozen editor still must be closed/reopened explicitly.</remarks>
    public async Task<bool> AcknowledgeReconciliationAsync(DocumentSignatureSnapshot reviewed, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(reviewed);
        var current = await signatures.ReadAsync(reviewed.Scope, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (current is null || !reviewed.HasSameRevision(current)) return false;
        bool cleared = await owners.AcknowledgeStampReviewAsync(reviewed.Scope, token).ConfigureAwait(false);
        logger.LogInformation("Stamp uncertain outcome review acknowledged: {Accepted}; document {DocumentId} image {ImageId}",
            cleared, reviewed.Scope.DocumentId, reviewed.Scope.ImageId);
        return cleared;
    }

    /// <summary>Выполняется только при резервировании чистого источника очередью реестра или владельца; только этот путь вызывает интерфейс записи.</summary>
    internal async Task<DocumentStampCommitResult> WriteReservedAsync(DocumentStampWriteRequest request, CancellationToken token)
    {
        bool submitted = false;
        try
        {
            token.ThrowIfCancellationRequested();
            var expected = request.Baseline;
            var read = await overlays.ReadPageAsync(expected, request.Page.Page, token).ConfigureAwait(false);
            if (read.Outcome != DocumentStampReviewOutcome.Available)
                return new(read.Outcome == DocumentStampReviewOutcome.Denied ? DocumentStampCommitOutcome.Denied : DocumentStampCommitOutcome.Conflict);
            if (read.Review is not { } current || current.Page != request.Page.Page || current.Rotation != request.Page.Rotation ||
                !expected.HasSameRevision(current.Baseline) || !request.Page.Rows.SequenceEqual(current.Rows))
                return new(DocumentStampCommitOutcome.Conflict);
            var intent = request.Intent; var geometry = intent.Geometry!;
            if (!DocumentSignatureRules.CanAdd(expected, intent)) return new(DocumentStampCommitOutcome.Denied);
            token.ThrowIfCancellationRequested(); submitted = true;
            var receipt = await store.AddStampAsync(expected, intent, request.Guard, token).ConfigureAwait(false);
            DocumentSignatureService.ValidateReceipt(receipt, expected.Scope);
            if (receipt.Outcome != DocumentSignatureOutcome.Committed)
                return new(receipt.Outcome == DocumentSignatureOutcome.Denied ? DocumentStampCommitOutcome.Denied : DocumentStampCommitOutcome.Conflict);
            var row = receipt.Signature!;
            if (row.Kind != (byte)intent.Kind || row.ActorId != expected.Properties.ActorId || row.EmployeeForId != expected.Properties.ActorId ||
                row.StampId != geometry.StampId || row.Page != geometry.Page || row.X != geometry.X || row.Y != geometry.Y || row.Zoom != geometry.Zoom ||
                receipt.RemovedConfirmationTransactions != 0 || expected.Properties.Signatures.Any(x => x.Id == row.Id) ||
                receipt.Snapshot!.Properties.Signatures.SingleOrDefault(x => x.Id == row.Id) != row ||
                !receipt.Snapshot.Properties.Signatures.Where(x => x.Id != row.Id).SequenceEqual(expected.Properties.Signatures))
                throw new InvalidDataException("Invalid stamp receipt.");
            // The server owns the actual stamp angle. Do not require it to equal the requested initial zero.
            return new(DocumentStampCommitOutcome.Committed, receipt);
        }
        catch (DocumentSignatureException error)
        { return new(error.MayHaveCommitted ? DocumentStampCommitOutcome.Unknown : DocumentStampCommitOutcome.Failed); }
        catch (OperationCanceledException) when (!submitted && token.IsCancellationRequested)
        { return new(DocumentStampCommitOutcome.Cancelled); }
        catch (Exception error)
        {
            try { logger.LogWarning("Stamp reserved operation failed with {ExceptionType}; submitted {Submitted}", error.GetType().Name, submitted); } catch { }
            return new(submitted ? DocumentStampCommitOutcome.Unknown : DocumentStampCommitOutcome.Failed);
        }
    }

    /// <summary>Отклоняет несовпадающие просмотры и неподдерживаемое зафиксированное размещение до резервирования источника и обращения к поставщику.</summary>
    private static void Validate(DocumentStampPlacementProposal proposal)
    {
        ArgumentNullException.ThrowIfNull(proposal);
        var draft = proposal.Draft; var page = proposal.Page; var view = proposal.PageView; var placement = proposal.Placement;
        if (draft is null || page is null || view is null || placement is null || draft.Baseline.Scope.ImageId is not > 0 ||
            draft.Kind is not (DocumentSignatureKind.Stamp or DocumentSignatureKind.Internal) || !draft.Baseline.HasSameRevision(page.Baseline) ||
            page.Page <= 0 || page.Rows.IsDefault || view.PageIndex != page.Page - 1 || page.Rotation != view.QuarterTurns * 90 ||
            placement.SavedPageRotation != page.Rotation || placement.StampRotation != 0 ||
            draft.Encoded.Length is < 1 or > DocumentStampCatalogService.MaximumAppearanceBytes ||
            (draft.Kind == DocumentSignatureKind.Stamp ? draft.Definition is not { Id: > 0, CanPlace: true } : draft.Definition is not null))
            throw new ArgumentException("Invalid captured stamp proposal.");
        view.Validate(); _ = StampGeometry.BitmapToPage(view.Page, draft.Bitmap, placement);
    }
}
