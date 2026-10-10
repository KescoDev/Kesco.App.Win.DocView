using DocView.Domain;

namespace DocView.Tests;

public sealed partial class DocumentSaveDispatchBoundaryTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Logic09RecoveryPreservesKnownAbortIssueAcrossRestartAndCleanup(bool failCleanup)
    {
        var ports = new Ports { RejectSecondAdmission = true, FailRelease = failCleanup };
        var request = Request();
        await using (var original = ports.Coordinator())
        {
            var refused = await original.SubmitAsync(request, default);
            Assert.Equal(DocumentSaveIssue.Denied, refused.Issue);
            Assert.Equal(DocumentSavePhase.Aborted, refused.Phase); Assert.Equal(0, ports.Dispatches);
        }
        ports.FailRelease = false;
        await using var restarted = ports.Coordinator();
        var recovered = await restarted.RecoverAsync(request.OperationId, default);
        Assert.Equal(DocumentSaveIssue.Denied, recovered.Issue);
        Assert.Equal(DocumentSaveOutcome.NotStarted, recovered.Outcome);
        Assert.False(recovered.CleanupRequired);
        Assert.Equal(1, ports.Preparations); Assert.Equal(0, ports.Dispatches); Assert.Equal(0, ports.Finalizations);
    }
}
