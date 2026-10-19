using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Persistence.SqlServer;

/// <summary>Исходная запись FaxDALC.MarkResend после установленного принятия EWS; включение требует опубликованного согласованного контракта.</summary>
/// <remarks>Only Spam is assigned, only where original Status=-1. No status/date/operator/association fields or new
/// audit workflow. Reconciliation rereads before any write; a failed completion never sends another letter.</remarks>
public sealed class SqlFaxMailResendMarker(INonTransactionalDatabaseExecutor database, IFaxWorkspaceStore workspace,
    bool acceptedOutcomeDivEnabled = false, ILogger<SqlFaxMailResendMarker>? logger = null) : IFaxMailResendMarker
{
    private readonly ILogger<SqlFaxMailResendMarker> logger = logger ?? NullLogger<SqlFaxMailResendMarker>.Instance;
    /// <inheritdoc />
    public async ValueTask<FaxMailMarkState> MarkAsync(FaxMailResendCapture capture, DeliveryReceipt mailReceipt, CancellationToken token)
    {
        if (!acceptedOutcomeDivEnabled || capture.MailIntentId == Guid.Empty || capture.ActorId <= 0 || capture.FaxId <= 0 ||
            capture.FaxVersion == Guid.Empty || mailReceipt.State != DeliveryState.Accepted || !mailReceipt.IsValidFor(capture.MailIntentId))
            return FaxMailMarkState.Unavailable;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(20));
        using var correlation = this.logger.BeginScope(new Dictionary<string, object?> { ["OperationId"] = capture.MailIntentId });
        FaxSummary? row;
        try { row = await workspace.ReadAsync(capture.ActorId, capture.FaxId, deadline.Token).ConfigureAwait(false); }
        catch (Exception error) { Failure(error, "ReadCurrent", capture.FaxId); return FaxMailMarkState.Unavailable; }
        if (row is null || row.Id != capture.FaxId || !row.Rights.Read || !row.Rights.MailResend || !row.CanMarkResend)
            return FaxMailMarkState.Unavailable;
        if (row.Spam) return FaxMailMarkState.AlreadyMarked;
        if (row.Version != capture.FaxVersion) return FaxMailMarkState.SourceChanged;
        deadline.Token.ThrowIfCancellationRequested();
        try
        {
            var changed = await database.ExecuteNonAtomicAsync<int>("Fax.Mail.MarkResend", """
                IF (
                    SELECT COUNT (*)
                    FROM Инвентаризация.dbo.Сотрудники
                    WHERE SID = SUSER_SID ()) <> 1
                RETURN;
                IF NOT EXISTS (
                    SELECT 1
                    FROM Инвентаризация.dbo.Сотрудники
                    WHERE SID = SUSER_SID ()
                    AND КодСотрудника = @ActorId)
                RETURN;
                UPDATE vwФаксы SET Спам = 1
                WHERE КодФакса = @Id
                AND Status =- 1;
                SELECT @@ROWCOUNT;
                """, new { capture.ActorId, Id = capture.FaxId }, deadline.Token).ConfigureAwait(false);
            return changed.Count == 1 && changed[0] == 1 ? FaxMailMarkState.Marked : FaxMailMarkState.Unknown;
        }
        catch (Exception error) { Failure(error, "OriginalUpdate", capture.FaxId); return FaxMailMarkState.Unknown; }
    }

    private void Failure(Exception error, string step, int fax)
    {
        try
        {
            this.logger.Log(error is OperationCanceledException ? LogLevel.Warning : LogLevel.Error,
            new EventId(2442, "NativeFaxMarkFailure"), error,
            "Native fax mark {FaxId} {Step} ended with {Outcome}", fax, step, "Unconfirmed");
        }
        catch { }
    }
}
