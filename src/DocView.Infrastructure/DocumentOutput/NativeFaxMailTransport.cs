using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Граница исполнителя вывода: установленный результат почты запускает только исходную защищённую отметку факса.</summary>
/// <remarks>Read-only EWS reconciliation uses the same intent/actor binding after restart. Mark failure leaves the actual
/// Accepted receipt intact and is separately diagnosed. No early mark, archive audit, pathname cleanup or fax redial.</remarks>
public sealed class NativeFaxMailTransport(IMailTransport mail, FileMailAuditIntentStore intents, IFaxMailResendMarker marker,
    int actor, ILogger<NativeFaxMailTransport> logger) : IMailTransport
{
    /// <inheritdoc />
    public async ValueTask<DeliveryReceipt> SendAsync(IPreparedMail preparation, CancellationToken token)
    {
        if (preparation.Preparation.Draft.ActorId != actor) throw new DeliveryRefusalException(DeliveryIssue.Denied);
        if (await intents.ReadFaxAsync(preparation.Preparation.Draft.IntentId, actor, token).ConfigureAwait(false) is null)
            return new(preparation.Preparation.Draft.IntentId, DeliveryState.NotStarted, DeliveryIssue.Unconfirmed);
        var receipt = await mail.SendAsync(preparation, token).ConfigureAwait(false);
        await FinishAsync(receipt, preparation.Preparation.Draft.IntentId, token).ConfigureAwait(false); return receipt;
    }
    /// <inheritdoc />
    public async ValueTask<DeliveryReceipt> ReconcileAsync(Guid intent, int currentActor, CancellationToken token)
    {
        if (actor != currentActor) return new(intent, DeliveryState.NotStarted, DeliveryIssue.Denied);
        var receipt = await mail.ReconcileAsync(intent, actor, token).ConfigureAwait(false);
        await FinishAsync(receipt, intent, token).ConfigureAwait(false); return receipt;
    }
    private async ValueTask FinishAsync(DeliveryReceipt receipt, Guid intent, CancellationToken token)
    {
        if (receipt.State != DeliveryState.Accepted || !receipt.IsValidFor(intent)) return;
        using var scope = DiagnosticOperationScope.Begin(logger, intent);
        try
        {
            var capture = await intents.ReadFaxAsync(intent, actor, token).ConfigureAwait(false) ?? throw new DeliveryRefusalException(DeliveryIssue.Unconfirmed);
            // Only outgoing failed fax is eligible for the original Status=-1 conditional update.
            var outcome = await marker.MarkAsync(capture, receipt, token).ConfigureAwait(false);
            logger.Log(outcome is FaxMailMarkState.Marked or FaxMailMarkState.AlreadyMarked ? LogLevel.Information : LogLevel.Warning,
                new EventId(2440, "FaxMailMarkOutcome"), "Fax mail {FaxId} {Step} ended with {Outcome}", capture.FaxId, "MarkResend", outcome);
        }
        catch (Exception error)
        {
            try
            {
                logger.Log(error is OperationCanceledException or DeliveryRefusalException ? LogLevel.Warning : LogLevel.Error,
                new EventId(2441, "FaxMailMarkFailure"), error, "Fax mail {Step} ended with {Outcome}", "MarkResend", "AcceptedMarkIncomplete");
            }
            catch { }
        }
    }
}
