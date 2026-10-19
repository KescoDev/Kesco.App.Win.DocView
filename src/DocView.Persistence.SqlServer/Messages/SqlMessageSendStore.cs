using System.Xml.Linq;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Совместимая с SQL 2008 R2 фиксация сообщения и очереди и чтение подписчиков; всё выполнение принадлежит DataAccess.</summary>
/// <remarks>Preserves original insert triggers, sender SID attribution and personal/common fields. DIV-003 checks
/// every recipient under HOLDLOCK before inserting, including saved inactive recipients that still exist.
/// Dispatch remains separate from commit, through an explicit production or stand adapter. No DDL or retry.</remarks>
public sealed class SqlMessageSendStore(ITransactionalDatabaseExecutor database,IMessageDispatcher dispatcher) : IMessageSendStore,IMessageComposeReader
{
    /// <inheritdoc />
    public async Task<MessageQueuedReceipt?> PrepareAsync(MessageSubmission message,CancellationToken token)
    {
        // Protect the persistence port even if an adapter is called outside the validated Application send plan.
        var validated=MessageSendPlan.Create([message.DocumentId],message.Personal?"":message.Body,
            message.RecipientIds.Select(id=>new MessageRecipientDraft(id,!message.Personal,message.Personal?message.Body:"")).ToArray());
        if(validated.Messages.Count!=1 || validated.Messages[0].Body!=message.Body)throw new ArgumentException("Invalid normalized message.");
        try
        {
            var rows=await database.WriteAsync<MessageQueuedReceipt>("MessageSend.Prepare",PrepareSql,
                new{message.DocumentId,message.Body,message.Personal,message.ActorId,Recipients=Xml(message.RecipientIds)},token).ConfigureAwait(false);
            return rows.SingleOrDefault();
        }
        catch(DatabaseFailureException error){throw new MessageSendException(error.OperationId.ToString("N"));}
    }
    /// <inheritdoc />
    public Task<bool> DispatchAsync(MessageQueuedReceipt receipt,CancellationToken token)=>dispatcher.DispatchAsync(receipt,token);

