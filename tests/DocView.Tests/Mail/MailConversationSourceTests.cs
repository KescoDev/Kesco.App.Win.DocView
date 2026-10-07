using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Persistence.SqlServer;

namespace DocView.Tests.Mail;

public sealed class MailConversationSourceTests
{
    [Fact]
    public async Task SqlCatalogRetainsOriginalOperatorImageScopeAndNeverLoadsBodiesOrWrites()
    {
        var database = new CapturingDatabase { Rows = "[\"SYNTHETIC-CONVERSATION\"]" };
        var catalog = new SqlMailConversationCatalog(database); var page = await catalog.ReadAsync(7, 22, null, default);
        Assert.Single(page.ConversationIds); Assert.Null(page.Continuation);
        var query = Assert.Single(database.Reads);
        Assert.Contains("l.КодИзображенияДокумента=@ImageId AND l.КодСотрудника=@ActorId", query.Sql);
        Assert.Contains("GROUP BY l.ИдентификаторБеседы", query.Sql); Assert.Contains("ROW_NUMBER() OVER", query.Sql);
        Assert.DoesNotContain("ТекстПисьма", query.Sql); Assert.Equal(101, SqlBusinessAuditTests.Parameter(query.Parameters, "End"));
        database.Rows = "[]"; Assert.False(await catalog.ContainsAsync(7, 22, "OTHER-CONVERSATION", default)); Assert.Empty(database.Writes);
    }

    [Fact]
    public async Task EachMailboxPageUsesFreshCatalogAndRevokedMembershipNeverReadsBody()
    {
        var catalog = new Catalog(); var mailbox = new Mailbox(); var source = new MailConversationSource(catalog, mailbox);
        var first = await source.ReadAsync(7, 22, null, default); Assert.NotNull(first.Continuation);
        await source.ReadAsync(7, 22, first.Continuation, default); Assert.Equal(2, catalog.Reads); Assert.Equal("EWS-NEXT", mailbox.LastCursor);
        catalog.Allowed = false;
        var refused = await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await source.ReadMessageAsync(7, 22, first.Items[0], default));
        Assert.Equal(DeliveryIssue.Denied, refused.Issue); Assert.Equal(0, mailbox.BodyReads);
        mailbox.ForeignConversation = true;
        await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await source.ReadAsync(7, 22, null, default));
        Assert.Equal(0, mailbox.BodyReads);
    }
    private sealed class Catalog : IMailConversationCatalog
    {
        internal int Reads; internal bool Allowed = true;
        public ValueTask<MailConversationCatalogPage> ReadAsync(int actorId, int imageId, string? cursor, CancellationToken token)
        { Reads++; return ValueTask.FromResult(new MailConversationCatalogPage(["SYNTHETIC-CONVERSATION"], null)); }
        public ValueTask<bool> ContainsAsync(int actorId, int imageId, string id, CancellationToken token) => ValueTask.FromResult(Allowed);
    }
    private sealed class Mailbox : IEwsConversationReader
    {
        internal bool ForeignConversation; internal int BodyReads; internal string? LastCursor;
        public ValueTask<MailConversationPage> ReadAsync(int actorId, ImmutableArray<string> ids, string? cursor, CancellationToken token)
        {
            LastCursor = cursor; Assert.Single(ids);
            return ValueTask.FromResult(new MailConversationPage([new(ForeignConversation ? "FOREIGN" : ids[0], "SYNTHETIC-ITEM", "Synthetic", DateTimeOffset.UnixEpoch)], cursor is null ? "EWS-NEXT" : null));
        }
        public ValueTask<MailMessage> ReadMessageAsync(int actorId, MailConversation selected, CancellationToken token) { BodyReads++; throw new NotSupportedException(); }
        public ValueTask<IMailConversationSubscription> SubscribeAsync(int actorId, Action<MailConversationEvent> invalidate, CancellationToken token) => throw new NotSupportedException();
    }
}
