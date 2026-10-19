using System.Security.Cryptography;
using System.Text;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Explicit --stand-message-delivery adapter for the isolated synthetic stand, emulating the missing master launcher.</summary>
/// <remarks>Executes the hash-pinned original outgoing body, replacing only the absent launcher with the existing
/// delivery procedure. No stored object is created/altered. Delivery completes inline here, unlike production.
/// Refuses other datasets, UDP registrations or unrelated queued messages. Errors can leave partial effects;
/// the caller retains the committed message ID and never retries. Not a production fallback.</remarks>
public sealed class SqlStandMessageDispatcher(INonTransactionalDatabaseExecutor database) : IMessageDispatcher
{
    private const string OutgoingHash="59140CAA9705BC9D11BB42D2CD05130A421BC76991A9D74902FA56126274C2C5";
    /// <inheritdoc />
    public async Task<bool> DispatchAsync(MessageQueuedReceipt receipt,CancellationToken token)
    {
        try
        {
            var definitions=await database.QueryAsync<string>("StandMessage.Definition",
                """
                    SELECT definition
                    FROM sys.sql_modules
                    WHERE object_id = OBJECT_ID(N'dbo.sp_ОтправкаСообщения')
                    """,null,token).ConfigureAwait(false);
            string? definition=definitions.SingleOrDefault();
            if(definition is null || Convert.ToHexString(SHA256.HashData(Encoding.Unicode.GetBytes(definition)))!=OutgoingHash)
                throw new MessageSendException("stand-dispatch-definition-mismatch");
            int bodyStart=definition.IndexOf('\n',definition.IndexOf("\nAS",StringComparison.Ordinal)+1)+1;
            string body=definition[bodyStart..].Replace("""
                EXEC master.. sp_ДоставкаСообщенийStart
                ""","EXEC dbo.sp_ДоставкаСообщений",StringComparison.Ordinal);
            var rows=await database.ExecuteNonAtomicAsync<int>("StandMessage.Dispatch",Guard+SqlMessageDispatcher.Authorize+
                """
                    DECLARE @КодСообщения int = @MessageId;
                    
                    """+body+"""
                    
                    SELECT 1;
                    """,
                new{receipt.MessageId,receipt.DocumentId},token).ConfigureAwait(false);
            return rows.Count==1 && rows[0]==1;
        }
        catch(DatabaseFailureException error){throw new MessageSendException(error.OperationId.ToString("N"));}
    }
    /// <summary>Restricts the global legacy delivery procedure to the authorized synthetic stand with no external notification registrations.</summary>
    internal const string Guard="""
        SET NOCOUNT ON;
        IF DB_NAME () <> N'Документы'
        OR CONVERT (nvarchar (128), SERVERPROPERTY ('Edition')) NOT LIKE '%Developer%'
        OR (
            SELECT COUNT (*)
            FROM dbo.Документы) <> 140
        OR EXISTS (
            SELECT 1
            FROM dbo.Документы
            WHERE Описание NOT LIKE 'DOCVIEW-TEST-v1%')
        OR (
            SELECT COUNT (*)
            FROM Инвентаризация.dbo.Сотрудники) <> 3
        OR NOT EXISTS (
            SELECT 1
            FROM Инвентаризация.dbo.Сотрудники
            WHERE SID = SUSER_SID ()
            AND Login = 'docview.test.operator'
            AND Примечания = 'DOCVIEW-TEST-v1')
        OR EXISTS (
            SELECT 1
            FROM dbo.РегистрацияРассылки)
        OR EXISTS (
            SELECT 1
            FROM dbo.ПолучателиСообщенийНаОтправку
            WHERE КодСообщения <> @MessageId
            OR КодСотрудникаПолучателя NOT IN (1, 2, 3))
        BEGIN
            RAISERROR ('Synthetic delivery guard refused the environment', 16, 1);
            RETURN;
        END;
        
        """;
}