    /// <inheritdoc />
    public async Task<MessageComposeContext?> LoadAsync(IReadOnlyList<int> documents,CancellationToken token)
    {
        if(documents.Count is 0 or >100 || documents.Any(id=>id<=0) || documents.Distinct().Count()!=documents.Count)throw new ArgumentException("Invalid compose selection.");
        try
        {
            var rows=await database.QueryAsync<ContextRow>("MessageSend.Context",Identity+"""
                DECLARE @X xml = CONVERT (xml, @Documents);
                DECLARE @Ids table (Id int PRIMARY KEY);
                INSERT @Ids
                SELECT n.value ('@id', 'int')
                FROM @X.nodes ('/ids/i') a (n);
                IF EXISTS (
                    SELECT 1
                    FROM @Ids i
                    WHERE NOT EXISTS (
                        SELECT 1
                        FROM dbo.vwДокументы d
                        WHERE d.КодДокумента = i.Id))
                RETURN;
                SELECT TOP (10001) @Current AS CurrentEmployeeId,
                e.КодСотрудника AS EmployeeId,
                CONVERT (bit, ISNULL ((
                            SELECT ПереходНаСледующийПриОтправкеСообщения
                            FROM dbo.vwНастройки), 1)) AS GoToNext,
                CASE WHEN @Language = 'ru' THEN e.Сотрудник
                ELSE e.Employee
                END AS Name
                FROM (
                    SELECT 1 AS Anchor) a
                LEFT
                JOIN Инвентаризация.dbo.Сотрудники e ON e.Состояние < 3
                AND EXISTS (
                    SELECT 1
                    FROM dbo.vwПодписчикиДокументов s
                    JOIN @Ids i ON i.Id = s.КодДокумента
                    WHERE s.КодСотрудника = e.КодСотрудника)
                ORDER BY e.КодСотрудника;
                """,new{Documents=Xml(documents)},token).ConfigureAwait(false);
            if(rows.Count==0)return null;
            if(rows.Count>10000)throw new InvalidDataException("Subscriber capacity exceeded.");
            return new(rows[0].CurrentEmployeeId,rows.Where(x=>x.EmployeeId.HasValue).Select(x=>new MessageEmployee(x.EmployeeId!.Value,x.Name!)).ToArray()){GoToNext=rows[0].GoToNext};
        }
        catch(DatabaseFailureException error){throw new MessageSendException(error.OperationId.ToString("N"));}
    }
    private static string Xml(IEnumerable<int> ids)=>new XElement("ids",ids.Select(id=>new XElement("i",new XAttribute("id",id)))).ToString(SaveOptions.DisableFormatting);
    private const string Identity="""
        SET NOCOUNT ON;
        IF (
            SELECT COUNT (*)
            FROM Инвентаризация.dbo.Сотрудники
            WHERE SID = SUSER_SID ()) <> 1
        RETURN;
        DECLARE @Current int,
        @Language varchar (10);
        SELECT @Current = КодСотрудника,
        @Language = Язык
        FROM Инвентаризация.dbo.Сотрудники
        WHERE SID = SUSER_SID ();
        
        """;
    /// <summary>Блокирует идентификаторы оператора, документов и получателей, отклоняет любой отсутствующий, затем передаёт предметные правила и аудит исходным триггерам.</summary>
    internal const string PrepareSql="""
        SET NOCOUNT ON;
        DECLARE @Current int,
        @MessageId int,
        @X xml = CONVERT (xml, @Recipients);
        IF (
            SELECT COUNT (*)
            FROM Инвентаризация.dbo.Сотрудники WITH (HOLDLOCK)
            WHERE SID = SUSER_SID ()) <> 1
        RETURN;
        SELECT @Current = КодСотрудника
        FROM Инвентаризация.dbo.Сотрудники WITH (HOLDLOCK)
        WHERE SID = SUSER_SID ();
        IF @ActorId < 0
        OR (@ActorId > 0
            AND @ActorId <> @Current)
        RETURN;
        IF NOT EXISTS (
            SELECT 1
            FROM dbo.vwДокументы WITH (HOLDLOCK)
            WHERE КодДокумента = @DocumentId)
        RETURN;
        DECLARE @Ids table (Id int PRIMARY KEY);
        INSERT @Ids
        SELECT n.value ('@id', 'int')
        FROM @X.nodes ('/ids/i') a (n);
        IF NOT EXISTS (
            SELECT 1
            FROM @Ids)
        RETURN;
        IF EXISTS (
            SELECT 1
            FROM @Ids i
            WHERE NOT EXISTS (
                SELECT 1
                FROM Инвентаризация.dbo.Сотрудники e WITH (HOLDLOCK)
                WHERE e.КодСотрудника = i.Id))
        RETURN;
        INSERT dbo.Сообщения (Сообщение, КодДокумента, КодСотрудникаОтправителя, Отправитель, Sender, Персональное, Получатели,
            Recipients)
        SELECT @Body,
        @DocumentId,
        s.КодСотрудника,
        s.ФИО,
        s.IOF,
        @Personal,
        CASE WHEN (
            SELECT COUNT (*)
            FROM @Ids) = 1 THEN (
            SELECT ФИО
            FROM Инвентаризация.dbo.Сотрудники
            WHERE КодСотрудника = (
                SELECT MIN (Id)
                FROM @Ids))
        ELSE ''
        END,
        CASE WHEN (
            SELECT COUNT (*)
            FROM @Ids) = 1 THEN (
            SELECT IOF
            FROM Инвентаризация.dbo.Сотрудники
            WHERE КодСотрудника = (
                SELECT MIN (Id)
                FROM @Ids))
        ELSE ''
        END
        FROM Инвентаризация.dbo.Сотрудники s
        WHERE s.КодСотрудника = @Current;
        SET @MessageId = CONVERT (int, SCOPE_IDENTITY ());
        IF @MessageId IS NULL
        OR @MessageId < 1
        BEGIN
            RAISERROR ('Message insert failed', 16, 1);
            RETURN;
        END;
        INSERT dbo.ПолучателиСообщенийНаОтправку (КодСообщения, КодСотрудникаПолучателя)
        SELECT @MessageId,
        Id
        FROM @Ids;
        IF @@ROWCOUNT <> (
            SELECT COUNT (*)
            FROM @Ids)
        BEGIN
            RAISERROR ('Recipient queue incomplete', 16, 1);
            RETURN;
        END;
        SELECT @MessageId AS MessageId,
        @DocumentId AS DocumentId;
        """;
    private sealed record ContextRow(int CurrentEmployeeId,int? EmployeeId,bool GoToNext,string? Name);
}
