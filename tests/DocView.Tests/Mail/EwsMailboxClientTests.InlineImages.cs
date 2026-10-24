using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Simulation;

namespace DocView.Tests.Mail;

public sealed partial class EwsMailboxClientTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HtmlCidReferencesHaveExactInlineEwsResourcesForNewAndResponseDrafts(bool response)
    {
        var draft = MailWorkflowTests.Draft() with
        {
            Attachments = new(OutputTransport.Email, "", []),
            ConfirmedWithoutAttachments = true,
            HtmlBody = "<p>edited character X<img src='cid:authored.png'></p>",
            InlineResources = [new("authored.png", "image/png", [1, 2, 3, 4])]
        };
        if (response)
            draft = draft with
            {
                ReplyItemId = "original",
                Forward = true,
                ResponseContext = new(22, new("conversation", "original", "Subject", DateTimeOffset.UtcNow), "source-key", true,
                    [new("attachment", "original.pdf", 4)], new("author@example.invalid", "Author"), [])
            };
        var wire = new Wire(draft.IntentId); using var http = new HttpClient(wire);
        await using var client = new EwsMailboxClient(http, Options() with { AllowResponses = true }, (_, _, _, _, _) => ValueTask.CompletedTask,
            (_, _, _, _) => ValueTask.FromResult(true));
        await using var delivery = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
        var flow = new MailWorkflow(delivery, new BodyOnlyPreparation(), client);
        var receipt = await flow.SendAsync(draft, default);
        Assert.Equal(DeliveryState.Accepted, receipt.State);
        var create = wire.Calls.Single(x => x.Name.LocalName == "CreateItem");
        Assert.Equal(draft.HtmlBody, create.Descendants(T + (response ? "NewBodyContent" : "Body")).Single().Value);
        var inline = wire.Calls.SelectMany(x => x.Descendants(T + "FileAttachment")).Single();
        Assert.Equal("true", inline.Element(T + "IsInline")!.Value);
        Assert.Equal("authored.png", inline.Element(T + "ContentId")!.Value);
        Assert.Equal("image/png", inline.Element(T + "ContentType")!.Value);
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, Convert.FromBase64String(inline.Element(T + "Content")!.Value));
        await flow.SendAsync(draft, default);
        Assert.Single(wire.Calls, x => x.Name.LocalName == "SendItem");
    }

    [Fact]
    public async Task MissingCidResourceIsRefusedBeforeEwsAndDeletedResourceDoesNotBlockNewBody()
    {
        var draft = MailWorkflowTests.Draft() with { HtmlBody = "<img src='cid:missing'>" };
        var wire = new Wire(draft.IntentId); using var http = new HttpClient(wire);
        await using var client = new EwsMailboxClient(http, Options(), (_, _, _, _, _) => ValueTask.CompletedTask);
        await using var delivery = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
        var flow = new MailWorkflow(delivery, Producer(draft), client);
        Assert.False(draft.IsValid());
        var receipt = await flow.SendAsync(draft, default);
        Assert.Equal(DeliveryState.NotStarted, receipt.State); Assert.Empty(wire.Calls);
        var retained = MailInlineResource.Capture("<p>image deleted</p>", [new("missing", "image/png", [1])]);
        Assert.Empty(retained);
        Assert.True((draft with { HtmlBody = "<p>image deleted</p>", InlineResources = retained }).IsValid());
    }
}
