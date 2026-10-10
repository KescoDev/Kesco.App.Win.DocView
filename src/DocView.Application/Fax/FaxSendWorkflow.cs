using System.Security.Cryptography;
using System.Text.Json;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Prepared fax-server source, distinct from mail or Print/Download permission.</summary>
public interface IPreparedFax : IPreparedDelivery
{
    /// <summary>Exact capture held until the awaited server transfer ends.</summary>
    FaxSendRequest Request { get; }
}
/// <summary>Fax source preparation; composition must supply confirmed actual authority and audit before live activation.</summary>
public interface IFaxSendPreparation
{
    /// <summary>Checks current Send rights/version, prepares source hold and original fax audit admission.</summary>
    ValueTask<IPreparedFax> PrepareAsync(FaxSendRequest request, CancellationToken token);
    /// <summary>Final current fax Send authorization; never substitutes Email/Print/Download rights.</summary>
    ValueTask<bool> AuthorizeAsync(FaxSendRequest request, CancellationToken token);
}
/// <summary>Isolated fax-server boundary; no master sender procedure is probed by this package.</summary>
public interface IFaxSender
{
    /// <summary>One server submission only; lost response is Unknown and cannot cause automatic dialing.</summary>
    ValueTask<DeliveryReceipt> SubmitAsync(IPreparedFax preparation, CancellationToken token);
    /// <summary>Queries an exact submitted intent, never initiates a call.</summary>
    ValueTask<DeliveryReceipt> ReconcileAsync(Guid id, int actorId, CancellationToken token);
    /// <summary>Cancellation limitation is explicit; false does not prove that the call had no effects.</summary>
    ValueTask<bool> CancelAsync(string remoteId, CancellationToken token);
}
/// <summary>One fax send intent with final distinct rights and retained source ownership.</summary>
public sealed class FaxSendWorkflow(DeliveryCoordinator delivery, IFaxSendPreparation preparation, IFaxSender sender,
    FaxRecipientService? recipients = null)
{
    /// <summary>Captures and submits one authorized action; late UI changes cannot retarget it.</summary>
    public Task<DeliveryReceipt> SubmitAsync(FaxSendRequest request, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!request.IsValid()) return Task.FromResult(new DeliveryReceipt(request.IntentId, DeliveryState.NotStarted, DeliveryIssue.Invalid));
        var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(request)));
        return delivery.SendAsync(request.IntentId, fingerprint, PrepareAsync, SubmitAsync, token);
        async ValueTask<IPreparedDelivery> PrepareAsync(CancellationToken cancellation)
        {
            if (!await RecipientAuthorizedAsync(cancellation).ConfigureAwait(false))
                throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
            return await preparation.PrepareAsync(request, cancellation).ConfigureAwait(false);
        }
        async Task<bool> RecipientAuthorizedAsync(CancellationToken cancellation) =>
            recipients is null ? request.DirectoryRecipient is null : request.DirectoryRecipient is { } contact &&
                await recipients.AuthorizeAsync(contact, cancellation).ConfigureAwait(false);
        async ValueTask<DeliveryReceipt> SubmitAsync(IPreparedDelivery owner, CancellationToken cancellation)
        {
            if (owner is not IPreparedFax fax || fax.Request != request) return new(request.IntentId, DeliveryState.NotStarted, DeliveryIssue.PreparationFailed);
            if (!await preparation.AuthorizeAsync(request, cancellation).ConfigureAwait(false)) return new(request.IntentId, DeliveryState.NotStarted, DeliveryIssue.Denied);
            if (!await RecipientAuthorizedAsync(cancellation).ConfigureAwait(false)) return new(request.IntentId, DeliveryState.NotStarted, DeliveryIssue.SourceChanged);
            cancellation.ThrowIfCancellationRequested(); return await sender.SubmitAsync(fax, cancellation).ConfigureAwait(false);
        }
    }
    /// <summary>Explicit status query without any automatic repeat of a call or source preparation.</summary>
    public Task<DeliveryReceipt> ReconcileAsync(Guid id, int actorId, CancellationToken token) => actorId <= 0
        ? Task.FromResult(new DeliveryReceipt(id, DeliveryState.NotStarted, DeliveryIssue.Invalid))
        : delivery.ReconcileAsync(id, cancellation => sender.ReconcileAsync(id, actorId, cancellation), token);
}
