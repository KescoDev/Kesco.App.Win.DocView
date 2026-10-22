using System.Collections.Immutable;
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
    public async Task ConfirmedBodyOnlyUsesOriginalDeliveryBarrierAndExactEwsPayload(bool forward)
    {
        var draft = MailWorkflowTests.Draft() with { Attachments = new(OutputTransport.Email, "", []), ConfirmedWithoutAttachments = true };
        if (forward)
        {
            var original = new MailConversation("conversation", "original", "Subject", DateTimeOffset.UtcNow);
            draft = draft with { ReplyItemId = "original", Forward = true,
                ResponseContext = new(22, original, "source-key", true, [new("attachment", "original.pdf", 4)], new("author@example.invalid", "Author"), []) };
        }
        var wire = new Wire(draft.IntentId); using var http = new HttpClient(wire); int correlations = 0;
        await using var client = new EwsMailboxClient(http, Options() with { AllowResponses = true }, (_, _, _, _, _) =>
        { correlations++; return ValueTask.CompletedTask; }, (_, _, _, _) => ValueTask.FromResult(true));
        await using var owner = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
        var producer = new BodyOnlyPreparation(); var flow = new MailWorkflow(owner, producer, client);
        var receipt = await flow.SendAsync(draft, default);
        Assert.Equal(DeliveryState.Accepted, receipt.State);
        Assert.Single(wire.Calls, x => x.Name.LocalName == "CreateItem"); Assert.Single(wire.Calls, x => x.Name.LocalName == "SendItem");
        Assert.DoesNotContain(wire.Calls, x => x.Name.LocalName == "CreateAttachment");
        var create = wire.Calls.Single(x => x.Name.LocalName == "CreateItem");
        Assert.DoesNotContain(create.Descendants(), x => x.Name == T + "Attachments");
        Assert.Equal(draft.HtmlBody, create.Descendants(T + (forward ? "NewBodyContent" : "Body")).Single().Value);
        Assert.Equal(1, correlations); Assert.True(producer.FactsReads >= 2);
        await flow.SendAsync(draft, default); Assert.Single(wire.Calls, x => x.Name.LocalName == "SendItem");
    }

    [Fact]
    public async Task EmptyPayloadWithoutConfirmationOrSelectedImageSubstitutionNeverTouchesEws()
    {
        var baseDraft = MailWorkflowTests.Draft(); var wire = new Wire(baseDraft.IntentId);
        using var http = new HttpClient(wire); await using var client = new EwsMailboxClient(http, Options(), (_, _, _, _, _) => ValueTask.CompletedTask);
        var empty = baseDraft with { Attachments = new(OutputTransport.Email, "", []) };
        var fakeEmptyPlan = OutputPlanBuilder.BuildConfirmedBodyOnlyEmail(empty.Attachments).Plan!;
        var noConfirm = await client.SendAsync(new EmptyPrepared(new(empty, fakeEmptyPlan)), default);
        Assert.Equal(DeliveryState.NotStarted, noConfirm.State); Assert.Empty(wire.Calls);
        var substituted = baseDraft with { ConfirmedWithoutAttachments = true };
        var invalid = await client.SendAsync(new EmptyPrepared(new(substituted, fakeEmptyPlan)), default);
        Assert.Equal(DeliveryState.NotStarted, invalid.State); Assert.Empty(wire.Calls);
        Assert.Null(OutputPlanBuilder.BuildConfirmedBodyOnlyEmail(new(OutputTransport.Download, "reason", [])).Plan);
    }
    private sealed class BodyOnlyPreparation : IMailPreparation
    {
        internal int FactsReads;
        public ValueTask<OutputFactsReadResult> ReadFactsAsync(MailDraft draft, CancellationToken token)
        { FactsReads++; return ValueTask.FromResult(OutputFactsReadResult.Completed([])); }
        public ValueTask<IPreparedMail> PrepareAsync(MailPreparationRequest request, CancellationToken token) => ValueTask.FromResult<IPreparedMail>(new EmptyPrepared(request));
    }
    private sealed class EmptyPrepared(MailPreparationRequest request) : IPreparedMail
    {
        public MailPreparationRequest Preparation => request;
        public DeliveryIssue PreparationIssue => DeliveryIssue.None;
        public ImmutableArray<MailAttachmentRead> Attachments => [];
        public ValueTask ReleaseAsync(CancellationToken token) => ValueTask.CompletedTask;
    }
}
