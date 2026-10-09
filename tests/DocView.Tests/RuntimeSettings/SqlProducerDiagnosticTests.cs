using System.Net;
using System.Net.Sockets;
using DocView.Application;
using DocView.DataAccess;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;
using DocView.Infrastructure;

namespace DocView.Tests.RuntimeSettings;

/// <summary>Actual SqlClient producer failure against an owned loopback pre-login rejection endpoint; no SQL server or writes.</summary>
public sealed class SqlProducerDiagnosticTests
{
    [Theory]
    [InlineData("Query", "DS_user")]
    [InlineData("Write", "DS_doc")]
    [InlineData("NonAtomic", "DS_person")]
    [InlineData("Procedure", "DS_buh")]
    [InlineData("Text", "DS_doc")]
    [InlineData("Bounded", "DS_user")]
    [InlineData("Catalog", "DS_doc")]
    [InlineData("Discovery", "DS_doc")]
    public async Task RealBoundaryPublishesKeyAndConnectionPhaseWithoutChangingFailureOutcome(string path, string key)
    {
        await using var endpoint = new RejectingEndpoint();
        var records = new List<AdmittedSqlDiagnostic>(); int notifications = 0;
        using var session = new SqlDiagnosticSession(records.Add, value => value);
        session.Notification += _ => notifications++;
        var executor = new SqlDatabaseExecutor(endpoint.ConnectionString, NullLogger<SqlDatabaseExecutor>.Instance,
            commandTimeoutSeconds: 2, diagnostics: session, databaseKey: key);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        Exception? failure = await Record.ExceptionAsync(async () =>
        {
            switch (path)
            {
                case "Query": await executor.QueryAsync<int>("Controlled.Read", "SELECT 1", null, deadline.Token); break;
                case "Write": await executor.WriteAsync<int>("Controlled.Write", "SELECT 1", null, deadline.Token); break;
                case "NonAtomic": await executor.ExecuteNonAtomicAsync<int>("Controlled.NonAtomic", "SELECT 1", null, deadline.Token); break;
                case "Procedure": await executor.ExecuteProcedureAsync("Controlled.Procedure", "fixture", [], deadline.Token); break;
                case "Text": await executor.ExecuteTextAsync("Controlled.Text", "SELECT 1", [], deadline.Token); break;
                case "Bounded": await executor.ReadProcedureAsync<int>("Controlled.Bounded", "fixture", [], 1, deadline.Token); break;
                case "Catalog": await executor.ReadCatalogProcedureAsync<int>("Controlled.Catalog", "sp_DocsList", [], 1, deadline.Token); break;
                case "Discovery": await executor.DiscoverLocalArchivesAsync<int>(1, deadline.Token); break;
            }
        });
        Assert.False(deadline.IsCancellationRequested);
        Assert.NotNull(failure); Assert.True(failure is DatabaseFailureException or DatabaseNonQueryException);
        Assert.Single(records); Assert.Equal(1, notifications);
        Assert.Equal(key, records[0].Diagnostic.DatabaseKey);
        Assert.Equal(SqlDiagnosticKind.Connection, records[0].Diagnostic.Kind);
        Assert.Equal("SqlException", records[0].Diagnostic.ProviderType);
        Assert.NotEmpty(records[0].Diagnostic.Reason);
        if (failure is DatabaseFailureException database) Assert.False(database.CommitOutcomeUnknown);
        if (failure is DatabaseNonQueryException nonquery) Assert.False(nonquery.Failure.CommitOutcomeUnknown);
        Assert.True(Assert.IsAssignableFrom<ISqlDiagnosticFailure>(failure).SqlDiagnosticPublished);
    }
    [Fact]
    public async Task ActualProviderFailureIsLoggedOnceEvenWhenOuterLayerLogsItsClosedFailureAgain()
    {
        await using var endpoint=new RejectingEndpoint();using var directory=new LoggingTests.TemporaryLogs();
        var options=new DocViewLoggingOptions{Directory=directory.Path};await using var logs=new JsonFileLoggerProvider(options);
        using var factory=DocViewLoggingComposition.CreateFactory(logs);using var session=SqlDiagnosticLogging.CreateSession(factory.CreateLogger("Controlled.Sql"),options);
        var executor=new SqlDatabaseExecutor(endpoint.ConnectionString,factory.CreateLogger<SqlDatabaseExecutor>(),diagnostics:session);
        var failure=await Assert.ThrowsAsync<DatabaseFailureException>(()=>executor.QueryAsync<int>("Controlled.Read","SELECT 1",null,default));
        factory.CreateLogger("Controlled.Outer").LogError(new InvalidOperationException("outer wrapper",failure),"Outer SQL duplicate");
        factory.CreateLogger("Controlled.Outer").LogError(new InvalidOperationException("ordinary"),"Ordinary non SQL error retained");
        factory.CreateLogger("Controlled.Outer").LogError(new AggregateException(failure,new InvalidOperationException("ordinary mixed")),"Mixed ordinary error retained");
        await logs.DisposeAsync();
        var lines=Directory.GetFiles(directory.Path,"*.jsonl",SearchOption.AllDirectories).SelectMany(File.ReadLines).ToArray();
        Assert.Single(lines.Where(x=>x.Contains("SqlDiagnostic")));Assert.DoesNotContain(lines,x=>x.Contains("Outer SQL duplicate"));
        Assert.Single(lines.Where(x=>x.Contains("Ordinary non SQL error retained")));
        Assert.Single(lines.Where(x=>x.Contains("Mixed ordinary error retained")));
    }
    [Fact]
    public async Task AlreadyCancelledActualBoundariesNeverConnectOrPublish()
    {
        await using var endpoint = new RejectingEndpoint(); int shows = 0;
        using var session = new SqlDiagnosticSession(_ => shows++, value => value);
        var executor = new SqlDatabaseExecutor(endpoint.ConnectionString, NullLogger<SqlDatabaseExecutor>.Instance, diagnostics: session);
        using var cancel = new CancellationTokenSource(); cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => executor.QueryAsync<int>("Controlled.Read", "SELECT 1", null, cancel.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => executor.ExecuteTextAsync("Controlled.Text", "SELECT 1", [], cancel.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => executor.ReadProcedureAsync<int>("Controlled.Read", "fixture", [], 1, cancel.Token));
        Assert.Equal(0, shows); Assert.Equal(0, endpoint.Accepted);
    }
    private sealed class RejectingEndpoint : IAsyncDisposable
    {
        private readonly TcpListener listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource lifetime = new();
        private readonly Task pump;
        internal int Accepted;
        internal string ConnectionString { get; }
        internal RejectingEndpoint()
        {
            listener.Start();
            ConnectionString = $"Server=tcp:127.0.0.1,{((IPEndPoint)listener.LocalEndpoint).Port};Database=fixture;Integrated Security=true;Encrypt=false;Connect Timeout=1;ConnectRetryCount=0;Pooling=false";
            pump = PumpAsync();
        }
        private async Task PumpAsync()
        {
            try { while (!lifetime.IsCancellationRequested) { using var client = await listener.AcceptTcpClientAsync(lifetime.Token); Interlocked.Increment(ref Accepted); } }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
            catch (SocketException) when (lifetime.IsCancellationRequested) { }
        }
        public async ValueTask DisposeAsync() { lifetime.Cancel(); listener.Stop(); await pump; lifetime.Dispose(); }
    }
}
