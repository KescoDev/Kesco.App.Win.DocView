using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;

namespace DocView.Tests.Printing;

public sealed class NativePrintAdmissionTests
{
    [Theory]
    [InlineData(@"\\example.invalid\share\worker.exe")]
    [InlineData(@"\\?\C:\worker.exe")]
    [InlineData("relative.exe")]
    public async Task WorkerLaunchRejectsRemoteDeviceAndRelativePathsBeforeOperatingSystemLaunch(string executable)
    {
        var refusal = await Assert.ThrowsAsync<DeliveryRefusalException>(async () =>
            await new NativePrintProcess(executable).ExecuteAsync(new("list"), default));
        Assert.Equal(DeliveryIssue.Unavailable, refusal.Issue);
    }

    [Fact]
    public async Task MissingWorkerBeforeSubmitIsKnownNotStartedAndDoesNotRenderAnySource()
    {
        var request = PrintWorkflowTests.Request(); var prepared = new Prepared(request);
        string missing = Path.Combine(Path.GetTempPath(), "docview-missing-" + Guid.NewGuid().ToString("N") + ".exe");
        await using var adapter = new IsolatedWindowsPrintAdapter(new NativePrintProcess(missing), 7, request.Printer, true);
        var receipt = await adapter.SubmitAsync(prepared, default);
        Assert.Equal(DeliveryState.NotStarted, receipt.State);
        Assert.Equal(DeliveryIssue.Unavailable, receipt.Issue); Assert.Null(receipt.RemoteId);
        Assert.True(receipt.IsValidFor(request.IntentId)); Assert.Equal(0, prepared.Renders);
        Assert.True(await adapter.RetryCleanupAsync(default));
    }

    [Fact]
    public async Task DefaultGateAndForeignActorDoNotStartWorkerOrReadSource()
    {
        var request = PrintWorkflowTests.Request(); var prepared = new Prepared(request);
        // An invalid executable deliberately makes accidental process access observable.
        var process = new NativePrintProcess("not-a-configured-worker");
        await using var disabled = new IsolatedWindowsPrintAdapter(process, 7, request.Printer);
        Assert.Equal(DeliveryIssue.Unavailable, (await disabled.SubmitAsync(prepared, default)).Issue);
        await using var foreign = new IsolatedWindowsPrintAdapter(process, 8, request.Printer, true);
        Assert.Equal(DeliveryIssue.Denied, (await foreign.SubmitAsync(prepared, default)).Issue);
        Assert.Equal(0, prepared.Renders);
    }

    private sealed class Prepared(PrintRequest request) : IPreparedRasterPrint
    {
        internal int Renders;
        public PrintRequest Request => request;
        public DeliveryIssue PreparationIssue => DeliveryIssue.None;
        public ImmutableArray<Guid> OrderedPageIds => [.. request.Selection.Items.Single().Editing!.Pages.Select(x => x.Id)];
        public ValueTask<PrintRasterPage> RenderAsync(int index, int dpiX, int dpiY, CancellationToken token)
        { Renders++; throw new InvalidOperationException("No source render before native admission."); }
        public ValueTask ReleaseAsync(CancellationToken token) => ValueTask.CompletedTask;
    }
}
