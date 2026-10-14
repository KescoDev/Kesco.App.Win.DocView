using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>After queue commit, invokes dbo.sp_ОтправкаСообщения in the Documents database, as legacy MessageDALC does.</summary>
/// <remarks>No direct master call is made by the client. The server procedure owns outgoing rules and the delivery launcher.
/// Nontransactional legacy boundary: UDP/launcher and preceding writes cannot be rolled back together.
/// The dedicated stand uses a separately selected emulator; absence of master launcher never silently selects it.</remarks>
public sealed class SqlMessageDispatcher(INonTransactionalDatabaseExecutor database) : IMessageDispatcher
{
    /// <inheritdoc />
    public async Task<bool> DispatchAsync(MessageQueuedReceipt receipt,CancellationToken token)
    {
        try
        {
            var rows=await database.ExecuteNonAtomicAsync<int>("MessageSend.Dispatch",Authorize+"""
                DECLARE @Result int;
                EXEC @Result = dbo.sp_ОтправкаСообщения @КодСообщения = @MessageId;
                IF @Result <> 0
                BEGIN
                    RAISERROR ('Message dispatch failed', 16, 1);
                    RETURN;
                END;
                SELECT 1;
                """,new{receipt.MessageId,receipt.DocumentId},token).ConfigureAwait(false);
            return rows.Count==1 && rows[0]==1;
        }
        catch(DatabaseFailureException error){throw new MessageSendException(error.OperationId.ToString("N"));}
    }
    internal const string Authorize="""
        SET NOCOUNT ON;
        IF (
            SELECT COUNT (*)
            FROM Инвентаризация.dbo.Сотрудники
            WHERE SID = SUSER_SID ()) <> 1
        RETURN;
        IF NOT EXISTS (
            SELECT 1
            FROM dbo.Сообщения m
            JOIN Инвентаризация.dbo.Сотрудники e ON e.КодСотрудника = m.КодСотрудникаОтправителя
            WHERE m.КодСообщения = @MessageId
            AND m.КодДокумента = @DocumentId
            AND e.SID = SUSER_SID ())
        RETURN;
        IF NOT EXISTS (
            SELECT 1
            FROM dbo.vwДокументы
            WHERE КодДокумента = @DocumentId)
        RETURN;
        
        """;
}
