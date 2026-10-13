using System.Collections.Immutable;
using System.Data;
using System.Text.Json;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Persistence.SqlServer;

namespace DocView.Tests;

/// <summary>Exact active legacy wire shapes; controlled driver only, without master/trigger execution.</summary>
public sealed class SqlNativeArchiveMutationTests
{
    [Fact]
    public async Task WholeDocumentUsesOnlyOriginalMasterIdsAndExplicitExecuteBit()
    {
        var ports = new Ports(); var repository = Repository(ports); var request = new NativeArchiveMutationRequest(Guid.NewGuid(), NativeArchiveMutationKind.DocumentDelete, Facts(11));
        await repository.ExecuteAsync(request, default);
        Assert.Equal("master.dbo.sp_Delete_Документ", ports.Procedure); Assert.Empty(ports.Batches);
        Assert.Collection(ports.Parameters, p => { Assert.Equal("@КодДокументаУдаляемого", p.Name); Assert.Equal(11, p.Value); Assert.Equal(SqlDbType.Int, p.Type); },
            p => { Assert.Equal("@КодДокументаЗамещающего", p.Name); Assert.Equal(-1, p.Value); },
            p => { Assert.Equal("@Выполнить", p.Name); Assert.Equal(1, p.Value); Assert.Equal(SqlDbType.Bit, p.Type); });
    }
    [Theory]
    [InlineData(11)]
    [InlineData(21)]
    public async Task MergePreservesSourceFirstSurvivorPropertiesAndPersonOrder(int survivor)
    {
        var first = Facts(11); var second = Facts(21); var plan = DocumentMergeRules.Review(first, second, survivor == 11 ? 21 : 11);
        var ports = new Ports(); await Repository(ports).ExecuteAsync(new(Guid.NewGuid(), NativeArchiveMutationKind.Merge, first, second, plan), default);
        Assert.Equal(survivor == 11 ? new[] { "Save.Mutation.MergeProperties", "Save.Mutation.MergePersons", "Save.Mutation.Master" } : new[] { "Save.Mutation.Master" }, ports.Sequence);
        Assert.Equal(survivor, ports.Parameters.Single(p => p.Name == "@КодДокументаЗамещающего").Value);
        foreach (string sql in ports.Batches) Assert.DoesNotMatch("(?:Изменил|Изменено|Сохранил|Сохранено)\\s*=|BEGIN TRAN|INSERT INTO.*Изображения", sql);
    }
    [Fact]
    public async Task ElectronicDataDeletesTheOriginalViewWithoutImageCascadesOrAuditWrites()
    {
        var ports = new Ports(); var facts = Facts(11) with { Properties = Facts(11).Properties with { HasElectronicData = true } };
        await Repository(ports).ExecuteAsync(new(Guid.NewGuid(), NativeArchiveMutationKind.ElectronicFormDelete, facts), default);
        Assert.Null(ports.Procedure); Assert.Single(ports.Batches); Assert.Contains("""
            DELETE
            FROM vwДокументыДанные
            WHERE КодДокумента = @ID
            """, ports.Batches[0]);
        Assert.DoesNotMatch("Изображения|ЛицаДокументов|СвязиДокументов|log|BEGIN TRAN", ports.Batches[0]);
    }
    private static SqlNativeArchiveMutationRepository Repository(Ports ports) => new(ports, ports, Environment.MachineName);
    private static DocumentMergeFacts Facts(int id)
    {
        var original = DocumentImageWorkflowTests.Facts();
        return original with { Origin = new WorkDocumentContext(new(1)), Properties = original.Properties with { DocumentId = id },
            Images = [.. original.Images.Select(image => image with { DocumentId = id, ImageId = image.ImageId + id })], MainImageId = original.MainImageId + id };
    }
    private sealed class Ports : INonTransactionalDatabaseExecutor, INonQueryDatabaseExecutor
    {
        internal string? Procedure; internal ImmutableArray<DatabaseProcedureParameter> Parameters;
        internal List<string> Batches = [], Sequence = [];
        public Task<IReadOnlyList<T>> QueryAsync<T>(string operation, string sql, object? parameters, CancellationToken token, CommandType commandType = CommandType.Text)
            => throw new InvalidOperationException("Wire-only scenario must not invent admission reads.");
        public Task<IReadOnlyList<T>> ExecuteNonAtomicAsync<T>(string operation, string sql, object? parameters, CancellationToken token, CommandType commandType = CommandType.Text)
        { token.ThrowIfCancellationRequested(); Sequence.Add(operation); Batches.Add(sql); return Task.FromResult<IReadOnlyList<T>>([JsonSerializer.Deserialize<T>("{\"Value\":1,\"Responded\":1}")!]); }
        public Task<DatabaseNonQueryResult> ExecuteProcedureAsync(string operation, string procedure, ImmutableArray<DatabaseProcedureParameter> parameters, CancellationToken token)
        { token.ThrowIfCancellationRequested(); Sequence.Add(operation); Procedure = procedure; Parameters = parameters; return Task.FromResult(new DatabaseNonQueryResult(Guid.NewGuid(), -1, [])); }
    }
}
