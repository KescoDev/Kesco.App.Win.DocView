using System.Collections.Immutable;
using System.Data;
using System.Text.Json;
using DocView.Application;
using DocView.DataAccess;
using DocView.Persistence.SqlServer;

namespace DocView.Tests;

/// <summary>Checks the restored native replication boundary without invoking unavailable master/file procedures.</summary>
public sealed class ArchiveCopySqlContractTests
{
    [Fact]
    public async Task Disabled_capability_never_reads_or_dispatches()
    {
        var db = new Boundary();
        Assert.Equal(ArchiveCopyOutcome.Unsupported, await new SqlArchiveCopyRequester(db).RequestAsync(DocumentViewerContentTests.Scope, 1, 2, 3, default));
        Assert.Equal(0, db.Reads); Assert.Equal(0, db.Calls);
    }

    [Theory]
    [InlineData(0, 1, ArchiveCopyOutcome.Queued)]
    [InlineData(1, 0, ArchiveCopyOutcome.Available)]
    public async Task Original_server_chooses_queue_or_copy_after_exact_Wait_one_RPC(int returnedWait, int actualReceipt, ArchiveCopyOutcome expected)
    {
        var db = new Boundary { Wait = returnedWait, Receipt = actualReceipt };
        Assert.Equal(expected, await Enabled(db).RequestAsync(DocumentViewerContentTests.Scope, 1, 2, 3, default));
        Assert.Equal(1, db.Calls); Assert.Equal(2, db.Reads);
        Assert.Equal("sp_ИзображенияДокументов_Copy", db.Procedure);
        Assert.Collection(db.Parameters,
            p => { Assert.Equal("@КодИзображенияДокумента", p.Name); Assert.Equal(2, p.Value); Input(p); },
            p => { Assert.Equal("@КодАрхиваИзображенийTo", p.Name); Assert.Equal(3, p.Value); Input(p); },
            p =>
            {
                Assert.Equal("@Wait", p.Name); Assert.Equal(1, p.Value); Assert.Equal(SqlDbType.Int, p.Type);
                Assert.Equal(ParameterDirection.InputOutput, p.Direction); Assert.Null(p.Size);
            });
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public async Task Existing_copy_or_denied_preflight_never_dispatches(int preflight)
    {
        var db = new Boundary { Preflight = preflight };
        Assert.Equal((ArchiveCopyOutcome)preflight, await Enabled(db).RequestAsync(DocumentViewerContentTests.Scope, 1, 2, 3, default));
        Assert.Equal(0, db.Calls); Assert.Equal(1, db.Reads);
    }

    [Fact]
    public async Task Unchanged_Wait_without_registered_copy_or_queue_is_not_success_and_never_retries()
    {
        var db = new Boundary { Wait = 1, Receipt = 2 };
        await Assert.ThrowsAsync<DocumentContentException>(() => Enabled(db).RequestAsync(DocumentViewerContentTests.Scope, 1, 2, 3, default));
        Assert.Equal(1, db.Calls); Assert.Equal(2, db.Reads);
    }

    [Fact]
    public async Task Failed_RPC_outputs_cannot_be_promoted_to_success()
    {
        var db = new Boundary { Failure = true };
        var error = await Assert.ThrowsAsync<DocumentContentException>(() => Enabled(db).RequestAsync(DocumentViewerContentTests.Scope, 1, 2, 3, default));
        Assert.Null(error.InnerException); Assert.Equal(1, db.Calls); Assert.Equal(1, db.Reads);
    }

    private static SqlArchiveCopyRequester Enabled(Boundary db) => new(db, true);
    private static void Input(DatabaseProcedureParameter p)
    { Assert.Equal(SqlDbType.Int, p.Type); Assert.Equal(ParameterDirection.Input, p.Direction); Assert.Null(p.Size); }

    /// <summary>Original RPC observer and read receipt double; it provides no transactional write interface.</summary>
    private sealed class Boundary : INonQueryDatabaseExecutor
    {
        internal int Reads, Calls; internal int Preflight = 1, Receipt = 1, Wait; internal bool Failure;
        internal string? Procedure; internal ImmutableArray<DatabaseProcedureParameter> Parameters;
        public Task<IReadOnlyList<T>> QueryAsync<T>(string name, string sql, object? parameters, CancellationToken token, CommandType type = CommandType.Text)
        {
            token.ThrowIfCancellationRequested(); Reads++;
            Assert.DoesNotContain("TRANSACTION", sql, StringComparison.OrdinalIgnoreCase);
            int outcome = name.EndsWith(".Preflight", StringComparison.Ordinal) ? Preflight : Receipt;
            // Only the public wire projection is supplied; no access to the provider's private row type is needed.
            T row = JsonSerializer.Deserialize<T>($"{{\"Outcome\":{outcome}}}")!;
            return Task.FromResult<IReadOnlyList<T>>([row]);
        }
        public Task<DatabaseNonQueryResult> ExecuteProcedureAsync(string name, string procedure, ImmutableArray<DatabaseProcedureParameter> parameters, CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); Calls++; Procedure = procedure; Parameters = parameters;
            ImmutableArray<DatabaseParameterObservation> outputs = [new("@Wait", Wait)];
            if (Failure) throw new DatabaseNonQueryException(new(DatabaseFailureKind.Execution, Guid.NewGuid(), true), outputs);
            return Task.FromResult(new DatabaseNonQueryResult(Guid.NewGuid(), -1, outputs));
        }
    }
}
