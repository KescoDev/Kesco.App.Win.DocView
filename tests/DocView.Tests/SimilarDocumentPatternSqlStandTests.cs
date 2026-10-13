using System.Collections.Immutable;
using System.Data;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Persistence.SqlServer;
using Fixture = DocView.Tests.SubstitutionSqlStandTests.Fixture;

namespace DocView.Tests;

/// <summary>Original persisted-editor RPC types/omissions/raw Unicode and all-or-error capacity under stand rollback.</summary>
[Collection("SQL stand")]
public sealed class SimilarDocumentPatternSqlStandTests
{
    [SqlStandTheory]
    [InlineData(SimilarDocumentMode.TypeDefault, false)]
    [InlineData(SimilarDocumentMode.TypeDefault, true)]
    [InlineData(SimilarDocumentMode.PersonsAndDate, false)]
    [InlineData(SimilarDocumentMode.PersonsAndDate, true)]
    [InlineData(SimilarDocumentMode.Date, false)]
    [InlineData(SimilarDocumentMode.Date, true)]
    public async Task OriginalModeOmissionWireTypesRawNumberAndActualEditedIdArePreserved(SimilarDocumentMode mode, bool nullDate)
    {
        await using var db = await Fixture.CreateAsync(); var boundary = new Boundary(db);
        var before = (await new SqlDocumentPropertyStore(db).ReadAsync(new WorkDocumentContext(new(1)), 125, default))!;
        var query = new SimilarDocumentQuery(new WorkDocumentContext(new(1)), 125, before.Values.TypeId, "MÖ-1", nullDate ? null : new(2026, 10, 5), [1, 2], mode);
        var result = await new SqlSimilarDocumentReader(boundary).ReadAsync(query, new(0, 100), default);
        Assert.NotNull(result); Assert.Equal(1, boundary.Reads); Assert.Equal("MÖ-1", query.Number);
        var values = boundary.Parameters.ToDictionary(x => x.Name);
        Assert.Equal(mode == SimilarDocumentMode.TypeDefault ? 5 : 6, values.Count);
        Assert.Equal(SqlDbType.Int, values["@КодТипаДокумента"].Type); Assert.Equal(query.TypeId, values["@КодТипаДокумента"].Value);
        Assert.Equal(SqlDbType.Int, values["@КодДокумента"].Type); Assert.Equal(125, values["@КодДокумента"].Value);
        Assert.Equal(SqlDbType.NVarChar, values["@НомерДокумента"].Type); Assert.Equal("MÖ-1", values["@НомерДокумента"].Value);
        Assert.Equal(SqlDbType.NVarChar, values["@КодыЛиц"].Type); Assert.Equal("1,2", values["@КодыЛиц"].Value);
        Assert.Equal(SqlDbType.DateTime, values["@ДатаДокумента"].Type);
        Assert.Equal(nullDate ? DBNull.Value : new DateTime(2026, 10, 5), values["@ДатаДокумента"].Value);
        if (mode == SimilarDocumentMode.TypeDefault) Assert.DoesNotContain("@УсловиеПохожести", values.Keys);
        else { Assert.Equal(SqlDbType.TinyInt, values["@УсловиеПохожести"].Type); Assert.Equal(mode == SimilarDocumentMode.PersonsAndDate ? (byte)0 : (byte)1, Assert.IsType<byte>(values["@УсловиеПохожести"].Value)); }
        Assert.All(boundary.Parameters, parameter => { Assert.Equal(ParameterDirection.Input, parameter.Direction); Assert.Null(parameter.Size); });
    }

    [SqlStandFact]
    public async Task CsvOverflowFailsBeforeAnyDatabaseCallInsteadOfSearchingWithTrimmedPersons()
    {
        await using var db = await Fixture.CreateAsync(); var boundary = new Boundary(db);
        var query = new SimilarDocumentQuery(new WorkDocumentContext(new(1)), 125, 1, "Original", null, [.. Enumerable.Range(1, 50)]);
        var error = await Assert.ThrowsAsync<SimilarDocumentCapacityException>(() => new SqlSimilarDocumentReader(boundary).ReadAsync(query, new(0, 100), default));
        Assert.Equal(0, boundary.Reads); Assert.Equal(0, boundary.Preflights); Assert.Equal(50, query.PersonIds.Length);
        Assert.Contains("Уточните условия", error.Message);
    }

    [SqlStandFact]
    public async Task OriginalResultOverflowReturnsNoPartialPageOrFoundMutation()
    {
        await using var db = await Fixture.CreateAsync(); var boundary = new Boundary(db) { Overflow = true };
        var before = (await new SqlDocumentPropertyStore(db).ReadAsync(new WorkDocumentContext(new(1)), 125, default))!;
        var foundBefore = await db.QueryAsync<int>("Test.FoundBefore", """
            SELECT КодДокумента
            FROM dbo.ДокументыНайденные
            WHERE КодСотрудника = 1
            ORDER BY КодДокумента
            """, null, default);
        await Assert.ThrowsAsync<SimilarDocumentCapacityException>(() => new SqlSimilarDocumentReader(boundary).ReadAsync(
            new(new WorkDocumentContext(new(1)), 125, before.Values.TypeId, before.Values.Number, before.Values.Date, [1, 2]), new(0, 100), default));
        Assert.Equal(1, boundary.Reads);
        Assert.Equal(foundBefore, await db.QueryAsync<int>("Test.FoundAfter", """
            SELECT КодДокумента
            FROM dbo.ДокументыНайденные
            WHERE КодСотрудника = 1
            ORDER BY КодДокумента
            """, null, default));
    }

    private sealed class Boundary(Fixture inner) : IBoundedProcedureQueryExecutor
    {
        internal int Reads, Preflights;
        internal bool Overflow;
        internal ImmutableArray<DatabaseProcedureParameter> Parameters;
        public Task<IReadOnlyList<T>> QueryAsync<T>(string name, string sql, object? parameters, CancellationToken token, CommandType type = CommandType.Text)
        {
            Assert.Equal("Properties.SimilarPreflight", name); Preflights++;
            Assert.DoesNotContain("ROW_NUMBER", sql, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("fn_ReplaceRusLat", sql, StringComparison.OrdinalIgnoreCase);
            return inner.QueryAsync<T>(name, sql, parameters, token, type);
        }
        public Task<IReadOnlyList<T>> ReadProcedureAsync<T>(string name, string procedure, ImmutableArray<DatabaseProcedureParameter> parameters, int maximumRows, CancellationToken token)
        {
            Reads++; Parameters = parameters; Assert.Equal("Properties.Similar", name);
            Assert.Equal("sp_ПохожиеДокументы", procedure); Assert.Equal(4096, maximumRows);
            if (Overflow) throw new DatabaseResultCapacityException(Guid.NewGuid());
            return inner.ReadProcedureAsync<T>(name, procedure, parameters, maximumRows, token);
        }
    }
}
