using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Simulation;

/// <summary>Own synthetic print preparation/preview; no native driver, EForm render or UDC capability is implied.</summary>
public sealed class SimulatedPrintPreparation(ImmutableArray<OutputItemFacts> facts) : IPrintPreparation
{
    /// <summary>Current-fact mutation for exact Print right/source revocation regression.</summary>
    public Func<OutputItemFacts, OutputItemFacts>? CurrentFacts { get; set; }
    /// <summary>Actual simulator holds, released only after submitted/unknown/cancel work ends.</summary>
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
/// <summary>Deterministic print job simulator, distinct from PDF24 and the actual UDC/spooler.</summary>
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
