using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Simulation;

/// <summary>Собственные искусственные подготовка и просмотр печати; поддержка реального драйвера, электронной формы и UDC не подразумевается.</summary>
public sealed class SimulatedPrintPreparation(ImmutableArray<OutputItemFacts> facts) : IPrintPreparation
{
    /// <summary>Изменение текущих сведений для проверки точного права Print и отзыва источника.</summary>
    public Func<OutputItemFacts, OutputItemFacts>? CurrentFacts { get; set; }
    /// <summary>Фактические удержания имитатора, освобождаемые только после завершения отправленной, неизвестной или отменённой работы.</summary>
    public int Held { get; private set; }
    /// <inheritdoc />
    public ValueTask<OutputFactsReadResult> ReadFactsAsync(PrintRequest request, CancellationToken token)
    { token.ThrowIfCancellationRequested(); return ValueTask.FromResult(OutputFactsReadResult.Completed(CurrentFacts is null ? facts : facts.Select(CurrentFacts).ToImmutableArray())); }
    /// <inheritdoc />
    public ValueTask<IPreparedPrint> PrepareAsync(PrintRequest request, CancellationToken token)
    { token.ThrowIfCancellationRequested(); if (request.Form is not null) throw new DeliveryRefusalException(DeliveryIssue.Unavailable); Held++; return ValueTask.FromResult<IPreparedPrint>(new Prepared(request, () => Held--)); }
    /// <inheritdoc />
    public ValueTask<PageFrame> PreviewAsync(PrintRequest request, Guid pageId, CancellationToken token)
    { token.ThrowIfCancellationRequested(); return ValueTask.FromResult(SyntheticFeaturePreview.Create()); }
    private sealed class Prepared(PrintRequest request, Action release) : IPreparedPrint
    {
        private bool closed;
        public PrintRequest Request => request;
        public ValueTask ReleaseAsync(CancellationToken token)
        { token.ThrowIfCancellationRequested(); if (!closed) { closed = true; release(); } return ValueTask.CompletedTask; }
    }
}
/// <summary>Воспроизводимый имитатор заданий печати, отдельный от PDF24 и реальных UDC и очереди печати.</summary>
public sealed class SimulatedPrintAdapter(SimulatedDeliveryEndpoint endpoint) : IPrintAdapter
{
    /// <inheritdoc />
    public ValueTask<DeliveryReceipt> SubmitAsync(IPreparedPrint preparation, CancellationToken token) => endpoint.SubmitAsync(preparation.Request.IntentId, token);
    /// <inheritdoc />
    public ValueTask<DeliveryReceipt> ReconcileAsync(Guid intentId, int actorId, CancellationToken token) => endpoint.ReconcileAsync(intentId, token);
    /// <inheritdoc />
    public ValueTask<bool> CancelAsync(string jobId, CancellationToken token)
    { token.ThrowIfCancellationRequested(); return ValueTask.FromResult(false); }
}
