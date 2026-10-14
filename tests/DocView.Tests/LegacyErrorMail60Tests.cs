using DocView.Infrastructure;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class LegacyErrorMail60Tests
{
    private static SafeLogState State(int severity = 16) => SafeLogState.Create(new Dictionary<string,object?>
        { ["{OriginalFormat}"] = "Failure", ["Severity"] = severity }, new LoggerExternalScopeProvider(), null);

    [Fact]
    public void EligibilityPreservesBusinessSqlAndExplicitSuppression()
    {
        Assert.False(LegacyErrorMailPolicy60.Allows(LogLevel.Error,new(1095,"SqlDiagnostic"),State(12),null,true));
        Assert.True(LegacyErrorMailPolicy60.Allows(LogLevel.Error,new(1095,"SqlDiagnostic"),State(),null,true));
        Assert.False(LegacyErrorMailPolicy60.Allows(LogLevel.Error,default,State(),new Intent(false,false),true));
        Assert.True(LegacyErrorMailPolicy60.Allows(LogLevel.Error,default,State(),new Intent(true,false),true));
        Assert.False(LegacyErrorMailPolicy60.Allows(LogLevel.Warning,default,State(),new InvalidOperationException(),true));
        Assert.True(LegacyErrorMailPolicy60.Allows(LogLevel.Error,default,State(),new InvalidOperationException(),false));
    }

    [Theory]
    [InlineData(true)] [InlineData(false)]
    public void ExternalAndAlarmNeedDomain(bool domain)
    {
        foreach(var error in new Exception[] { new FileNotFoundException(),new DirectoryNotFoundException(),new UnauthorizedAccessException(),new TimeoutException(),new Intent(true,true) })
            Assert.Equal(domain,LegacyErrorMailPolicy60.Allows(LogLevel.Error,default,State(),error,domain));
    }

    [Theory]
    [InlineData("smtp.example.invalid","support@example.invalid",true)]
    [InlineData(null,null,false)]
    [InlineData("smtp://host","support@example.invalid",false)]
    [InlineData("smtp.example.invalid","support@example.invalid\r\nBcc: victim@example.invalid",false)]
    public void RegistryRelaySettingsAreValidatedWithoutNetwork(string? host,string? address,bool valid)
        => Assert.Equal(valid,LegacyArchiveErrorMailTransport60.FromSettings(new(host,address)) is not null);

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task DurableConsumerSendsOnceAndNeverRetriesAmbiguousFailure(bool fail)
    {
        using var directory=new LoggingTests.TemporaryLogs(); var transport=new Transport(fail);
        await using(var outbox=new FilePageCountMismatchOutbox(directory.Path,deliveryTransportFactory:()=>transport))
        {
            var notice=new PageCountMismatchNotice(11562,3,1,1024,Guid.NewGuid(),512);
            await outbox.EnqueueAsync(notice,CancellationToken.None);
            await outbox.EnqueueAsync(notice with { ImageId=11563 },CancellationToken.None);
        }
        Assert.Equal(1,transport.Count);
        string folder=Path.Combine(directory.Path,fail?"Failed":"Sent");
        Assert.Single(Directory.GetFiles(folder,"*.json"));
        await using(var restarted=new FilePageCountMismatchOutbox(directory.Path,deliveryTransportFactory:()=>transport)) { }
        Assert.Equal(1,transport.Count);
    }

    [Fact]
    public async Task RepeatIdentityIgnoresEventIdsAndBodyAndCachesFailedAttemptForTwentyMinutes()
    {
        var clock=new Clock(); var transport=new Transport(true);
        await using var queue=new ProductionErrorEmailQueue(transport,NullLogger.Instance,clock);
        void Publish(int id,string template) => queue.Publish("Test",LogLevel.Error,new(id),SafeLogState.Create(
            new Dictionary<string,object?> { ["{OriginalFormat}"]=template,["ImageId"]=id },new LoggerExternalScopeProvider(),null),null,Guid.Empty);
        Publish(1,"Failure"); Publish(2,"FAILURE");
        clock.Now=clock.Now.AddMinutes(19); Publish(3,"Failure");
        Assert.Equal(2,queue.Suppressed);
        clock.Now=clock.Now.AddMinutes(1); Publish(4,"Failure");
        await queue.DisposeAsync();
        Assert.Equal(2,transport.Count); Assert.Equal(2,queue.Failed);
    }

    [Fact]
    public async Task MissingSettingsKeepDurablePendingNotice()
    {
        using var directory=new LoggingTests.TemporaryLogs();
        await using(var outbox=new FilePageCountMismatchOutbox(directory.Path,deliveryTransportFactory:()=>null))
            await outbox.EnqueueAsync(new(11562,3,1,1024,Guid.NewGuid(),512),CancellationToken.None);
        Assert.Single(Directory.GetFiles(directory.Path,"*.json"));
    }

    private sealed class Intent(bool send,bool external) : Exception,ILegacyErrorMailIntent60
    { public bool SendMail=>send; public bool ExternalOrAlarm=>external; }
    private sealed class Transport(bool fail) : IErrorEmailTransport
    {
        public int Count;
        public Task SendAsync(ErrorEmailReport report,CancellationToken token)
        { Interlocked.Increment(ref Count); return fail ? Task.FromException(new IOException("Synthetic failure")) : Task.CompletedTask; }
    }
    private sealed class Clock : TimeProvider
    { public DateTimeOffset Now=DateTimeOffset.UtcNow; public override DateTimeOffset GetUtcNow()=>Now; }
}
