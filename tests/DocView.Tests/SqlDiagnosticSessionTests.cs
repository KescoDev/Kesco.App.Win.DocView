using System.Collections.Concurrent;
using DocView.Application;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging;

namespace DocView.Tests;

public sealed class SqlDiagnosticSessionTests
{
    private static SqlDiagnostic Failure(string key="DS_doc", string reason="Invalid object name 'SyntheticTable'.")
        => new(key, SqlDiagnosticKind.Execution,"LoadDocuments","Text",208,1,16,"Microsoft.Data.SqlClient.SqlException",-1,reason);
    [Fact]
    public void CooldownIsThirtySecondsFromAdmissionAndCloseDoesNotResetItOrReplay()
    {
        var time = new Clock(); var logs = new List<AdmittedSqlDiagnostic>(); int shows=0;
        using var session = new SqlDiagnosticSession(logs.Add,DiagnosticText.Protect,clock:time);
        Action<AdmittedSqlDiagnostic> handler = _ => shows++;
        session.Notification += handler; Assert.True(session.Publish(Failure()));
        session.Notification -= handler; session.Notification += handler; // dismiss/reopen does not touch admission
        time.Seconds=5; Assert.False(session.Publish(Failure()));
        time.Seconds=29; Assert.False(session.Publish(Failure()));
        time.Seconds=30; Assert.True(session.Publish(Failure()));
        time.Seconds=31; Assert.False(session.Publish(Failure()));
        time.Seconds=100; Assert.Equal(2,shows); Assert.Equal(5,logs.Count); Assert.All(logs, item => Assert.Equal(0,item.Suppressed));
        using var restarted = new SqlDiagnosticSession(logs.Add,DiagnosticText.Protect,clock:time);
        Assert.True(restarted.Publish(Failure()));
    }
    [Fact]
    public async Task ConcurrentDuplicatesAreAdmittedOnceAndDifferentRolesReasonsKindsStaySeparate()
    {
        var logs = new ConcurrentBag<AdmittedSqlDiagnostic>(); int shows=0;
        using var session = new SqlDiagnosticSession(logs.Add,DiagnosticText.Protect);
        session.Notification += _ => Interlocked.Increment(ref shows);
        await Task.WhenAll(Enumerable.Range(0,100).Select(_ => Task.Run(() => session.Publish(Failure()))));
        Assert.Equal(100,logs.Count); Assert.Equal(1,shows);
        Assert.True(session.Publish(Failure("DS_person"))); Assert.True(session.Publish(Failure(reason:"Permission denied.")));
        Assert.True(session.Publish(Failure() with { Kind=SqlDiagnosticKind.Connection })); Assert.Equal(103,logs.Count);
    }
    [Fact]
    public void SaturationNeverEvictsAnActiveFingerprintToBypassCooldown()
    {
        var clock = new Clock(); var logs = new List<AdmittedSqlDiagnostic>();
        using var session = new SqlDiagnosticSession(logs.Add,DiagnosticText.Protect,clock:clock,capacity:2);
        Assert.True(session.Publish(Failure())); Assert.True(session.Publish(Failure("DS_person")));
        Assert.False(session.Publish(Failure("DS_user"))); Assert.False(session.Publish(Failure()));
        Assert.Equal(1,session.SaturatedCount); Assert.Equal(4,logs.Count);
        clock.Seconds=30; Assert.True(session.Publish(Failure("DS_user"))); Assert.Equal(5,logs.Count);
    }
    [Theory]
    [InlineData(true,true)] [InlineData(true,false)] [InlineData(false,true)] [InlineData(false,false)]
    public void ReadableAndNotificationFlagsAreIndependentAndSecretsNeverReachEitherSink(bool readable,bool notifications)
    {
        using var directory = new LoggingTests.TemporaryLogs();
        var options = new DocViewLoggingOptions { Directory=directory.Path,DisableAnonymization=readable,ShowSqlNotifications=notifications };
        var records = new List<AdmittedSqlDiagnostic>(); int shows=0;
        using var session = new SqlDiagnosticSession(records.Add,DiagnosticText.Protect,notifications,disableAnonymization:readable);
        session.Notification += _ => shows++;
        Assert.True(session.Publish(Failure(reason:"SyntheticTable failed; password=synthetic-secret; other diagnostic.")));
        Assert.Equal(notifications ? 1 : 0,shows); Assert.Single(records);
        Assert.DoesNotContain("synthetic-secret",records[0].Diagnostic.Reason);
        Assert.Equal(readable,records[0].Diagnostic.Reason.Contains("SyntheticTable",StringComparison.Ordinal));
        Assert.True(session.Publish(Failure(reason:"Other synthetic cause."))); // still separate with anonymization enabled
    }
    [Fact]
    public void NormalizedWhitespaceIsSameFailureAndDeliveryErrorsDoNotThrowOrRecurse()
    {
        using var session = new SqlDiagnosticSession(_=>throw new IOException(),DiagnosticText.Protect);
        session.Notification += _ => throw new InvalidOperationException();
        Assert.True(session.Publish(Failure(reason:"  Synthetic   failure  ")));
        Assert.False(session.Publish(Failure(reason:"Synthetic failure")));
        Assert.Equal(3,session.DeliveryFailureCount);
        session.Dispose(); Assert.False(session.Publish(Failure(reason:"another")));
    }
    private sealed class Clock : TimeProvider
    {
        internal int Seconds; public override long TimestampFrequency => 1;
        public override long GetTimestamp() => Seconds;
        public override DateTimeOffset GetUtcNow() => new(2026,10,9,12,0,0,TimeSpan.Zero); // wall time never advances
    }
}
