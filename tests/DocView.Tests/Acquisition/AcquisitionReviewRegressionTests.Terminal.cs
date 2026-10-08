using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;

namespace DocView.Tests.Acquisition;

public sealed partial class AcquisitionReviewRegressionTests
{
    [Fact]
    public async Task ExplicitCleanupDoesNotTurnUnknownIntoANewImportPermission()
    {
        var source = new Source { FailRelease = true }; var save = new NoRecoverySave();
        await using var delivery = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
        await using var model = new AcquisitionViewModel(source, new(source, save, delivery), 1, AcquisitionMode.NewDocument, null);
        model.Selected = [source.First]; await model.ImportAsync(); var original = model.CapturedImport;
        await model.ReconcileImportAsync(); Assert.Equal(DeliveryIssue.CleanupFailed, model.ImportReceipt!.Issue);
        source.FailRelease = false; await model.ReconcileImportAsync();
        Assert.Equal(0, source.Held); Assert.Equal(DeliveryState.Unknown, model.ImportReceipt.State);
        Assert.Equal(DeliveryIssue.Unconfirmed, model.ImportReceipt.Issue);
        Assert.Same(original, model.CapturedImport); Assert.False(model.CanBeginNewImport); Assert.False(model.CanImport); Assert.Equal(1, save.Calls);
    }

    [Fact]
    public async Task VerifiedAbortKeepsCleanupDebtUntilExplicitRecoveryThenRequiresNewIntent()
    {
        var source = new Source { FailRelease = true }; var consumer = new TerminalSave();
        await using var delivery = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
        await using var model = new AcquisitionViewModel(source, new(source, consumer, delivery), 1, AcquisitionMode.NewDocument, null);
        model.Selected = [source.First]; await model.ImportAsync(); var original = model.CapturedImport!;
        Assert.Equal(DeliveryState.Unknown, model.ImportReceipt!.State); Assert.Equal(1, source.Held);
        await model.ReconcileImportAsync();
        Assert.Equal(DeliveryState.NotStarted, model.ImportReceipt.State); Assert.Equal(DeliveryIssue.CleanupFailed, model.ImportReceipt.Issue);
        Assert.True(model.CanReconcileImport); Assert.False(model.CanBeginNewImport); Assert.False(model.CanImport);
        model.BeginNewImport(); await model.ImportAsync(); await model.ReconcileImportAsync();
        Assert.Same(original, model.CapturedImport); Assert.Equal(1, consumer.Imports); Assert.Equal(2, consumer.Queries);
        Assert.Equal(DeliveryIssue.CleanupFailed, model.ImportReceipt.Issue);
        source.FailRelease = false; consumer.CleanupDebt = false; await model.ReconcileImportAsync();
        Assert.Equal(DeliveryState.NotStarted, model.ImportReceipt.State); Assert.Equal(DeliveryIssue.Cancelled, model.ImportReceipt.Issue);
        Assert.Equal(0, source.Held); Assert.True(model.CanBeginNewImport); Assert.False(model.CanImport);
        await model.ImportAsync(); Assert.Equal(1, consumer.Imports);
        model.BeginNewImport(); await model.ImportAsync();
        Assert.NotEqual(original.IntentId, model.CapturedImport!.IntentId); Assert.Equal(2, consumer.Imports);
    }
    private sealed class TerminalSave : IAcquisitionSaveConsumer
    {
        public string RecoveryAuthority => "b13:1:1";
        internal bool CleanupDebt = true; internal int Imports, Queries;
        public ValueTask<DeliveryReceipt> ImportAsync(AcquisitionRequest request, ImmutableArray<IIncomingFileRead> sources, CancellationToken token)
        { Imports++; throw new IOException(); }
        public ValueTask<DeliveryReconciliation> ReconcileWithEvidenceAsync(AcquisitionRequest request, CancellationToken token)
        {
            Queries++;
            return ValueTask.FromResult(new DeliveryReconciliation(new(request.IntentId, DeliveryState.NotStarted,
                CleanupDebt ? DeliveryIssue.CleanupFailed : DeliveryIssue.Cancelled), new(request.IntentId, DocumentSaveAcquisitionCorrelation.Fingerprint(request), RecoveryAuthority)));
        }
    }
}
