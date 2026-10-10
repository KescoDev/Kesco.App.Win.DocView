using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed partial class DocumentSaveDispatchBoundaryTests
{
    [Fact]
    public async Task ActualSaveQueueMeasuresPortsAndRetainsLostDispatchResponseWithoutRetry()
    {
        var ports = new Ports(); var observer = new SaveObservations(); var request = Request();
        await using var saves = new DocumentSaveCoordinator(ports, ports, ports, ports, ports, ports, ports,
            NullLogger<DocumentSaveCoordinator>.Instance, management: observer);
        var result = await saves.SubmitAsync(request, default);
        Assert.Equal(1, ports.Preparations); Assert.Equal(1, ports.Dispatches);
        Assert.Equal(request.OperationId, result.OperationId);
        Assert.Equal(DocumentSaveOutcome.OutcomeUnknown, result.Outcome);
        foreach (string stage in new[] { "Preparation", "FileStaging", "ServerDispatch" })
        {
            var events = observer.Values.Where(x => x.Stage == stage).ToArray();
            Assert.Equal(2, events.Length); Assert.Equal(OperationOutcome.Active, events[0].Outcome);
            Assert.Equal(stage == "ServerDispatch" ? OperationOutcome.Error : OperationOutcome.Success, events[1].Outcome);
            Assert.Equal(events[0].OperationId, events[1].OperationId);
            Assert.All(events, x => Assert.Equal(request.OperationId, x.ParentId));
        }
        Assert.Contains(observer.Values, x => x.Stage == "QueueWait" && x.ParentId == request.OperationId && x.Elapsed >= TimeSpan.Zero);
    }
    private sealed class SaveObservations : IManagementDiagnostics
    {
        internal readonly List<OperationObservation> Values = [];
        public void PublishOperation(OperationObservation value) => Values.Add(value);
        public void PublishSql(SqlCommandObservation value) { }
        public void UiHeartbeat() { }
        public void SetWorkload(int workers, int queuedWork) { }
    }
}
