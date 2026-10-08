using System.Collections.Immutable;
using System.Data;
using System.Text.Json;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Persistence.SqlServer;

namespace DocView.Tests;

/// <summary>Original SQL dispatch semantics with explicit fake driver observations; never a physical-save acceptance.</summary>
public sealed class SqlNativeDocumentSaveRepositoryTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OriginalInsertIsCalledOnceAndFailedActualOutputsRemainUnknown(bool lateFault)
    {
        var ports = new Ports { LateFault = lateFault };
        var repository = new SqlNativeDocumentSaveRepository(ports, ports, ports, Environment.MachineName);
        var request = Request(); var stage = Stage();
        if (lateFault)
        {
            var error = await Assert.ThrowsAsync<DocumentSaveDispatchException>(() => repository.DispatchAsync(request, stage, Basename(stage), default));
            Assert.Equal(new(41, 51), error.Identities);
        }
        else
        {
            var result = await repository.DispatchAsync(request, stage, Basename(stage), default);
            Assert.Equal(new(41, 51), result.Identities); Assert.False(result.ProvenNoEffects);
        }
        Assert.Equal(1, ports.Dispatches);
        Assert.Equal("sp_ИзображенияДокументов_InsUpd", ports.Procedure);
        Assert.Equal(2, ports.Parameters.Count(p => p.Direction == ParameterDirection.InputOutput));
        Assert.DoesNotContain(ports.Parameters, p => p.Name is "@Изменил" or "@Изменено" or "@Сохранил" or "@Сохранено");
        Assert.Equal(Basename(stage), ports.Parameters.Single(p => p.Name == "@FileName").Value);
    }

    [Fact]
    public async Task MissingLocalNetworkRejectsBeforeOriginalRpcWithoutSimulatorFallback()
    {
        var ports = new Ports { Local = false };
        var repository = new SqlNativeDocumentSaveRepository(ports, ports, ports, Environment.MachineName);
        var admission = await repository.CheckAsync(Request(), default);
        Assert.Equal(DocumentSaveBackend.NativeArchive, admission.Backend);
        Assert.Equal(DocumentSaveIssue.CapabilityUnavailable, admission.Issue);
        var stage = Stage(); var result = await repository.DispatchAsync(Request(), stage, Basename(stage), default);
        Assert.True(result.ProvenNoEffects); Assert.Null(result.Identities); Assert.Equal(0, ports.Dispatches);
    }

    [Fact]
    public async Task DiscoveryUsesSeparateOriginalEffectfulRpcAndNeverRetriesUnknown()
    {
        var ports = new Ports { DiscoveryFailure = true };
        var repository = new SqlNativeDocumentSaveRepository(ports, ports, ports, Environment.MachineName);
        var error = await Assert.ThrowsAsync<DatabaseFailureException>(() => repository.DiscoverArchivesAsync(1, default));
        Assert.True(error.CommitOutcomeUnknown); Assert.Equal(1, ports.Discoveries); Assert.Equal(0, ports.Dispatches);
    }

    [Fact]
    public async Task AnotherActorCannotDispatchOriginalArchiveDiscovery()
    {
        var ports = new Ports(); var repository = new SqlNativeDocumentSaveRepository(ports, ports, ports, Environment.MachineName);
        var error = await Assert.ThrowsAsync<DocumentSaveOperationException>(() => repository.DiscoverArchivesAsync(2, default));
        Assert.Equal(DocumentSaveIssue.Denied, error.Issue); Assert.Equal(0, ports.Discoveries);
    }

    [Theory]
    [InlineData("string")]
    [InlineData("null")]
    public async Task MissingOrCoercedOutputCannotFabricateReturnedIdentities(string output)
    {
        var ports = new Ports { LateFault = true, InvalidOutputs = output };
        var repository = new SqlNativeDocumentSaveRepository(ports, ports, ports, Environment.MachineName);
        var stage = Stage();
        var error = await Assert.ThrowsAsync<DocumentSaveOperationException>(() => repository.DispatchAsync(Request(), stage, Basename(stage), default));
        Assert.Equal(DocumentSaveIssue.ReconciliationRequired, error.Issue); Assert.Equal(1, ports.Dispatches);
    }

    private static DocumentSaveRequest Request() => new(Guid.NewGuid(), 1, new WorkDocumentContext(new(1)), null,
        new LocalDocumentSaveSource(new(Guid.NewGuid())),
        new(DocumentSaveMode.NewDocument, 1, null, null, null, true, null,
            new(new(1, "fixture", "", DateOnly.FromDateTime(DateTime.Now), false, ""), true, true, [1])),
        new(EditingOutputFormat.Pdf, [], []), [], null, [DocumentPropertyIssue.SinglePerson]);
    private static DocumentSaveStage Stage() => new(Guid.NewGuid(), 1, new(Guid.NewGuid(), EditingOutputFormat.Pdf, 2, 100, new string('A', 64)));
    private static string Basename(DocumentSaveStage stage) => "~" + stage.Token.ToString("D") + ".PDF";

    private sealed class Ports : INonTransactionalDatabaseExecutor, INonQueryDatabaseExecutor, IOriginalArchiveDiscoveryExecutor
    {
        internal bool Local = true, LateFault, DiscoveryFailure;
        internal string? InvalidOutputs, Procedure;
        internal int Dispatches, Discoveries;
        internal ImmutableArray<DatabaseProcedureParameter> Parameters;
        public Task<IReadOnlyList<T>> QueryAsync<T>(string operationName, string sql, object? parameters, CancellationToken cancellationToken, CommandType commandType = CommandType.Text)
        {
            object row = operationName switch
            {
                "Save.Native.DiscoveryActor" or "Save.Creation.Persons" => 1,
                "Save.Native.Archive" => new { ArchiveId = 1, ActorId = 1, Server = Environment.MachineName, LocalRoot = @"C:\native-archive", NetworkRoot = @"C:\native-archive", LocalNetworkMatched = Local },
                "Save.Creation.Type" => new { TypeId = 1, HasCustomName = true },
                _ => throw new InvalidOperationException("Unexpected native query.")
            };
            return Task.FromResult<IReadOnlyList<T>>([JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(row))!]);
        }
        public Task<IReadOnlyList<T>> ExecuteNonAtomicAsync<T>(string operationName, string sql, object? parameters, CancellationToken token, CommandType commandType = CommandType.Text)
            => throw new InvalidOperationException("Image save must use original nonquery RPC, not a client write batch.");
        public Task<IReadOnlyList<T>> DiscoverLocalArchivesAsync<T>(int maximumRows, CancellationToken token)
        {
            Discoveries++;
            if (DiscoveryFailure) throw new DatabaseFailureException(DatabaseFailureKind.Timeout, Guid.NewGuid(), true);
            return Task.FromResult<IReadOnlyList<T>>([JsonSerializer.Deserialize<T>("{\"КодАрхиваИзображений\":1}")!]);
        }
        public Task<DatabaseNonQueryResult> ExecuteProcedureAsync(string operationName, string procedureName, ImmutableArray<DatabaseProcedureParameter> parameters, CancellationToken token)
        {
            Dispatches++; Procedure = procedureName; Parameters = parameters;
            ImmutableArray<DatabaseParameterObservation> outputs = [new("@КодДокумента", InvalidOutputs == "string" ? "41" : 41),
                new("@КодИзображенияДокумента", InvalidOutputs == "null" ? DBNull.Value : 51)];
            if (LateFault) throw new DatabaseNonQueryException(new(DatabaseFailureKind.Execution, Guid.NewGuid(), true), outputs);
            return Task.FromResult(new DatabaseNonQueryResult(Guid.NewGuid(), -1, outputs));
        }
    }
}
