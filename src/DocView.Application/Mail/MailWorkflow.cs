using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Exact capture and validated B14 mail plan passed to the producer; no Download authorization.</summary>
public sealed record MailPreparationRequest(MailDraft Draft, OutputPlan Plan)
{
    /// <summary>Excludes source names and private draft content from incidental diagnostics.</summary>
    public override string ToString() => nameof(MailPreparationRequest);
}

/// <summary>One already-open finished attachment and its independent producer hold.</summary>
/// <remarks>Stream is read-only at position zero; the prepared owner closes it after transport consumption.
/// Length and ItemId must match the exact plan. Paths are not part of this consumer contract.</remarks>
public sealed record MailAttachmentRead(Guid ItemId, Stream Content, long Length, string ContentType);

/// <summary>All prepared attachments plus legacy mail audit/mark admission, retained through send completion.</summary>
public interface IPreparedMail : IPreparedDelivery
{
    /// <summary>Exact request binding, including the reviewed plan and recipient/audit inputs.</summary>
    MailPreparationRequest Preparation { get; }
    /// <summary>Completed attachments in exact selected order; no partial send is permitted.</summary>
    ImmutableArray<MailAttachmentRead> Attachments { get; }
}

/// <summary>B14 consumer preparation and current Email facts; native implementation is supplied by B integration.</summary>
public interface IMailPreparation
{
    /// <summary>Reads current source/version and independent Email rights without fallback to captured rights.</summary>
    ValueTask<OutputFactsReadResult> ReadFactsAsync(MailDraft draft, CancellationToken token);
    /// <summary>Transfers every prepared attachment and native legacy mail audit/mark prerequisites or nothing.</summary>
    /// <remarks>Caller owns a successful lease; producer cleans a throwing attempt. Mail business audit preserves
    /// LogEmail image/recipient writes and UID correlation; it is never replaced with Download or diagnostic logging.</remarks>
    ValueTask<IPreparedMail> PrepareAsync(MailPreparationRequest request, CancellationToken token);
}

/// <summary>Existing EWS 2010/2013 send-and-save-copy semantics; simulator is a separate implementation.</summary>
/// <remarks>One dispatch only; no automatic retry of CreateItem/SendItem after response loss. Reads all owned
/// streams during this awaited call and releases transport access before completion, even on exceptions.
/// Production must use an established mailbox/allowed send-as contract, not mutate primary addresses.</remarks>
public interface IMailTransport
{
    /// <summary>Sends the exact prepared request once; Accepted means server acceptance, never recipient delivery.</summary>
    ValueTask<DeliveryReceipt> SendAsync(IPreparedMail preparation, CancellationToken token);
    /// <summary>Finds the exact UID intent, returning accepted ItemId evidence or Unknown; never sends.</summary>
    ValueTask<DeliveryReceipt> ReconcileAsync(Guid intentId, int actorId, CancellationToken token);
}

/// <summary>Mail use case preserving complete preparation, final Email review and one-send intent.</summary>
public sealed class MailWorkflow(DeliveryCoordinator delivery, IMailPreparation preparation, IMailTransport transport)
{
    /// <summary>Validates capture and delegates one finite owned action; GUI draft changes cannot retarget it.</summary>
    public Task<DeliveryReceipt> SendAsync(MailDraft draft, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (!draft.IsValid()) return Task.FromResult(new DeliveryReceipt(draft.IntentId, DeliveryState.NotStarted, DeliveryIssue.Invalid));
        var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(draft)));
        MailPreparationRequest? expected = null;
        return delivery.SendAsync(draft.IntentId, fingerprint, PrepareAsync, SubmitAsync, token);

        async ValueTask<IPreparedDelivery> PrepareAsync(CancellationToken cancellation)
        {
            var plan = Review(draft, await preparation.ReadFactsAsync(draft, cancellation).ConfigureAwait(false), cancellation);
            if (plan.Plan is null) throw new DeliveryRefusalException(Map(plan.Issue));
            expected = new(draft, plan.Plan);
            return await preparation.PrepareAsync(expected, cancellation).ConfigureAwait(false);
        }

        async ValueTask<DeliveryReceipt> SubmitAsync(IPreparedDelivery owner, CancellationToken cancellation)
        {
            var lease = (IPreparedMail)owner;
            if (expected is null || lease.Preparation != expected || lease.Attachments.IsDefault || lease.Attachments.Length != expected.Plan.Items.Length)
                return new(draft.IntentId, DeliveryState.NotStarted, DeliveryIssue.PreparationFailed);
            for (int i = 0; i < lease.Attachments.Length; i++)
            {
                var item = lease.Attachments[i];
                if (item is null || item.ItemId != expected.Plan.Items[i].ReviewedFacts.ItemId || item.Length <= 0 ||
                    item.Content is null || !item.Content.CanRead || item.Content.CanWrite ||
                    item.Content.CanSeek && item.Content.Position != 0 || item.ContentType is not { Length: > 0 and <= 128 })
                    return new(draft.IntentId, DeliveryState.NotStarted, DeliveryIssue.PreparationFailed);
            }
            var review = Review(draft, await preparation.ReadFactsAsync(draft, cancellation).ConfigureAwait(false), cancellation);
            if (review.Plan is null) return new(draft.IntentId, DeliveryState.NotStarted, Map(review.Issue));
            cancellation.ThrowIfCancellationRequested();
            return await transport.SendAsync(lease, cancellation).ConfigureAwait(false);
        }
    }

    private static OutputPlanResult Review(MailDraft draft, OutputFactsReadResult facts, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return draft.ConfirmedWithoutAttachments && facts.Status == OutputFactsReadStatus.Completed && facts.Facts.IsEmpty
            ? OutputPlanBuilder.BuildConfirmedBodyOnlyEmail(draft.Attachments) : OutputPlanReview.Review(draft.Attachments, facts, token);
    }

    /// <summary>Explicit UID status lookup; cannot create another letter, change addresses or repeat archive audit.</summary>
    public Task<DeliveryReceipt> ReconcileAsync(Guid intentId, int actorId, CancellationToken token) => actorId <= 0
        ? Task.FromResult(new DeliveryReceipt(intentId, DeliveryState.NotStarted, DeliveryIssue.Invalid))
        : delivery.ReconcileAsync(intentId, cancellation => transport.ReconcileAsync(intentId, actorId, cancellation), token);

    private static DeliveryIssue Map(OutputPlanIssue issue) => issue switch
    {
        OutputPlanIssue.TransportDenied or OutputPlanIssue.MixedRights => DeliveryIssue.Denied,
        OutputPlanIssue.SourceChanged => DeliveryIssue.SourceChanged,
        OutputPlanIssue.FactsUnavailable or OutputPlanIssue.TransportUnsupported => DeliveryIssue.Unavailable,
        _ => DeliveryIssue.Invalid
    };
}
