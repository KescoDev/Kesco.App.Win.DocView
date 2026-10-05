using System.Data;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Persistence.SqlServer;

namespace DocView.Tests;

public sealed class PersistenceTests
{
    [Theory]
    [InlineData(-2, DatabaseFailureKind.Timeout)]
    [InlineData(18456, DatabaseFailureKind.AccessDenied)]
    [InlineData(229, DatabaseFailureKind.AccessDenied)]
    [InlineData(53, DatabaseFailureKind.Unavailable)]
    [InlineData(10054, DatabaseFailureKind.Unavailable)]
    [InlineData(208, DatabaseFailureKind.Execution)]
    public void CentralErrorClassificationDistinguishesTimeoutAccessAndTransport(int number, DatabaseFailureKind expected)
        => Assert.Equal(expected, SqlDatabaseExecutor.Classify(number));

    [Fact]
    public async Task OriginalAutocommitRejectsAmbientTransactionBeforeConnectionConstruction()
    {
        using var transaction = new System.Transactions.TransactionScope(System.Transactions.TransactionScopeAsyncFlowOption.Enabled);
        var executor = new SqlDatabaseExecutor("intentionally-invalid-connection-string",
            Microsoft.Extensions.Logging.Abstractions.NullLogger<SqlDatabaseExecutor>.Instance);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            executor.ExecuteNonAtomicAsync<int>("Test.OriginalAutocommit", "SELECT 1;", null, default));
        Assert.Contains("ambient transaction", error.Message); // Rejects ownership mismatch before any connection/network work.
    }

    [Fact]
    public async Task ProviderMapsLookAheadAndKeepsFolderScopeParameterized()
    {
        var executor = new RecordingExecutor();
        var reader = new SqlArchiveReader(executor);
        var page = await reader.GetDocumentsAsync(new(5, 9), new(100, 2), default);
        Assert.Equal(2, page.Items.Count); Assert.True(page.HasMore);
        Assert.Equal(5, executor.Parameter("EmployeeId")); Assert.Equal(9, executor.Parameter("FolderId"));
        Assert.Equal(100, executor.Parameter("Offset")); Assert.Equal(103, executor.Parameter("EndRow"));
        Assert.Contains("vwДокументыВРаботеСообщения", executor.Sql);
        Assert.DoesNotMatch(@"(?i)(?<!@)\bOFFSET\s+", executor.Sql);
    }

    [Fact]
    public async Task ProviderPreservesRootAsSqlNullAndPassesCancellation()
    {
        var executor = new RecordingExecutor();
        using var source = new CancellationTokenSource();
        await new SqlArchiveReader(executor).GetDocumentsAsync(new(5), new(), source.Token);
        Assert.Null(executor.Parameter("FolderId")); Assert.Equal(source.Token, executor.Token);
    }

    [Fact]
    public async Task DatabaseFailureIsNotAnEmptySuccessfulArchiveOrARawDriverMessage()
    {
        var reader = new SqlArchiveReader(new FailingExecutor());
        var error = await Assert.ThrowsAsync<ArchiveAccessException>(() => reader.GetWorkspaceAsync(default));
        Assert.False(string.IsNullOrEmpty(error.DiagnosticReference));
        Assert.DoesNotContain("secret", error.ToString());
    }

    private sealed class RecordingExecutor : IDatabaseExecutor
    {
        public string Sql { get; private set; } = "";
        private object? parameters;
        public CancellationToken Token { get; private set; }
        public object? Parameter(string key) => parameters!.GetType().GetProperty(key)!.GetValue(parameters);
        public Task<IReadOnlyList<T>> QueryAsync<T>(string name, string sql, object? args, CancellationToken token, CommandType type = CommandType.Text)
        {
            Sql = sql; parameters = args; Token = token;
            return Task.FromResult<IReadOnlyList<T>>(Enumerable.Range(1, 3).Select(i => (T)(object)new WorkDocument(i, i, "type", "name", "n", null, "", null, false, null, "")).ToArray());
        }
    }
    private sealed class FailingExecutor : IDatabaseExecutor
    {
        public Task<IReadOnlyList<T>> QueryAsync<T>(string name, string sql, object? args, CancellationToken token, CommandType type = CommandType.Text)
            => throw new DatabaseFailureException(DatabaseFailureKind.Unavailable, Guid.NewGuid());
    }
}
