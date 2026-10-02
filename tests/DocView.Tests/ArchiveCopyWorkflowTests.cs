using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Event-driven copy completion: pre-request subscription, authoritative reread, finite waits and no uncertain retry.</summary>
public sealed class ArchiveCopyWorkflowTests
{
    [Fact]
    public async Task EarlyCompletionHintIsRetainedAndRequiresDestinationReread()
    {
        var fixture=new DocumentViewerContentTests.Fixture();using var events=new ArchiveCopyEvents();var requester=new Requester(()=>events.Publish(1));
        var locations=new Locations();var useCase=new ArchiveCopyWorkflow(fixture.Store,locations,requester,events,NullLogger<ArchiveCopyWorkflow>.Instance,TimeSpan.FromSeconds(1));
        Assert.Equal(ArchiveCopyWaitOutcome.Available,await useCase.RequestAsync(DocumentViewerContentTests.Scope,DocumentViewerContentTests.Image(),2,default));
        Assert.Equal(1,requester.Calls);Assert.Equal(2,locations.Calls);
    }
    [Fact]
    public async Task NoCompletionHasFiniteDeadlineAndNeverResubmits()
    {
        var fixture=new DocumentViewerContentTests.Fixture();using var events=new ArchiveCopyEvents();var requester=new Requester();var locations=new Locations(alwaysAbsent:true);
        var useCase=new ArchiveCopyWorkflow(fixture.Store,locations,requester,events,NullLogger<ArchiveCopyWorkflow>.Instance,TimeSpan.FromMilliseconds(30));
        Assert.Equal(ArchiveCopyWaitOutcome.TimedOut,await useCase.RequestAsync(DocumentViewerContentTests.Scope,DocumentViewerContentTests.Image(),2,default));
        Assert.Equal(1,requester.Calls);Assert.Equal(1,locations.Calls);
    }
    [Fact]
    public async Task RevokedSourceCannotIssueRequestAndStaleRevisionCannotCopy()
    {
        var fixture=new DocumentViewerContentTests.Fixture();using var events=new ArchiveCopyEvents();var requester=new Requester();
        var useCase=new ArchiveCopyWorkflow(fixture.Store,new Locations(),requester,events,NullLogger<ArchiveCopyWorkflow>.Instance);
        fixture.Authorized=false;await Assert.ThrowsAsync<DocumentContentException>(()=>useCase.RequestAsync(DocumentViewerContentTests.Scope,DocumentViewerContentTests.Image(),2,default));
        fixture.Authorized=true;await Assert.ThrowsAsync<DocumentContentException>(()=>useCase.RequestAsync(DocumentViewerContentTests.Scope,DocumentViewerContentTests.Image() with{Bytes=1001},2,default));
        Assert.Equal(0,requester.Calls);
    }
    [Theory]
    [InlineData(ArchiveCopyOutcome.Unsupported,ArchiveCopyWaitOutcome.Unsupported)]
    [InlineData(ArchiveCopyOutcome.Denied,ArchiveCopyWaitOutcome.Denied)]
    public async Task CapabilityAndDenialRemainExplicitWithoutCompletionWait(ArchiveCopyOutcome response,ArchiveCopyWaitOutcome expected)
    {
        var fixture=new DocumentViewerContentTests.Fixture();using var events=new ArchiveCopyEvents();var requester=new Requester{Outcome=response};var locations=new Locations();
        var useCase=new ArchiveCopyWorkflow(fixture.Store,locations,requester,events,NullLogger<ArchiveCopyWorkflow>.Instance);
        Assert.Equal(expected,await useCase.RequestAsync(DocumentViewerContentTests.Scope,DocumentViewerContentTests.Image(),2,default));Assert.Equal(0,locations.Calls);
    }
    [Fact]
    public async Task CancellationDrainsWaitAndUncertainFailureIsNotRetried()
    {
        var fixture=new DocumentViewerContentTests.Fixture();using var events=new ArchiveCopyEvents();using var cancellation=new CancellationTokenSource();
        var requester=new Requester(()=>cancellation.Cancel());var useCase=new ArchiveCopyWorkflow(fixture.Store,new Locations(),requester,events,NullLogger<ArchiveCopyWorkflow>.Instance);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>useCase.RequestAsync(DocumentViewerContentTests.Scope,DocumentViewerContentTests.Image(),2,cancellation.Token));Assert.Equal(1,requester.Calls);
        requester.Action=()=>throw new IOException("uncertain response");await Assert.ThrowsAsync<IOException>(()=>useCase.RequestAsync(DocumentViewerContentTests.Scope,DocumentViewerContentTests.Image(),2,default));Assert.Equal(2,requester.Calls);
    }
    private sealed class Requester(Action? action=null):IArchiveCopyRequester
    {
        internal Action? Action=action;internal int Calls;internal ArchiveCopyOutcome Outcome=ArchiveCopyOutcome.Queued;
        public Task<ArchiveCopyOutcome> RequestAsync(DocumentReadContext context,int documentId,int imageId,int destination,CancellationToken token)
        {Calls++;Action?.Invoke();return Task.FromResult(Outcome);}
    }
    private sealed class Locations(bool alwaysAbsent=false):IArchiveLocationProvider
    {
        internal int Calls;
        public Task<IReadOnlyList<ArchiveImageLocation>?> ReadAsync(DocumentReadContext context,int documentId,int imageId,CancellationToken token)
        {Calls++;return Task.FromResult<IReadOnlyList<ArchiveImageLocation>?>(Calls>1&&!alwaysAbsent?[new(2,"Destination","C:\\fixture",true)]:[]);}
    }
}
