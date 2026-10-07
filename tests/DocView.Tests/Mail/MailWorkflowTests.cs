using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Simulation;
using DocView.Tests.DocumentOutput;

namespace DocView.Tests.Mail;

public sealed class MailWorkflowTests
{
    [Theory]
    [InlineData("recipient")]
    [InlineData("subject")]
    [InlineData("attachments")]
    [InlineData("sender")]
    public async Task InvalidComposeHasNoPreparationOrSend(string invalid)
    {
        var draft = Draft(); var endpoint = new SimulatedDeliveryEndpoint(); var producer = Producer(draft);
        draft = invalid switch
        {
            "recipient" => draft with { Recipients = [] }, "subject" => draft with { Subject = " " },
            "attachments" => draft with { Attachments = draft.Attachments with { Items = [] } },
            _ => draft with { Sender = new("bad\r\naddress", "") }
        };
        await using var owner = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
        var result = await new MailWorkflow(owner, producer, new SimulatedMailTransport(endpoint)).SendAsync(draft, default);
        Assert.Equal(DeliveryIssue.Invalid, result.Issue); Assert.Equal(0, endpoint.Effects); Assert.Equal(0, producer.Held);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DownloadDoesNotGrantMailAndFinalMailRevocationPreventsAnyLetter(bool revokedAfterPrepare)
    {
        var draft = Draft(); var producer = Producer(draft); int reads = 0;
        producer.CurrentFacts = facts => ++reads == 1 && revokedAfterPrepare ? facts : facts with { Rights = new(true, false, true) };
        var endpoint = new SimulatedDeliveryEndpoint(); await using var owner = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
        var result = await new MailWorkflow(owner, producer, new SimulatedMailTransport(endpoint)).SendAsync(draft, default);
        Assert.Equal(DeliveryIssue.Denied, result.Issue); Assert.Equal(DeliveryState.NotStarted, result.State);
        Assert.Equal(0, endpoint.Effects); Assert.Equal(0, producer.Held);
    }

    [Fact]
    public async Task LostReplyReconciliationDoesNotResendAndAllAttachmentHoldsAreReleased()
    {
        var draft = Draft(); var producer = Producer(draft); var endpoint = new SimulatedDeliveryEndpoint { Behavior = SimulatedDeliveryBehavior.AcceptThenLoseReply };
        await using var owner = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore()); var flow = new MailWorkflow(owner, producer, new SimulatedMailTransport(endpoint));
        Assert.Equal(DeliveryState.Unknown, (await flow.SendAsync(draft, default)).State);
        Assert.Equal(DeliveryState.Unknown, (await flow.SendAsync(draft, default)).State);
        Assert.Equal(DeliveryState.Accepted, (await flow.ReconcileAsync(draft.IntentId, draft.ActorId, default)).State);
        Assert.Equal(1, endpoint.Effects); Assert.Equal(0, producer.Held);
        Assert.DoesNotContain(draft.HtmlBody, draft.ToString()); Assert.DoesNotContain(draft.Sender.Address, draft.ToString());
    }

    [Fact]
    public async Task LazyHistoryReconnectOwnsOneSubscriptionAndDuplicateEventsOnlyInvalidateOnce()
    {
        var source = new SimulatedMailConversations(); await using var session = new MailConversationSession(source, 7);
        Assert.Equal(0, source.Reads); int invalidations = 0; session.Invalidated += () => invalidations++;
        await session.ReconnectAsync(default); await session.ReconnectAsync(default); Assert.Equal(1, source.Subscriptions);
        var value = new MailConversationEvent("one", "conversation"); source.Emit(value); source.Emit(value); Assert.Equal(1, invalidations);
        var page = await session.ReadAsync(22, null, default); Assert.Single(page.Items); Assert.Equal(1, source.Reads);
        Assert.Equal(0, source.MessageReads);
        var message = await session.ReadMessageAsync(22, page.Items[0], default); Assert.Single(message.Attachments); Assert.Equal(1, source.MessageReads);
        var denied = await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await session.ReadMessageAsync(22, page.Items[0] with { ItemId = "OTHER-ITEM" }, default));
        Assert.Equal(DeliveryIssue.Denied, denied.Issue); Assert.Equal(1, source.MessageReads);
        await session.DisposeAsync(); Assert.Equal(0, source.Subscriptions); source.Emit(new("two", "conversation")); Assert.Equal(1, invalidations);
    }

    internal static MailDraft Draft()
    {
        var item = OutputFixtures.Local("Synthetic attachment", "pdf");
        return new(Guid.NewGuid(), 7, new("sender@example.invalid", "Sender"), [new("recipient@example.invalid", "Recipient", 11)],
            "Synthetic subject", "<p>PRIVATE SYNTHETIC BODY</p>", new(OutputTransport.Email, "", [item]));
    }
    private static SimulatedMailPreparation Producer(MailDraft draft) => new([.. draft.Attachments.Items.Select(x => x.CapturedFacts)], [1, 2, 3]);
}
