using System.Security.Cryptography;
using System.Text.Json;
using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Application;

/// <summary>Заимствование готовой печати, подготовленное по точной компоновке и контракту аудита и отметки Print.</summary>
public interface IPreparedPrint : IPreparedDelivery
{
    /// <summary>Точная неизменная привязка; после начала передачи драйверу настройки менять нельзя.</summary>
    PrintRequest Request { get; }
}

/// <summary>Связывает потребителя с готовой подготовкой, удерживая источники; не даёт разрешения Download.</summary>
public interface IPrintPreparation
{
    /// <summary>Читает точные текущие версии источников страниц и независимые права и поддержку Print.</summary>
    ValueTask<OutputFactsReadResult> ReadFactsAsync(PrintRequest request, CancellationToken token);
    /// <summary>Подготавливает все страницы, компоновку, группы, формы и предпосылки реального LogPrint до единственной отправки.</summary>
    ValueTask<IPreparedPrint> PrepareAsync(PrintRequest request, CancellationToken token);
    /// <summary>Отложенный просмотр страницы; возвращает один принадлежащий вызывающей стороне кадр ограниченного размера без подготовки всей печати.</summary>
    ValueTask<PageFrame> PreviewAsync(PrintRequest request, Guid pageId, CancellationToken token);
}

/// <summary>Изолированная ограниченная граница принтера; реальный адаптер отвечает за модель потоков COM и надзор за процессом драйвера и диспетчера печати.</summary>
public interface IPrintAdapter
{
    /// <summary>Возвращает фактический идентификатор задания при отправке, а не завершение физической печати; автоматически не повторяет.</summary>
    ValueTask<DeliveryReceipt> SubmitAsync(IPreparedPrint preparation, CancellationToken token);
    /// <summary>Запрашивает точные известные намерение и задание без новой отправки печати.</summary>
    ValueTask<DeliveryReceipt> ReconcileAsync(Guid intentId, int actorId, CancellationToken token);
    /// <summary>Запрашивает отмену существующего задания; false или отсутствие поддержки не доказывает, что ни одна страница не напечатана.</summary>
    ValueTask<bool> CancelAsync(string jobId, CancellationToken token);
    /// <summary>Повторяет только сохранённую очистку промежуточного транспортного хранения; не отправляет и не меняет состояние задания.</summary>
    ValueTask<bool> RetryCleanupAsync(CancellationToken token) => ValueTask.FromResult(true);
}

/// <summary>Зафиксированная операция печати, дополняющая существующую проверку PrintContractRequired явными настройками печати.</summary>
/// <remarks>The unchanged B14 builder still performs all source/page/rights checks. Only its specific final
/// PrintContractRequired refusal may be supplemented here; no Email/Download substitution and no copied planner.
/// Native integration remains gated on the B-owned producer and the print-retry DIV.</remarks>
public sealed class PrintWorkflow(DeliveryCoordinator delivery, IPrintPreparation preparation, IPrintAdapter adapter)
{
    /// <summary>Подготавливает однократно и повторно проверяет точный выбор Print непосредственно перед передачей драйверу.</summary>
    public Task<DeliveryReceipt> SubmitAsync(PrintRequest request, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!request.IsValid()) return Task.FromResult(new DeliveryReceipt(request.IntentId, DeliveryState.NotStarted, DeliveryIssue.Invalid));
        var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(request)));
        return delivery.SendAsync(request.IntentId, fingerprint, PrepareAsync, SubmitCoreAsync, token);

        async ValueTask<IPreparedDelivery> PrepareAsync(CancellationToken cancellation)
        {
            var issue = await ReviewAsync(request, cancellation).ConfigureAwait(false);
            if (issue != DeliveryIssue.None) throw new DeliveryRefusalException(issue);
            return await preparation.PrepareAsync(request, cancellation).ConfigureAwait(false);
        }
        async ValueTask<DeliveryReceipt> SubmitCoreAsync(IPreparedDelivery lease, CancellationToken cancellation)
        {
            if (lease is not IPreparedPrint printed || printed.Request != request)
                return new(request.IntentId, DeliveryState.NotStarted, DeliveryIssue.PreparationFailed);
            var issue = await ReviewAsync(request, cancellation).ConfigureAwait(false);
            if (issue != DeliveryIssue.None) return new(request.IntentId, DeliveryState.NotStarted, issue);
            cancellation.ThrowIfCancellationRequested();
            return await adapter.SubmitAsync(printed, cancellation).ConfigureAwait(false);
        }
    }

    /// <summary>Читает просмотр выбранной страницы; представление удерживает только её кадр ограниченного размера.</summary>
    public async ValueTask<PageFrame> PreviewAsync(PrintRequest request, Guid pageId, CancellationToken token)
    {
        if (request is null || !request.IsValid() || pageId == Guid.Empty ||
            !request.Selection.Items.Any(x => x.IsSelected && x.Editing?.Pages.Any(p => p.Id == pageId) == true))
            throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(20));
        var issue = await ReviewAsync(request, deadline.Token).ConfigureAwait(false);
        if (issue != DeliveryIssue.None) throw new DeliveryRefusalException(issue);
        var frame = await preparation.PreviewAsync(request, pageId, deadline.Token).ConfigureAwait(false);
        FeaturePreviewRules.Validate(frame); return frame;
    }

    /// <summary>Только явный запрос статуса; квитанция адаптера Accepted отображается представлением печати как Submitted.</summary>
    public Task<DeliveryReceipt> ReconcileAsync(Guid id, int actorId, CancellationToken token) => actorId <= 0
        ? Task.FromResult(new DeliveryReceipt(id, DeliveryState.NotStarted, DeliveryIssue.Invalid))
        : delivery.ReconcileAsync(id, cancellation => adapter.ReconcileAsync(id, actorId, cancellation), token);

    /// <summary>Запрашивает отмену только наблюдаемого принятого задания; известную квитанцию отправки не меняет.</summary>
    public async ValueTask<bool> CancelJobAsync(DeliveryReceipt receipt, CancellationToken token)
    {
        if (receipt.State != DeliveryState.Accepted || !receipt.IsValidFor(receipt.IntentId) || receipt.RemoteId is null) return false;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(20));
        return await adapter.CancelAsync(receipt.RemoteId, deadline.Token).ConfigureAwait(false);
    }

    /// <summary>Освобождает промежуточное транспортное хранение и удержания исполнителя до допуска нового явного намерения по известному результату.</summary>
    public async ValueTask<bool> RetryCleanupAsync(CancellationToken token)
    {
        bool transportReleased = await adapter.RetryCleanupAsync(token).ConfigureAwait(false);
        bool sourceReleased = await delivery.RetryCleanupAsync().ConfigureAwait(false);
        return transportReleased && sourceReleased;
    }

    private async ValueTask<DeliveryIssue> ReviewAsync(PrintRequest request, CancellationToken token)
    {
        var review = OutputPlanReview.Review(request.Selection, await preparation.ReadFactsAsync(request, token).ConfigureAwait(false), token);
        return review.Issue switch
        {
            OutputPlanIssue.PrintContractRequired => DeliveryIssue.None,
            OutputPlanIssue.MixedRights or OutputPlanIssue.TransportDenied => DeliveryIssue.Denied,
            OutputPlanIssue.SourceChanged => DeliveryIssue.SourceChanged,
            OutputPlanIssue.FactsUnavailable or OutputPlanIssue.TransportUnsupported => DeliveryIssue.Unavailable,
            _ => DeliveryIssue.Invalid
        };
    }
}
