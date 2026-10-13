using System.Data;
using System.Text.Json;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Persistence.SqlServer;

namespace DocView.Tests;

/// <summary>Restoration regressions for original country and child-contract scalar selection, not a new server candidate query.</summary>
public sealed class OriginalScalarReadBoundaryTests
{
    [Fact]
    public async Task Country_uses_original_unordered_territory_scalar_and_both_checkin_relations()
    {
        var boundary = new Boundary();
        await new SqlDocumentPropertyStore(boundary).ReadFactsAsync(new DocumentNodeContext(1), 1,
            new(new(2283, "", "", null, false, ""), false, false, [1]), default);
        SqlTokenAssert.Contains("""
            SELECT TOP (1) @Territory = p.КодТерритории
            """, boundary.Sql);
        SqlTokenAssert.Contains("Справочники.dbo.vwЛица p(NOLOCK)", boundary.Sql);
        SqlTokenAssert.Contains("p.КодТерритории<>188", boundary.Sql);
        SqlTokenAssert.Contains("p.КодТерритории=188", boundary.Sql);
        SqlTokenAssert.DoesNotContain("p.КодТерритории>0", boundary.Sql);
        SqlTokenAssert.DoesNotContain("ORDER BY", boundary.Sql);
        Assert.Equal(0, boundary.Writes);
    }

    [Fact]
    public async Task Contract_preserves_original_top_one_int_key_and_separate_url_read()
    {
        var boundary = new Boundary(); var reader = new SqlElectronicFormCreationReader(boundary);
        var page = await reader.ReadContractsAsync(new DocumentNodeContext(1), 1, new(), default);
        Assert.Equal(42, Assert.Single(page!.Items).DocumentId); Assert.False(page.HasMore);
        Assert.Equal(new[] { "EForm.Contract", "EForm.ChildUrl" }, boundary.Operations);
        SqlTokenAssert.Contains("SELECT TOP 1 АС.КодДокументаДоговораОказанияУслуг", boundary.ContractSql);
        SqlTokenAssert.DoesNotContain("ROW_NUMBER", boundary.ContractSql);
        SqlTokenAssert.DoesNotContain("JOIN dbo.vwДокументы contract", boundary.ContractSql);
        SqlTokenAssert.DoesNotContain("ORDER BY", boundary.ContractSql);
        Assert.Null(await reader.ReadContractAsync(new DocumentNodeContext(1), 1, 99, default));
        Assert.Equal(42, (await reader.ReadContractAsync(new DocumentNodeContext(1), 1, 42, default))!.DocumentId);
        Assert.Equal(0, boundary.Writes);
    }

    private sealed class Boundary : INonTransactionalDatabaseExecutor
    {
        internal string Sql { get; private set; } = "";
        internal string ContractSql { get; private set; } = "";
        internal List<string> Operations { get; } = [];
        internal int Writes { get; private set; }
        public Task<IReadOnlyList<T>> QueryAsync<T>(string name, string sql, object? parameters,
            CancellationToken token, CommandType type = CommandType.Text)
        {
            Operations.Add(name); Sql = sql;
            if (name == "EForm.Contract")
            {
                ContractSql = sql;
                Assert.Equal(1, Assert.IsType<Dictionary<string, object?>>(parameters)["DocID"]);
                return Task.FromResult<IReadOnlyList<T>>([(T)(object)42]);
            }
            if (name == "EForm.ChildUrl") return Task.FromResult<IReadOnlyList<T>>([(T)(object)"https://forms.example.test/child"]);
            Assert.Equal("Properties.Facts", name);
            return Task.FromResult<IReadOnlyList<T>>([JsonSerializer.Deserialize<T>(
                """{"TypeId":2283,"HasCustomName":true,"CountryConfirmationRequired":true,"PersonsAuthorized":true}""")!]);
        }
        public Task<IReadOnlyList<T>> ExecuteNonAtomicAsync<T>(string name, string sql, object? values,
            CancellationToken token, CommandType type = CommandType.Text)
        { Writes++; throw new InvalidOperationException("Scalar reads must not mutate data."); }
    }
}
