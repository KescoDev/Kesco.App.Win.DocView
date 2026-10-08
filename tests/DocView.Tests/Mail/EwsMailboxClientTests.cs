using System.Collections.Immutable;
using System.Net;
using System.Text;
using System.Xml.Linq;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Simulation;

namespace DocView.Tests.Mail;

public sealed partial class EwsMailboxClientTests
{
    private static readonly XNamespace S = "http://schemas.xmlsoap.org/soap/envelope/";
    private static readonly XNamespace M = "http://schemas.microsoft.com/exchange/services/2006/messages";
    private static readonly XNamespace T = "http://schemas.microsoft.com/exchange/services/2006/types";

    [Fact]
    public async Task PreparedBytesNamesUidAndHtmlPrecedeOneSendAndOriginalCorrelation()
    {
        var draft = MailWorkflowTests.Draft(); var wire = new Wire(draft.IntentId);
        using var http = new HttpClient(wire); int correlated = 0;
        await using var ews = new EwsMailboxClient(http, Options(), (intent, actor, conversation, item, _) =>
        { Assert.Equal(draft.IntentId, intent); Assert.Equal(7, actor); Assert.Equal("conversation", conversation); Assert.Equal("sent", item); correlated++; return ValueTask.CompletedTask; });
        var producer = Producer(draft); await using var owner = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
        var result = await new MailWorkflow(owner, producer, ews).SendAsync(draft, default);
        Assert.Equal(DeliveryState.Accepted, result.State); Assert.Equal("sent", result.RemoteId);
        Assert.Equal(new[] { "GetFolder", "CreateItem", "SendItem", "FindItem" }, wire.Calls.Select(x => x.Name.LocalName));
        var create = wire.Calls.Single(x => x.Name == M + "CreateItem");
        Assert.Equal("SaveOnly", (string?)create.Attribute("MessageDisposition"));
        Assert.Equal(draft.HtmlBody, create.Descendants(T + "Body").Single().Value);
        Assert.Equal("HTML", (string?)create.Descendants(T + "Body").Single().Attribute("BodyType"));
        Assert.Equal("Synthetic attachment.pdf", create.Descendants(T + "FileAttachment").Single().Element(T + "Name")!.Value);
        Assert.Equal(new byte[] { 10, 20, 30, 40 }, Convert.FromBase64String(create.Descendants(T + "Content").Single().Value));
        Assert.Equal(draft.IntentId.ToString(), create.Descendants(T + "ExtendedProperty").Single().Element(T + "Value")!.Value);
        Assert.Equal("draft", (string?)wire.Calls.Single(x => x.Name == M + "SendItem").Descendants(T + "ItemId").Single().Attribute("Id"));
        Assert.Equal(1, correlated); Assert.Equal(0, producer.Held);
    }

