using System.Data;
using DocView.DataAccess;
using DocView.Persistence.SqlServer;

namespace DocView.Tests;

public sealed class LegacyHelpTests
{
    [Theory]
    [InlineData(null, null)]
    [InlineData(" https://help.invalid/legacy ", "https://help.invalid/legacy")]
    public async Task Explicit_help_reads_the_original_HelpURL_without_news_or_guessed_fallback(string? stored, string? expected)
    {
        var documents = new Reader(stored);
        Assert.Equal(expected, await new SqlLegacyHelpReader(documents).ReadChangesAddressAsync(default));
        Assert.Equal(1, documents.Reads);
        Assert.Equal("""
            SELECT URL
            FROM URLs
            WHERE КодURL = 1
            """, documents.Sql);
        Assert.Equal("LegacyHelp.HelpUrl", documents.Operation);
    }

    [Fact]
    public async Task Caller_cancellation_reaches_the_original_read_boundary()
    {
        var documents = new Reader("https://help.invalid/legacy");
        using var source = new CancellationTokenSource(); source.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new SqlLegacyHelpReader(documents).ReadChangesAddressAsync(source.Token));
        Assert.Equal(0, documents.Reads);
    }

    private sealed class Reader(string? value) : IDatabaseExecutor
    {
        internal int Reads;
        internal string Sql = "", Operation = "";
        public Task<IReadOnlyList<T>> QueryAsync<T>(string operationName, string sql, object? parameters, CancellationToken token,
            CommandType commandType = CommandType.Text)
        {
            token.ThrowIfCancellationRequested(); Reads++; Sql = sql; Operation = operationName;
            Assert.Null(parameters); Assert.Equal(CommandType.Text, commandType);
            return Task.FromResult<IReadOnlyList<T>>(value is null ? [] : [(T)(object)value]);
        }
    }
}
