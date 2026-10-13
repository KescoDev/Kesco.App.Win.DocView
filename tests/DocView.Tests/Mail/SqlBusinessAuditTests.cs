using System.Data;
using System.Text.Json;
using Dapper;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Persistence.SqlServer;
using DocView.Tests.DocumentOutput;

namespace DocView.Tests.Mail;

public sealed class SqlBusinessAuditTests
{
    [Fact]
    public async Task MailAuditPreservesImageRecipientWritesAndOmitsServerOwnedFields()
    {
        var item = OutputFixtures.Paged(archive: true);
        var draft = MailWorkflowTests.Draft() with { Recipients = [new("one@example.invalid", "One", 11, 12), new("two@example.invalid", "Two")],
            Attachments = new(OutputTransport.Email, "", [item]) };
        var reviewed = OutputPlanBuilder.Build(draft.Attachments, [item.CapturedFacts]); Assert.NotNull(reviewed.Plan);
        var database = new CapturingDatabase(); var audit = new SqlMailBusinessAudit(database);
        var rows = await audit.CreateAsync(new(draft, reviewed.Plan!), default); Assert.Equal(2, rows.Length);
        Assert.Equal(new[] { 0, 1 }, rows.Select(x => x.RecipientIndex));
        Assert.All(database.Writes, call =>
        {
            SqlTokenAssert.Contains("INSERT logEmail", call.Sql); SqlTokenAssert.Contains("КодДокумента,КодИзображенияДокумента,КодСотрудника", call.Sql);
            SqlTokenAssert.Contains("EmailПолучателя", call.Sql); SqlTokenAssert.Contains("ТемаПисьма,ТекстПисьма", call.Sql);
            SqlTokenAssert.DoesNotContain("ВремяОтправки", call.Sql); SqlTokenAssert.DoesNotContain("ИдентификаторПисьма", call.Sql);
            Assert.Equal(123, Parameter(call.Parameters, "DocId")); Assert.Equal(456, Parameter(call.Parameters, "ImageId"));
            Assert.True(Assert.IsType<DbString>(Parameter(call.Parameters, "RecipientEmail")).IsAnsi);
        });
        SqlTokenAssert.Contains("КодЛицаПолучателяПодчинённого", database.Writes[0].Sql);
        SqlTokenAssert.DoesNotContain("КодЛицаПолучателя", database.Writes[1].Sql);
        database.Result = 1; await audit.CorrelateAsync(rows, "SYNTHETIC-CONVERSATION", "SYNTHETIC-ITEM", default);
        Assert.All(database.Writes.Skip(2), call => SqlTokenAssert.Contains("""
            UPDATE logEmail SET ИдентификаторБеседы = @ConversationId,
            ИдентификаторПисьма = @ItemId
            WHERE КодEmail = @Id
            """, call.Sql));
        Assert.Empty(database.Reads); // No schema/procedure inspection; source write contract only.
    }

    [Fact]
    public async Task CorrelationRejectsMixedOwnersAndZeroChangedRows()
    {
        var database = new CapturingDatabase { Result = 0 }; var audit = new SqlMailBusinessAudit(database);
        var id = Guid.NewGuid(); var item = Guid.NewGuid(); var row = new MailAuditRow(id, item, 7, 0, 1);
        var mixed = await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await audit.CorrelateAsync([row, row with { ActorId = 8, LogEmailId = 2, RecipientIndex = 1 }], "conversation", "item", default));
        Assert.Equal(DeliveryIssue.Invalid, mixed.Issue); Assert.Empty(database.Writes);
        var failure = await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await audit.CorrelateAsync([row], "conversation", "item", default));
        Assert.Equal(DeliveryIssue.AuditFailed, failure.Issue); Assert.Single(database.Writes);
    }

    internal static object? Parameter(object? value, string name) => value?.GetType().GetProperty(name)?.GetValue(value);
}

// Captures provider commands without connecting to any database or shared fixture. Synthetic generic
// rows use public JSON mapping rather than reflection into private production constructors.
internal sealed class CapturingDatabase : INonTransactionalDatabaseExecutor
{
    internal sealed record Call(string Name, string Sql, object? Parameters);
    internal readonly List<Call> Writes = [];
    internal readonly List<Call> Reads = [];
    internal int Result = 1;
    internal bool LoseWriteResponse;
    internal string Rows = "[]";
    public Task<IReadOnlyList<T>> QueryAsync<T>(string name, string sql, object? parameters, CancellationToken token, CommandType type = CommandType.Text)
    {
        token.ThrowIfCancellationRequested(); Assert.Equal(CommandType.Text, type); Reads.Add(new(name, sql, parameters));
        return Task.FromResult<IReadOnlyList<T>>(JsonSerializer.Deserialize<T[]>(Rows)!);
    }
    public Task<IReadOnlyList<T>> ExecuteNonAtomicAsync<T>(string name, string sql, object? parameters, CancellationToken token, CommandType type = CommandType.Text)
    {
        token.ThrowIfCancellationRequested(); Assert.Equal(CommandType.Text, type); Writes.Add(new(name, sql, parameters));
        if (LoseWriteResponse) throw new OperationCanceledException();
        return Task.FromResult<IReadOnlyList<T>>([(T)(object)(name == "Mail.Audit.Create" ? Writes.Count : Result)]);
    }
}