    [Fact]
    public async Task LostSendReplyRetainsUnknownAndReconciliationCannotCreateOrSendAgain()
    {
        var draft = MailWorkflowTests.Draft(); var wire = new Wire(draft.IntentId) { LoseSend = true };
        using var http = new HttpClient(wire); await using var ews = new EwsMailboxClient(http, Options(), (_, _, _, _, _) => ValueTask.CompletedTask);
        await using var owner = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
        var producer = Producer(draft); var flow = new MailWorkflow(owner, producer, ews);
        Assert.Equal(DeliveryState.Unknown, (await flow.SendAsync(draft, default)).State);
        Assert.Equal(DeliveryState.Unknown, (await flow.SendAsync(draft, default)).State);
        Assert.Equal(DeliveryState.Accepted, (await flow.ReconcileAsync(draft.IntentId, draft.ActorId, default)).State);
        Assert.Single(wire.Calls, x => x.Name == M + "CreateItem"); Assert.Single(wire.Calls, x => x.Name == M + "SendItem");
        Assert.Equal(0, producer.Held);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReplyAndForwardUseCapturedResponseDraftThenAttachmentsUidAndOneSend(bool forward)
    {
        var original = new MailConversation("conversation", "original", "Subject", DateTimeOffset.UtcNow);
        var response = new MailResponseContext(22, original, "source-key", forward, [new("attachment", "original.pdf", 4)],
            new("author@example.invalid", "Author"), []);
        var draft = MailWorkflowTests.Draft() with { ReplyItemId = "original", Forward = forward, ResponseContext = response };
        var wire = new Wire(draft.IntentId);
        using var http = new HttpClient(wire); int membershipChecks = 0;
        await using var ews = new EwsMailboxClient(http, Options() with { AllowResponses = true }, (_, _, _, _, _) => ValueTask.CompletedTask,
            (actor, image, selection, _) => { Assert.Equal(7, actor); Assert.Equal(22, image); Assert.Equal(original, selection); membershipChecks++; return ValueTask.FromResult(true); });
        await using var owner = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
        Assert.Equal(DeliveryState.Accepted, (await new MailWorkflow(owner, Producer(draft), ews).SendAsync(draft, default)).State);
        var create = wire.Calls.Single(x => x.Name == M + "CreateItem");
        var responseItem = create.Element(M + "Items")!.Elements().Single();
        Assert.Equal(T + (forward ? "ForwardItem" : "ReplyToItem"), responseItem.Name);
        Assert.Equal("source-key", (string?)responseItem.Element(T + "ReferenceItemId")!.Attribute("ChangeKey"));
        Assert.Equal(draft.HtmlBody, responseItem.Element(T + "NewBodyContent")!.Value);
        Assert.DoesNotContain(create.Descendants(), x => x.Name == T + "Attachments");
        Assert.Single(wire.Calls, x => x.Name == M + "CreateAttachment");
        Assert.Equal(draft.IntentId.ToString(), wire.Calls.Single(x => x.Name == M + "UpdateItem").Descendants(T + "Value").Single().Value);
        Assert.Single(wire.Calls, x => x.Name == M + "SendItem"); Assert.Equal(1, membershipChecks);
    }

    [Fact]
    public async Task ForeignFolderOrChangedResponseVersionHasNoDraftOrSend()
    {
        var selection = new MailConversation("conversation", "original", "Subject", DateTimeOffset.UtcNow);
        var draft = MailWorkflowTests.Draft() with
        {
            ReplyItemId = "original",
            ResponseContext = new(22, selection, "stale-key", false,
            [new("attachment", "original.pdf", 4)], null, [])
        };
        var wire = new Wire(draft.IntentId);
        using var http = new HttpClient(wire); await using var ews = new EwsMailboxClient(http, Options() with { AllowResponses = true },
            (_, _, _, _, _) => ValueTask.CompletedTask, (_, _, _, _) => ValueTask.FromResult(true));
        await using var owner = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
        var result = await new MailWorkflow(owner, Producer(draft), ews).SendAsync(draft, default);
        Assert.Equal(DeliveryState.NotStarted, result.State); Assert.Equal(DeliveryIssue.SourceChanged, result.Issue);
        Assert.Equal("GetItem", Assert.Single(wire.Calls).Name.LocalName);
        wire.ForeignFolder = true;
        var denied = await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await ews.ReadMessageAsync(7, selection, default));
        Assert.Equal(DeliveryIssue.Denied, denied.Issue);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CompactAttachmentResponseStreamsBytesButForeignAttachmentNeverSucceeds(bool wrongId)
    {
        var wire = new Wire(Guid.NewGuid()) { WrongAttachment = wrongId };
        using var http = new HttpClient(wire); await using var ews = new EwsMailboxClient(http, Options(), (_, _, _, _, _) => ValueTask.CompletedTask);
        using var target = new MemoryStream(); var selection = new MailConversation("conversation", "original", "Subject", DateTimeOffset.UtcNow);
        if (wrongId)
        { await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await ews.CopyAttachmentAsync(7, selection, "attachment", target, default)); Assert.Empty(target.ToArray()); }
        else
        { Assert.Equal(4, await ews.CopyAttachmentAsync(7, selection, "attachment", target, default)); Assert.Equal(new byte[] { 1, 2, 3, 4 }, target.ToArray()); }
        Assert.Equal(new[] { "GetItem", "GetAttachment" }, wire.Calls.Select(x => x.Name.LocalName));
    }

