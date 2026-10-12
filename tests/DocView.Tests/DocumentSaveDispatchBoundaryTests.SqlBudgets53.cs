using DocView.Application;
using DocView.Domain;

namespace DocView.Tests;

public sealed partial class DocumentSaveDispatchBoundaryTests
{
    [Fact]
    public async Task SqlBudgets53QueueConsumerSuspendsSubmittingOwnersBudgetAndRestoresIt()
    {
        var clock = new SqlBudget53Tests.ManualClock();
        var ports = new Ports();
        // Consumer starts before the submitting owner scope exists: ordinary AsyncLocal flow cannot suffice.
        await using var coordinator = ports.Coordinator();
        using var owner = new DatabaseAwareDeadline(TimeSpan.FromSeconds(10), clock);
        ports.BeforeJournalRead = token => SqlBudget53Tests.Sql(clock, token, owner.Token);
        var result = await coordinator.RecoverAsync(Guid.NewGuid(), owner.Token).WaitAsync(TimeSpan.FromSeconds(2));
        Assert.NotEqual(DocumentSaveIssue.Cancelled, result.Issue);
        Assert.NotEqual(DocumentSaveIssue.TimedOut, result.Issue);
        Assert.Equal(TimeSpan.FromSeconds(35), clock.Elapsed);
        Assert.False(owner.IsCancellationRequested);
        clock.Advance(TimeSpan.FromSeconds(11));
        Assert.True(owner.IsCancellationRequested);
        Assert.Equal(0, ports.Dispatches);
    }
}
