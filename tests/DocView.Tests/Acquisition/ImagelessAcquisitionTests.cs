using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;

namespace DocView.Tests.Acquisition;

public sealed partial class AcquisitionReviewRegressionTests
{
    [Fact]
    public async Task ImagelessDocumentKeepsCapturedTargetAndUnknownFenceWithoutInventingImageIdentity()
    {
        var source = new Source(); var save = new Save { LoseReply = true };
        await using var delivery = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
        var target = new AcquisitionTarget(11, null, Guid.NewGuid(), false);
        await using var model = new AcquisitionViewModel(source, new(source, save, delivery), 7, AcquisitionMode.AddToCurrent, target);
        model.Selected = [source.First]; await model.ImportAsync();
        var capture = model.CapturedImport!;
        Assert.Equal(target, capture.Target); Assert.Null(capture.Target!.ImageId);
        string fingerprint = DocumentSaveAcquisitionCorrelation.Fingerprint(capture);
        Assert.Equal(DeliveryState.Unknown, model.ImportReceipt!.State);
        await model.RefreshAsync(); model.Selected = [source.Second]; await model.ImportAsync();
        Assert.Same(capture, model.CapturedImport); Assert.Equal(1, save.Calls); Assert.Equal(0, source.Held);
        await model.ReconcileImportAsync();
        Assert.Same(capture, save.Queried); Assert.Equal(1, save.Effects);
        Assert.Equal(fingerprint, DocumentSaveAcquisitionCorrelation.Fingerprint(capture));
        Assert.Equal(DeliveryState.Accepted, model.ImportReceipt.State);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(-1, false)]
    [InlineData(null, true)]
    public async Task InvalidOrSignedTargetsRefuseBeforeAcquiringAnySource(int? image, bool signed)
    {
        var source = new Source(); var save = new Save();
        await using var delivery = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
        var request = new AcquisitionRequest(Guid.NewGuid(), 7, AcquisitionMode.AddToCurrent,
            new(11, image, Guid.NewGuid(), signed), [source.First]);
        var receipt = await new AcquisitionWorkflow(source, save, delivery).ImportAsync(request, CancellationToken.None);
        Assert.Equal(DeliveryState.NotStarted, receipt.State); Assert.Equal(DeliveryIssue.Invalid, receipt.Issue);
        Assert.Equal(0, save.Calls); Assert.Equal(0, source.Held); Assert.Equal(0, source.Releases);
        Assert.Throws<ArgumentException>(() => DocumentSaveAcquisitionCorrelation.Fingerprint(request));
    }
}
