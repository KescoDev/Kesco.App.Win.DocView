using System.Collections.Immutable;
using System.Data;
using System.Transactions;
using DocView.DataAccess;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Both original RPC and settings text retain pre-dispatch ownership guards without opening a connection.</summary>
public sealed class OriginalNonQueryLifetimeTests
{
    private static Task<DatabaseNonQueryResult> Call(bool text, ImmutableArray<DatabaseProcedureParameter> parameters, CancellationToken token)
    {
        var executor = new SqlDatabaseExecutor("intentionally-invalid-connection-string", NullLogger<SqlDatabaseExecutor>.Instance);
        return text ? executor.ExecuteTextAsync("Test.OriginalText", """
            UPDATE original_view
               SET original_field = @value
            """, parameters, token)
            : executor.ExecuteProcedureAsync("Test.OriginalRpc", "original_procedure", parameters, token);
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Ambient_transaction_is_rejected_before_any_connection_for_RPC_and_text(bool text)
    {
        using var transaction = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Call(text, [], default));
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Precancelled_operation_never_parses_the_connection_or_dispatches(bool text)
    {
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Call(text, [], cancelled.Token));
        Assert.Equal(cancelled.Token, error.CancellationToken);
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Duplicate_parameter_names_are_rejected_before_dispatch_case_insensitively(bool text)
    {
        await Assert.ThrowsAsync<ArgumentException>(() => Call(text,
            [new("@value", SqlDbType.Int, 1), new("@VALUE", SqlDbType.Int, 2)], default));
    }
}