    [Fact]
    public async Task StreamingReconnectUnsubscribesFirstAndDuplicateEventsOnlyInvalidateOnce()
    {
        var wire = new Wire(Guid.NewGuid()); using var http = new HttpClient(wire);
        await using var ews = new EwsMailboxClient(http, Options(), (_, _, _, _, _) => ValueTask.CompletedTask);
        var received = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); int invalidations = 0;
        var source = new MailConversationSource(new Catalog(), ews); await using var session = new MailConversationSession(source, 7);
        session.Invalidated += () => { Interlocked.Increment(ref invalidations); received.TrySetResult(); };
        await session.ReconnectAsync(default); await received.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await session.ReconnectAsync(default); await session.DisposeAsync();
        Assert.Equal(1, invalidations);
        string[] subscriptionCalls = wire.Calls.Select(x => x.Name.LocalName).Where(x => x is "Subscribe" or "Unsubscribe").ToArray();
        Assert.Equal(new[] { "Subscribe", "Unsubscribe", "Subscribe", "Unsubscribe" }, subscriptionCalls);
    }

    [Fact]
    public async Task LostSubscriptionReplyCannotCreateASecondServerOwner()
    {
        var wire = new Wire(Guid.NewGuid()) { LoseSubscription = true }; using var http = new HttpClient(wire);
        var ews = new EwsMailboxClient(http, Options(), (_, _, _, _, _) => ValueTask.CompletedTask);
        await Assert.ThrowsAnyAsync<Exception>(async () => await ews.SubscribeAsync(7, _ => { }, default));
        Assert.Equal(DeliveryIssue.CleanupFailed, (await Assert.ThrowsAsync<DeliveryRefusalException>(async () =>
            await ews.SubscribeAsync(7, _ => { }, default))).Issue);
        Assert.Single(wire.Calls, x => x.Name == M + "Subscribe");
        Assert.Equal(DeliveryIssue.CleanupFailed, (await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await ews.DisposeAsync())).Issue);
    }

    [Fact]
    public async Task FailedUnsubscribeRetainsOwnerForExplicitCloseRetry()
    {
        var wire = new Wire(Guid.NewGuid()) { FailUnsubscribe = true }; using var http = new HttpClient(wire);
        var ews = new EwsMailboxClient(http, Options(), (_, _, _, _, _) => ValueTask.CompletedTask);
        _ = await ews.SubscribeAsync(7, _ => { }, default);
        Assert.Equal(DeliveryIssue.CleanupFailed, (await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await ews.DisposeAsync())).Issue);
        wire.FailUnsubscribe = false; await ews.DisposeAsync(); await ews.DisposeAsync();
        Assert.Single(wire.Calls, x => x.Name == M + "Subscribe");
        Assert.Equal(2, wire.Calls.Count(x => x.Name == M + "Unsubscribe"));
    }

    private static EwsMailboxOptions Options() => new(new("https://ews.example.invalid/EWS/Exchange.asmx"), 7, "sender@example.invalid", "sent-folder",
        ["inbox", "sent-folder"], ["sender@example.invalid"]);
    private static SimulatedMailPreparation Producer(MailDraft draft) => new([.. draft.Attachments.Items.Select(x => x.CapturedFacts)], [10, 20, 30, 40]);
    private sealed class Catalog : IMailConversationCatalog
    {
        public ValueTask<MailConversationCatalogPage> ReadAsync(int actorId, int imageId, string? continuation, CancellationToken token) => ValueTask.FromResult(new MailConversationCatalogPage(["conversation"], null));
        public ValueTask<bool> ContainsAsync(int actorId, int imageId, string conversationId, CancellationToken token) => ValueTask.FromResult(true);
    }
    private sealed class Wire(Guid intent) : HttpMessageHandler
    {
        internal readonly System.Collections.Concurrent.ConcurrentQueue<XElement> Calls = new();
        internal bool LoseSend, ForeignFolder, WrongAttachment, LoseSubscription, FailUnsubscribe;
        internal HttpStatusCode? FailureStatus;
        internal string? ResponseCode;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Assert.Equal("ews.example.invalid", request.RequestUri!.Host);
            var document = XDocument.Parse(await request.Content!.ReadAsStringAsync(token));
            Assert.Equal("Exchange2010_SP1", (string?)document.Root!.Element(S + "Header")!.Element(T + "RequestServerVersion")!.Attribute("Version"));
            var call = document.Root.Element(S + "Body")!.Elements().Single(); Calls.Enqueue(call);
            if (FailureStatus is { } status) return new(status) { Content = new StringContent("private external provider text") };
            if (call.Name == M + "SendItem" && LoseSend) throw new HttpRequestException("Synthetic lost acknowledgement.");
            if (call.Name == M + "Subscribe" && LoseSubscription) throw new HttpRequestException("Synthetic lost subscription reply.");
            if (call.Name == M + "Unsubscribe" && FailUnsubscribe) throw new HttpRequestException("Synthetic cleanup failure.");
            XElement? content = call.Name.LocalName switch
            {
                "GetFolder" => new XElement(M + "Folders", new XElement(T + "Folder", Id("FolderId", "sent-folder"))),
                "CreateItem" or "UpdateItem" => new XElement(M + "Items", new XElement(T + "Message", Id("ItemId", "draft", "draft-key"))),
                "CreateAttachment" => new XElement(M + "Attachments", new XElement(T + "FileAttachment", new XElement(T + "AttachmentId",
                    new XAttribute("Id", "created-attachment"), new XAttribute("RootItemId", "draft"), new XAttribute("RootItemChangeKey", "attached-key")))),
                "FindItem" => new XElement(M + "RootFolder", new XAttribute("IncludesLastItemInRange", "true"), new XElement(T + "Items",
                    new XElement(T + "Message", Id("ItemId", "sent"), Id("ConversationId", "conversation"), Id("ParentFolderId", "sent-folder"),
                        new XElement(T + "IsDraft", false), new XElement(T + "ExtendedProperty", new XElement(T + "ExtendedFieldURI",
                            new XAttribute("PropertyTag", "0x0001"), new XAttribute("PropertyType", "String")), new XElement(T + "Value", intent.ToString()))))),
                "GetItem" => new XElement(M + "Items", new XElement(T + "Message", Id("ItemId", "original", "source-key"),
                    Id("ConversationId", "conversation"), Id("ParentFolderId", ForeignFolder ? "foreign" : "inbox"), new XElement(T + "Subject", "Subject"),
                    new XElement(T + "Body", new XAttribute("BodyType", "HTML"), "<p>synthetic</p>"), new XElement(T + "Attachments",
                        new XElement(T + "FileAttachment", Id("AttachmentId", "attachment"), new XElement(T + "Name", "original.pdf"), new XElement(T + "Size", 4))))),
                "GetAttachment" => new XElement(M + "Attachments", new XElement(T + "FileAttachment", Id("AttachmentId", WrongAttachment ? "foreign" : "attachment"),
                    new XElement(T + "Name", "original.pdf"), new XElement(T + "Content", "AQIDBA=="))),
                "Subscribe" => new XElement(M + "SubscriptionId", "subscription"),
                "GetStreamingEvents" => new XElement(M + "Notifications", new XElement(T + "Notification", new XElement(T + "SubscriptionId", "subscription"),
                    Event(), Event())),
                "SendItem" or "Unsubscribe" => null,
                _ => throw new InvalidOperationException("Unexpected synthetic EWS operation.")
            };
            var reply = new XElement(S + "Envelope", new XElement(S + "Body", new XElement(M + (call.Name.LocalName + "Response"),
                new XElement(M + "ResponseMessages", new XElement(M + (call.Name.LocalName + "ResponseMessage"), new XAttribute("ResponseClass", ResponseCode is null ? "Success" : "Error"),
                    new XElement(M + "ResponseCode", ResponseCode ?? "NoError"), content)))));
            return new(HttpStatusCode.OK) { Content = new StringContent(reply.ToString(SaveOptions.DisableFormatting), Encoding.UTF8, "text/xml") };
        }
        private static XElement Id(string element, string id, string? key = null) => new(T + element, new XAttribute("Id", id), key is null ? null : new XAttribute("ChangeKey", key));
        private static XElement Event() => new(T + "CreatedEvent", new XElement(T + "Watermark", "same-event"), Id("ItemId", "original"));
    }
}
