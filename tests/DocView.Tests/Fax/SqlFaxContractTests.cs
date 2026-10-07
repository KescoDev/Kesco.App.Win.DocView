using System.Text.Json;
using DocView.Application;
using DocView.Domain;
using DocView.Persistence.SqlServer;
using DocView.Tests.Mail;

namespace DocView.Tests.Fax;

public sealed class SqlFaxContractTests
{
    [Theory]
    [InlineData(FaxMutationKind.Description, "Описание")]
    [InlineData(FaxMutationKind.Spam, "Спам")]
    [InlineData(FaxMutationKind.Read, "Прочитан")]
    public async Task IncomingWritesOnlyCapturedColumnAndPreservesAssociationRead(FaxMutationKind kind, string column)
    {
        var database = Database(); var source = new SqlFaxWorkspaceStore(database, new Rights());
        var row = await source.ReadAsync(7, 1, default); Assert.NotNull(row);
        var mutation = new FaxMutation(Guid.NewGuid(), 7, 1, row.Version, kind, "Synthetic description", true);
        Assert.Equal(DeliveryState.Accepted, (await source.MutateAsync(mutation, default)).State);
        var call = Assert.Single(database.Writes);
        Assert.Contains("UPDATE vwФаксы SET " + column + "=@Value WHERE КодФакса=@Id", call.Sql);
        Assert.DoesNotContain("Status=", call.Sql); Assert.DoesNotContain("КодИзображенияДокумента=", call.Sql);
        Assert.Contains("Факсы_ИзображенияДокументов", database.Reads[0].Sql);
        Assert.Equal(1, SqlBusinessAuditTests.Parameter(call.Parameters, "Id"));
    }

    [Fact]
    public async Task FreshRightsOutgoingOrChangedSourcePreventWriteAndLostResponseIsUnknown()
    {
        var database = Database(); var rights = new Rights(); var source = new SqlFaxWorkspaceStore(database, rights);
        var row = (await source.ReadAsync(7, 1, default))!;
        var mutation = new FaxMutation(Guid.NewGuid(), 7, 1, row.Version, FaxMutationKind.Read, Value: true);
        rights.Edit = false; Assert.Equal(DeliveryIssue.Denied, (await source.MutateAsync(mutation, default)).Issue);
        rights.Edit = true; Assert.Equal(DeliveryIssue.SourceChanged, (await source.MutateAsync(mutation with { Version = Guid.NewGuid() }, default)).Issue);
        database.Rows = Database(direction: 2).Rows;
        Assert.Equal(DeliveryIssue.Denied, (await source.MutateAsync(mutation, default)).Issue); Assert.Empty(database.Writes);
        database.Rows = Database().Rows; database.LoseWriteResponse = true;
        Assert.Equal(DeliveryState.Unknown, (await source.MutateAsync(mutation, default)).State); Assert.Single(database.Writes);
    }

    [Fact]
    public async Task UnsavedPagingUsesSql2008WindowSyntaxAndNoSchemaOrStatusWrite()
    {
        var database = Database(); var source = new SqlFaxWorkspaceStore(database, new Rights());
        var page = await source.ListAsync(new(7, 1, FaxDirection.Incoming, true, 100), default); Assert.Single(page.Items);
        var query = Assert.Single(database.Reads);
        Assert.Contains("ROW_NUMBER() OVER", query.Sql); Assert.Contains("NOT EXISTS", query.Sql);
        Assert.DoesNotContain("OFFSET", query.Sql); Assert.DoesNotContain("INFORMATION_SCHEMA", query.Sql); Assert.Empty(database.Writes);
        Assert.Equal(201, SqlBusinessAuditTests.Parameter(query.Parameters, "End"));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SqlFaxWorkspaceStore(database, new Rights(), 15));
    }

    private static CapturingDatabase Database(int direction = 1) => new()
    {
        Rows = JsonSerializer.Serialize(new[] { new { Id = 1, FolderId = 1, Direction = direction, Status = (short)0,
            Read = false, Spam = false, Saved = false, TransferEnded = new DateTime(2026, 10, 7), Description = "Synthetic fax",
            FileName = "synthetic.tif", Sender = "Sender", Recipient = "Recipient" } })
    };
    private sealed class Rights : IFaxOperatorRights
    {
        internal bool Edit = true;
        public ValueTask<FaxRights> ReadAsync(int actorId, int faxId, FaxDirection direction, CancellationToken token)
        { token.ThrowIfCancellationRequested(); return ValueTask.FromResult(new FaxRights(actorId == 7, Edit, true, true, true)); }
    }
}
