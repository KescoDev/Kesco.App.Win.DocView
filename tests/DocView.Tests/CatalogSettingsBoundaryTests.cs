using System.Data;
using System.Text.Json;
using Dapper;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Persistence.SqlServer;

namespace DocView.Tests;

/// <summary>Guards original writable settings view/autocommit dispatch and truthful uncertain responses without a database.</summary>
public sealed class CatalogSettingsBoundaryTests
{
    [Fact]
    public async Task Pins_use_original_view_and_ansi_ids_without_transaction_or_retry()
    {
        var boundary = new Boundary();
        var receipt = await new SqlCatalogStore(boundary).SavePinnedAsync(new("1,2"), new("1"), default);
        Assert.Equal(CatalogWriteOutcome.Completed, receipt.Outcome);
        Assert.Equal(1, boundary.Writes);
        var ids = Assert.IsType<DbString>(boundary.Values!.GetType().GetProperty("Value")!.GetValue(boundary.Values));
        Assert.True(ids.IsAnsi); Assert.Equal("1,2", ids.Value);
        Assert.Equal(3, ids.Length);
        Assert.Contains("""
            SET КодыДокументовСвязующих = @Value
            """, boundary.Sql);
    }

    [Fact]
    public async Task Preferences_keep_original_initial_procedure_then_view_autocommit()
    {
        var boundary = new Boundary();
        await new SqlCatalogStore(boundary).SavePreferencesAsync(new(null, CatalogGrouping.None, true), null, default);
        Assert.Equal(new[] { "Catalog.Settings.Load", "Catalog.Session", "Catalog.Preferences" }, boundary.Operations);
        Assert.Equal(1, boundary.Writes);
        Assert.Contains("""
            SET КодЛица = @Organization
            """, boundary.Sql);
    }

    [Theory]
    [InlineData("lost")]
    [InlineData("cancel")]
    [InlineData("missing")]
    public async Task Dispatch_fault_requires_reconciliation_without_implicit_repeat(string fault)
    {
        var boundary = new Boundary { Fault = fault };
        var error = await Assert.ThrowsAsync<CatalogAccessException>(() =>
            new SqlCatalogStore(boundary).SavePinnedAsync(new("1,2"), new("1"), default));
        Assert.True(error.CommitOutcomeUnknown);
        Assert.Equal(1, boundary.Writes);
    }

    [Fact]
    public async Task Cancelled_admission_has_zero_dispatch()
    {
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        var boundary = new Boundary();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new SqlCatalogStore(boundary).SavePinnedAsync(new("1,2"), new("1"), cancellation.Token));
        Assert.Equal(0, boundary.Writes);
    }

    private sealed class Boundary : ITransactionalDatabaseExecutor, INonTransactionalDatabaseExecutor
    {
        internal string? Fault { get; init; }
        internal int Writes { get; private set; }
        internal string Sql { get; private set; } = "";
        internal object? Values { get; private set; }
        internal List<string> Operations { get; } = [];

        public Task<IReadOnlyList<T>> QueryAsync<T>(string operationName, string sql, object? parameters,
            CancellationToken cancellationToken, CommandType commandType = CommandType.Text)
        {
            Operations.Add(operationName); Assert.Equal("Catalog.Session", operationName);
            return Task.FromResult<IReadOnlyList<T>>([JsonSerializer.Deserialize<T>(
                """{"EmployeeId":1,"Organization":null,"Grouping":"","Sublevels":true,"DocumentFilter":0,"ArchiveFilter":0}""")!]);
        }

        public Task<IReadOnlyList<T>> WriteAsync<T>(string operationName, string sql, object? parameters,
            CancellationToken cancellationToken, CommandType commandType = CommandType.Text) =>
            throw new InvalidOperationException("A settings command must not use a client transaction.");

        public Task<IReadOnlyList<T>> ExecuteNonAtomicAsync<T>(string operationName, string sql, object? parameters,
            CancellationToken token, CommandType commandType = CommandType.Text)
        {
            Operations.Add(operationName);
            if (operationName == "Catalog.Settings.Load")
            {
                Assert.Equal("sp_Настройки", sql); Assert.Equal(CommandType.StoredProcedure, commandType);
                return Task.FromResult<IReadOnlyList<T>>([]);
            }
            Writes++; Sql = sql; Values = parameters;
            Assert.Contains("UPDATE dbo.vwНастройки", sql);
            Assert.DoesNotContain("UPDATE dbo.Настройки", sql);
            Assert.DoesNotContain("UPDLOCK", sql); Assert.DoesNotContain("HOLDLOCK", sql);
            Assert.DoesNotContain("BEGIN TRAN", sql);
            Assert.DoesNotContain("INSERT", sql);
            if (Fault == "lost") throw new IOException("Synthetic lost response.");
            if (Fault == "cancel") throw new OperationCanceledException();
            return Task.FromResult<IReadOnlyList<T>>(Fault == "missing" ? [] :
                [JsonSerializer.Deserialize<T>("""{"Outcome":0,"ChangedCount":1}""")!]);
        }
    }
}
