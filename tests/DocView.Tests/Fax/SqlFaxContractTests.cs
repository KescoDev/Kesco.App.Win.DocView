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
        SqlTokenAssert.Contains("UPDATE vwФаксы SET " + column + "=@Value WHERE КодФакса=@Id", call.Sql);
        SqlTokenAssert.DoesNotContain("Status=", call.Sql); SqlTokenAssert.DoesNotContain("КодИзображенияДокумента=", call.Sql);
        SqlTokenAssert.Contains("Факсы_ИзображенияДокументов", database.Reads[0].Sql);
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
        SqlTokenAssert.Contains("ROW_NUMBER() OVER", query.Sql); SqlTokenAssert.Contains("NOT EXISTS", query.Sql);
        SqlTokenAssert.DoesNotContain("OFFSET", query.Sql); SqlTokenAssert.DoesNotContain("INFORMATION_SCHEMA", query.Sql); Assert.Empty(database.Writes);
        Assert.Equal(201, SqlBusinessAuditTests.Parameter(query.Parameters, "End"));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SqlFaxWorkspaceStore(database, new Rights(), 15));
    }

    [Fact]
    public async Task MailResendRequiresEstablishedMatchingReceiptAndWritesOnlyOriginalSpamColumn()
    {
        var database = Database(2, -1); var source = new SqlFaxWorkspaceStore(database, new Rights());
        var row = (await source.ReadAsync(7, 1, default))!;
        var capture = new FaxMailResendCapture(Guid.NewGuid(), 7, 1, row.Version);
        var receipt = new DeliveryReceipt(capture.MailIntentId, DeliveryState.Accepted, DeliveryIssue.None, "sent-item");
        Assert.Equal(FaxMailMarkState.Unavailable, await new SqlFaxMailResendMarker(database, source).MarkAsync(capture, receipt, default));
        var marker = new SqlFaxMailResendMarker(database, source, true);
        Assert.Equal(FaxMailMarkState.Unavailable, await marker.MarkAsync(capture,
            new(capture.MailIntentId, DeliveryState.Unknown, DeliveryIssue.Unconfirmed), default));
        Assert.Equal(FaxMailMarkState.Unavailable, await marker.MarkAsync(capture, receipt with { IntentId = Guid.NewGuid() }, default));
        Assert.Equal(FaxMailMarkState.SourceChanged, await marker.MarkAsync(capture with { FaxVersion = Guid.NewGuid() }, receipt, default));
        Assert.Empty(database.Writes);
        Assert.Equal(FaxMailMarkState.Marked, await marker.MarkAsync(capture, receipt, default));
        var write = Assert.Single(database.Writes);
        SqlTokenAssert.Contains("""
            UPDATE vwФаксы SET Спам = 1
            WHERE КодФакса = @Id
            AND Status =- 1
            """, write.Sql);
        SqlTokenAssert.DoesNotContain("SET Status", write.Sql); SqlTokenAssert.DoesNotContain("КодИзображенияДокумента=", write.Sql);
        database.Rows = Database(2, -1, true).Rows;
        Assert.Equal(FaxMailMarkState.AlreadyMarked, await marker.MarkAsync(capture, receipt, default));
        Assert.Single(database.Writes);
    }

    [Fact]
    public async Task MailMarkLostReplyRemainsUnknownWithoutChangingMailReceipt()
    {
        var database = Database(2, -1); var source = new SqlFaxWorkspaceStore(database, new Rights());
        var row = (await source.ReadAsync(7, 1, default))!;
        var capture = new FaxMailResendCapture(Guid.NewGuid(), 7, 1, row.Version);
        var receipt = new DeliveryReceipt(capture.MailIntentId, DeliveryState.Accepted, DeliveryIssue.None, "sent-item");
        database.LoseWriteResponse = true;
        Assert.Equal(FaxMailMarkState.Unknown, await new SqlFaxMailResendMarker(database, source, true).MarkAsync(capture, receipt, default));
        Assert.Equal(DeliveryState.Accepted, receipt.State); Assert.Single(database.Writes);
    }

    private static CapturingDatabase Database(int direction = 1, short status = 0, bool spam = false) => new()
    {
        Rows = JsonSerializer.Serialize(new[] { new { Id = 1, FolderId = 1, Direction = direction, Status = status,
            Read = false, Spam = spam, Saved = false, TransferEnded = new DateTime(2026, 10, 7), Description = "Synthetic fax",
            FileName = "synthetic.tif", Sender = "Sender", Recipient = "Recipient" } })
    };
    private sealed class Rights : IFaxOperatorRights
    {
        internal bool Edit = true;
        public ValueTask<FaxRights> ReadAsync(int actorId, int faxId, FaxDirection direction, CancellationToken token)
        { token.ThrowIfCancellationRequested(); return ValueTask.FromResult(new FaxRights(actorId == 7, Edit, true, true, true)); }
    }
}
