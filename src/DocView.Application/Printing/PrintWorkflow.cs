using System.Security.Cryptography;
using System.Text.Json;
using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Application;

/// <summary>Finished print borrow prepared under the exact B16 layout and Print audit/mark contract.</summary>
public interface IPreparedPrint : IPreparedDelivery
{
    /// <summary>Exact immutable binding; settings cannot be changed after driver submission starts.</summary>
    PrintRequest Request { get; }
}

/// <summary>Consumer bridge to B14 finished preparation, retaining source holds; never Download permission.</summary>
public interface IPrintPreparation
{
    /// <summary>Reads exact current page-source versions and independent Print rights/support.</summary>
    ValueTask<OutputFactsReadResult> ReadFactsAsync(PrintRequest request, CancellationToken token);
    /// <summary>Prepares every page/layout/group/form and native LogPrint prerequisites before one submission.</summary>
    ValueTask<IPreparedPrint> PrepareAsync(PrintRequest request, CancellationToken token);
    /// <summary>Lazy page preview; returns one bounded owned pixel frame without preparing the entire print.</summary>
    ValueTask<PageFrame> PreviewAsync(PrintRequest request, Guid pageId, CancellationToken token);
}

/// <summary>Finite isolated printer boundary; a real adapter must own apartment/driver/spooler process supervision.</summary>
public interface IPrintAdapter
{
    /// <summary>Returns an actual job ID at submission, not physical-print completion; never automatically retries.</summary>
    ValueTask<DeliveryReceipt> SubmitAsync(IPreparedPrint preparation, CancellationToken token);
    /// <summary>Queries the exact known intent/job without another print submission.</summary>
    ValueTask<DeliveryReceipt> ReconcileAsync(Guid intentId, int actorId, CancellationToken token);
    /// <summary>Requests cancellation of an existing job; false/unsupported does not prove that no page was printed.</summary>
    ValueTask<bool> CancelAsync(string jobId, CancellationToken token);
    /// <summary>Retries only retained transport staging cleanup; never submits or changes job state.</summary>
    ValueTask<bool> RetryCleanupAsync(CancellationToken token) => ValueTask.FromResult(true);
}

/// <summary>Captured print workflow supplementing the existing B14 PrintContractRequired gate with explicit B16 settings.</summary>
/// <remarks>The unchanged B14 builder still performs all source/page/rights checks. Only its specific final
/// PrintContractRequired refusal may be supplemented here; no Email/Download substitution and no copied planner.
/// Native integration remains gated on the B-owned producer and the print-retry DIV.</remarks>
public sealed class PrintWorkflow(DeliveryCoordinator delivery, IPrintPreparation preparation, IPrintAdapter adapter)
{
    /// <summary>Prepares once and rechecks the exact Print selection immediately before driver submission.</summary>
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

    /// <summary>Reads one selected-page preview; presentation retains only its bounded pixel frame.</summary>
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

    /// <summary>Explicit status lookup only; the adapter's Accepted receipt is displayed as Submitted by print presentation.</summary>
    public Task<DeliveryReceipt> ReconcileAsync(Guid id, int actorId, CancellationToken token) => actorId <= 0
        ? Task.FromResult(new DeliveryReceipt(id, DeliveryState.NotStarted, DeliveryIssue.Invalid))
        : delivery.ReconcileAsync(id, cancellation => adapter.ReconcileAsync(id, actorId, cancellation), token);

    /// <summary>Requests cancellation only for an observed accepted job; it never changes the known submission receipt.</summary>
    public async ValueTask<bool> CancelJobAsync(DeliveryReceipt receipt, CancellationToken token)
    {
        if (receipt.State != DeliveryState.Accepted || !receipt.IsValidFor(receipt.IntentId) || receipt.RemoteId is null) return false;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(20));
        return await adapter.CancelAsync(receipt.RemoteId, deadline.Token).ConfigureAwait(false);
    }

    /// <summary>Releases both transport staging and producer holds before a known outcome can admit a new explicit intent.</summary>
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
