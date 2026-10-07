using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DocView.Tests.DocumentOutput;

public sealed class LocalImageOutputViewModelTests
{
    [Fact]
    public async Task InvalidPageTextNeverUsesPreviousValidValueOrDispatches()
    {
        var port = new Port(); await using var model = Model(port);
        await model.Add.ExecuteAsync(); model.Items[0].FirstPage = "not a page";
        await model.Save.ExecuteAsync(); Assert.Equal(0, port.Executions); Assert.NotEmpty(model.Save.Error);
    }
    [Fact]
    public async Task UnknownReceiptSurvivesExplicitRecoveryWithoutReplay()
    {
        var port = new Port { Unknown = true }; await using var model = Model(port);
        await model.Add.ExecuteAsync(); await model.Save.ExecuteAsync();
        Assert.Equal(1, port.Executions); Assert.False(model.Save.CanExecute(null)); Assert.Single(model.Receipts);
        await model.Save.ExecuteAsync(); Assert.Equal(1, port.Executions);
        await model.Recover.ExecuteAsync(); Assert.Equal(1, port.Executions); Assert.Equal(2, model.Receipts.Count);
        Assert.Contains("результат не подтверждён", model.Receipts[0]); Assert.True(model.Save.CanExecute(null));
    }
    [Fact]
    public async Task ReviewAndOrderChangesNeverPublishAndCaptureIsDetached()
    {
        var port = new Port(); await using var model = Model(port);
        await model.Add.ExecuteAsync(); await model.Add.ExecuteAsync();
        var first = model.Items[0]; model.SelectedRow = model.Items[1]; await model.MoveUp.ExecuteAsync();
        Assert.Same(first, model.Items[1]);
        await model.Review.ExecuteAsync(); Assert.Equal(0, port.Executions);
        var captured = port.Selection!; string before = captured.Items[0].Name.RawRequestedName!;
        model.Items[0].Name = "later"; Assert.Equal(before, captured.Items[0].Name.RawRequestedName);
    }
    [Fact]
    public async Task FailedCloseRetainsInteractionForExplicitSecondClose()
    {
        var port = new Port { FailClose = true }; var model = Model(port);
        await Assert.ThrowsAsync<InvalidOperationException>(() => model.DisposeAsync().AsTask());
        Assert.Equal(1, port.CloseCalls); await model.DisposeAsync(); Assert.Equal(2, port.CloseCalls);
    }
    private static LocalImageDiskOutputViewModel Model(Port port) => new(port, port, NullLogger.Instance)
    { Destination = "opaque test input", ConfirmedUnsyncedLocal = true, Reason = "fixture" };
    private sealed class Registration : IEditingImportRegistration
    {
        public EditingImportSelection Selection { get; } = new(Guid.NewGuid());
        public void Dispose() { }
    }
    private sealed class Port : ILocalImageDiskOutput, ILocalImageDiskOutputInteraction
    {
        internal bool Unknown, FailClose;
        internal int Executions, CloseCalls;
        internal OutputSelection? Selection;
        private DiskOutputItemResult? last;
        public Task<LocalImageDiskOutputImport?> PickSourceAsync(CancellationToken token) => Task.FromResult<LocalImageDiskOutputImport?>(new(new Registration(), "fixture"));
        public Task<DiskOutputDestination?> PickDestinationAsync(string path, bool confirmedUnsyncedLocal, CancellationToken token) => Task.FromResult<DiskOutputDestination?>(new(Guid.NewGuid()));
        public Task<OutputSelectionItem> ImportAsync(EditingImportSelection selection, string displayName, CancellationToken token) => Task.FromResult(OutputFixtures.Paged());
        public Task<OutputPlanResult> ReviewAsync(OutputSelection selection, CancellationToken token)
        {
            Selection = selection; return Task.FromResult(OutputPlanBuilder.Build(selection, selection.Items.Select(item => item.CapturedFacts).ToImmutableArray()));
        }
        public async Task<LocalImageDiskOutputResult> ExecuteAsync(OutputSelection selection, DiskOutputDestination destination, CancellationToken token)
        {
            Executions++; var review = await ReviewAsync(selection, token);
            last = new(selection.Items[0].CapturedFacts.ItemId,
                DiskPublicationOutcome.WithoutPublication(Unknown ? DiskOutputStatus.Unknown : DiskOutputStatus.Failed,
                    Unknown ? DiskOutputIssue.PublicationUnconfirmed : DiskOutputIssue.AccessDenied), DiskOutputCleanupStatus.Released);
            return new(review, new(Guid.NewGuid(), [last]), DiskOutputIssue.None, Unknown);
        }
        public Task<LocalImageDiskOutputRecovery> RecoverCleanupAsync(CancellationToken token) => Task.FromResult(new LocalImageDiskOutputRecovery(true,
            [last! with { Publication = DiskPublicationOutcome.WithoutPublication(DiskOutputStatus.Failed, DiskOutputIssue.AccessDenied) }]));
        public ValueTask DisposeAsync()
        {
            CloseCalls++; if (FailClose) { FailClose = false; throw new InvalidOperationException("fixture"); }
            return ValueTask.CompletedTask;
        }
    }
}
