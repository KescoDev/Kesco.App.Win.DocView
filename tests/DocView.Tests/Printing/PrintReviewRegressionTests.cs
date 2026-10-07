using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;

namespace DocView.Tests.Printing;

public sealed class PrintReviewRegressionTests
{
    [Theory]
    [InlineData("copies")]
    [InlineData("printer")]
    [InlineData("rights")]
    [InlineData("preparation")]
    public async Task NotStartedCanBeCorrectedInSameViewAndSubmitsExactlyOnce(string refusal)
    {
        var valid = PrintWorkflowTests.Request(); var producer = new SimulatedPrintPreparation([.. valid.Selection.Items.Select(x => x.CapturedFacts)]);
        var endpoint = new SimulatedDeliveryEndpoint(); await using var delivery = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
        await using var model = new PrintViewModel(new(delivery, producer, new SimulatedPrintAdapter(endpoint)), valid);
        if (refusal == "copies") model.Copies = 0;
        if (refusal == "printer") model.Printer = " ";
        if (refusal == "rights") producer.CurrentFacts = x => x with { Rights = new(true, true, false) };
        if (refusal == "preparation") model.Draft = valid with { Form = new(1, "ru", "v1") };
        await model.SubmitAsync(); Assert.Equal(DeliveryState.NotStarted, model.Receipt!.State);
        var refusedId = model.Receipt.IntentId; Assert.True(model.CanSubmit); Assert.Equal(0, endpoint.Effects); Assert.Equal(0, producer.Held);
        model.Draft = valid; producer.CurrentFacts = null; await model.SubmitAsync();
        Assert.Equal(DeliveryState.Accepted, model.Receipt.State); Assert.NotEqual(refusedId, model.Receipt.IntentId);
        Assert.Equal(1, endpoint.Effects); Assert.Equal(0, producer.Held); Assert.False(model.CanSubmit);
        await model.SubmitAsync(); Assert.Equal(1, endpoint.Effects);
    }

    [Fact]
    public async Task UnknownIgnoresDraftChangesAndReprintUntilReconciledAcceptedRequiresExplicitReprint()
    {
        var valid = PrintWorkflowTests.Request(); var producer = new SimulatedPrintPreparation([.. valid.Selection.Items.Select(x => x.CapturedFacts)]);
        var endpoint = new SimulatedDeliveryEndpoint { Behavior = SimulatedDeliveryBehavior.AcceptThenLoseReply };
        await using var delivery = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
        await using var model = new PrintViewModel(new(delivery, producer, new SimulatedPrintAdapter(endpoint)), valid);
        await model.SubmitAsync(); var original = model.Receipt!.IntentId; Assert.Equal(DeliveryState.Unknown, model.Receipt.State);
        model.Copies = 3; model.Printer = "OTHER-SIMULATOR"; model.BeginReprint(); await model.SubmitAsync();
        Assert.Equal(original, model.Receipt.IntentId); Assert.Equal(1, endpoint.Effects); Assert.False(model.CanReprint);
        await model.ReconcileAsync(); Assert.Equal(original, model.Receipt.IntentId); Assert.Equal(DeliveryState.Accepted, model.Receipt.State);
        await model.SubmitAsync(); Assert.Equal(1, endpoint.Effects); Assert.True(model.CanReprint);
        model.BeginReprint(); await model.SubmitAsync(); Assert.Equal(2, endpoint.Effects); Assert.NotEqual(original, model.Receipt.IntentId); Assert.Equal(0, producer.Held);
    }

    [Fact]
    public async Task FinalDeniedWithFailedReleaseKeepsPrintCaptureBlockedUntilOwnerCleanup()
    {
        var request = PrintWorkflowTests.Request(); var producer = new RetainedPreparation(request);
        var endpoint = new SimulatedDeliveryEndpoint(); await using var delivery = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
        await using var model = new PrintViewModel(new(delivery, producer, new SimulatedPrintAdapter(endpoint)), request);
        await model.SubmitAsync(); Assert.Equal(DeliveryState.NotStarted, model.Receipt!.State); Assert.Equal(DeliveryIssue.CleanupFailed, model.Receipt.Issue);
        Assert.Equal(2, producer.Reviews);
        Assert.False(model.CanSubmit); await model.SubmitAsync(); model.BeginReprint(); Assert.Equal(0, endpoint.Effects); Assert.True(producer.Held);
        producer.FailRelease = false; Assert.True(await delivery.RetryCleanupAsync()); Assert.False(producer.Held);
    }

    private sealed class RetainedPreparation(PrintRequest request) : IPrintPreparation, IPreparedPrint
    {
        internal bool FailRelease = true, Held; internal int Reviews;
        public PrintRequest Request { get; private set; } = request;
        public ValueTask<OutputFactsReadResult> ReadFactsAsync(PrintRequest capture, CancellationToken token)
        {
            Reviews++;
            return ValueTask.FromResult(OutputFactsReadResult.Completed([.. Request.Selection.Items.Select(x => Reviews == 1 ? x.CapturedFacts : x.CapturedFacts with { Rights = new(true, true, false) })]));
        }
        public ValueTask<IPreparedPrint> PrepareAsync(PrintRequest capture, CancellationToken token)
        { Request = capture; Held = true; return ValueTask.FromResult<IPreparedPrint>(this); }
        public ValueTask<DocView.Imaging.Contracts.PageFrame> PreviewAsync(PrintRequest capture, Guid pageId, CancellationToken token) => throw new NotSupportedException();
        public ValueTask ReleaseAsync(CancellationToken token)
        { if (FailRelease) throw new IOException("Synthetic release refusal."); Held = false; return ValueTask.CompletedTask; }
    }
}
