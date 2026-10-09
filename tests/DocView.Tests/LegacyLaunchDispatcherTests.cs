using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class LegacyLaunchDispatcherTests
{
    private static LegacyLaunchRequest Request() => LegacyLaunchDecoder.Decode("<opendoc id='42'/>");
    private static Task<LegacyLaunchReceipt> Completed(LegacyLaunchCommand command, CancellationToken token) => Task.FromResult(new LegacyLaunchReceipt(Guid.Empty, LegacyLaunchOutcome.Completed, "LaunchTestCompleted"));

    [Fact]
    public async Task ReadinessDuplicateAndIdentityConflictCannotDispatchAnotherEffect()
    {
        int calls = 0; await using var dispatcher = new LegacyLaunchDispatcher((command, token) => { calls++; return Completed(command, token); }, NullLogger<LegacyLaunchDispatcher>.Instance);
        var request = Request(); Assert.Equal(LegacyLaunchOutcome.Queued, dispatcher.Submit(request).Outcome);
        Assert.Equal(0, calls); Assert.Equal(LegacyLaunchOutcome.Duplicate, dispatcher.Submit(request).Outcome);
        Assert.Equal(LegacyLaunchOutcome.Refused, dispatcher.Submit(request with { Commands = [new ExitLaunch()] }).Outcome);
        dispatcher.MarkReady(); Assert.Equal(LegacyLaunchOutcome.Completed, (await dispatcher.CompletionAsync(request.RequestId).WaitAsync(TimeSpan.FromSeconds(5))).Outcome);
        Assert.Equal(LegacyLaunchOutcome.Duplicate, dispatcher.Submit(request).Outcome); Assert.Equal(1, calls);
    }

    [Fact]
    public async Task PendingCapacityAndShutdownKeepUnexecutedCommandsExplicit()
    {
        int calls = 0; await using var dispatcher = new LegacyLaunchDispatcher((command, token) => { calls++; return Completed(command, token); }, NullLogger<LegacyLaunchDispatcher>.Instance, capacity: 1);
        var request = Request(); Assert.Equal(LegacyLaunchOutcome.Queued, dispatcher.Submit(request).Outcome);
        Assert.Equal(LegacyLaunchOutcome.Busy, dispatcher.Submit(Request()).Outcome);
        await dispatcher.DisposeAsync(); dispatcher.MarkReady();
        Assert.Equal(LegacyLaunchOutcome.ShuttingDown, (await dispatcher.CompletionAsync(request.RequestId)).Outcome);
        Assert.Equal(LegacyLaunchOutcome.ShuttingDown, dispatcher.Submit(Request()).Outcome); Assert.Equal(0, calls);
    }

    [Fact]
    public async Task ExpiredPacketsAndDelayedReadinessNeverExecuteTheirCommands()
    {
        var clock = new Clock(); int calls = 0;
        await using var dispatcher = new LegacyLaunchDispatcher((command, token) => { calls++; return Completed(command, token); }, NullLogger<LegacyLaunchDispatcher>.Instance, clock);
        Assert.Equal(LegacyLaunchOutcome.Expired, dispatcher.Submit(Request() with { IssuedAtUtc = clock.Now.AddMinutes(-3) }).Outcome);
        var queued = Request() with { IssuedAtUtc = clock.Now }; dispatcher.Submit(queued); clock.Now = clock.Now.AddMinutes(3); dispatcher.MarkReady();
        Assert.Equal(LegacyLaunchOutcome.Expired, (await dispatcher.CompletionAsync(queued.RequestId).WaitAsync(TimeSpan.FromSeconds(5))).Outcome); Assert.Equal(0, calls);
    }

    [Fact]
    public async Task UnknownConsumerAndPartiallyCompletedBatchAreNeverReplayed()
    {
        int calls = 0; await using var dispatcher = new LegacyLaunchDispatcher((command, token) => { calls++; throw new IOException("private payload"); }, NullLogger<LegacyLaunchDispatcher>.Instance);
        dispatcher.MarkReady(); var request = Request(); dispatcher.Submit(request);
        Assert.Equal(LegacyLaunchOutcome.Unknown, (await dispatcher.CompletionAsync(request.RequestId).WaitAsync(TimeSpan.FromSeconds(5))).Outcome);
        Assert.Equal(LegacyLaunchOutcome.Duplicate, dispatcher.Submit(request).Outcome); Assert.Equal(1, calls);
        int partial = 0; await using var batch = new LegacyLaunchDispatcher((command, token) => Task.FromResult(new LegacyLaunchReceipt(Guid.Empty,
            ++partial == 2 ? LegacyLaunchOutcome.Refused : LegacyLaunchOutcome.Completed, "LaunchTestResult")), NullLogger<LegacyLaunchDispatcher>.Instance);
        batch.MarkReady(); var composed = Request() with { Commands = [new ActivateLaunch(), new ExitLaunch(), new ActivateLaunch()] }; batch.Submit(composed);
        Assert.Equal(LegacyLaunchOutcome.Refused, (await batch.CompletionAsync(composed.RequestId).WaitAsync(TimeSpan.FromSeconds(5))).Outcome);
        Assert.Equal(LegacyLaunchOutcome.Duplicate, batch.Submit(composed).Outcome); Assert.Equal(2, partial);
    }

    [Fact]
    public async Task ShutdownCancelsAndJoinsActualConsumerBeforeReportingTheQueueDrained()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); bool drained = false;
        await using var dispatcher = new LegacyLaunchDispatcher(async (command, token) =>
        { entered.TrySetResult(); try { await Task.Delay(Timeout.Infinite, token); } finally { drained = true; } return new(Guid.Empty, LegacyLaunchOutcome.Completed, "LaunchTestCompleted"); }, NullLogger<LegacyLaunchDispatcher>.Instance);
        dispatcher.MarkReady(); var request = Request(); dispatcher.Submit(request); await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await dispatcher.DisposeAsync(); Assert.True(drained);
        Assert.Equal(LegacyLaunchOutcome.ShuttingDown, (await dispatcher.CompletionAsync(request.RequestId)).Outcome);
    }

    [Fact]
    public async Task ImageIdentityPrecedenceResolvesAndAuthorizesActualDocumentWithoutInventedWorkMembership()
    {
        var image = new ImageReader(); DocumentReadContext? observed = null;
        var service = new LegacyLaunchTargetService(image, (context, id, token) => { observed = context; return Task.FromResult<DocumentDetails?>(DocumentViewerContentTests.Details(id)); });
        var resolved = await service.ResolveAsync(new(42, 121, 3), default);
        Assert.Equal(43, resolved.DocumentId); Assert.Equal(new DocumentNodeContext(43), observed); Assert.Equal(121, image.Captured);
        var denied = new LegacyLaunchTargetService(image, (_, _, _) => Task.FromResult<DocumentDetails?>(null));
        await Assert.ThrowsAsync<LegacyLaunchException>(() => denied.ResolveAsync(new(42, 121), default));
    }

    [Fact]
    public async Task DefaultExplicitPageBoundsDirtyCancellationAndRevocationRemainRealPreviewGuards()
    {
        var fixture = new DocumentViewerContentTests.Fixture(); await using var preview = new PreviewViewModel(fixture.Catalog);
        await preview.SelectContextAsync(DocumentViewerContentTests.Scope, DocumentViewerContentTests.Details());
        await LegacyPreviewLaunchSelection.ApplyAsync(preview, 11, 3, default); Assert.Equal(11, preview.SelectedImage!.ImageId); Assert.Equal(2, preview.PageIndex);
        await LegacyPreviewLaunchSelection.ApplyAsync(preview, -2, 2, default); Assert.Equal(10, preview.SelectedImage!.ImageId); Assert.Equal(1, preview.PageIndex);
        var frame = preview.Frame; await Assert.ThrowsAsync<LegacyLaunchException>(() => LegacyPreviewLaunchSelection.ApplyAsync(preview, 11, 4, default));
        Assert.Same(frame, preview.Frame); Assert.Equal(10, preview.SelectedImage!.ImageId);
        preview.ConfigureTransitionGuard(new DenyTransition());
        await Assert.ThrowsAsync<LegacyLaunchException>(() => LegacyPreviewLaunchSelection.ApplyAsync(preview, 11, 1, default)); Assert.Same(frame, preview.Frame);
        fixture.Authorized = false;
        await Assert.ThrowsAsync<LegacyLaunchException>(() => LegacyPreviewLaunchSelection.ApplyAsync(preview, 10, 1, default)); Assert.Null(preview.Frame);
    }

    private sealed class Clock : TimeProvider { internal DateTimeOffset Now = DateTimeOffset.UtcNow; public override DateTimeOffset GetUtcNow() => Now; }
    private sealed class ImageReader : ILegacyLaunchTargetReader
    { internal int Captured; public Task<int?> ReadImageDocumentIdAsync(int imageId, CancellationToken token) { Captured = imageId; return Task.FromResult<int?>(43); } }
    private sealed class DenyTransition : IContentTransitionGuard { public Task<bool> CanLeaveAsync(ContentVariantTransition request, CancellationToken token) => Task.FromResult(false); }
}
