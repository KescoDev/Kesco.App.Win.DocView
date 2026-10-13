using System.Data;
using System.Reflection;
using System.Transactions;
using Dapper;
using DocView.Application;
using DocView.DataAccess;
using DocView.Persistence.SqlServer;
using Microsoft.Data.SqlClient;

namespace DocView.Tests;

/// <summary>Exact release SQL shape, dispatch boundaries and uncertain-effect regressions using private executors.</summary>
public sealed class DocumentReleasePersistenceTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public async Task RightsUsesOneExactNullableIntParameterAndNoPermissionSubstitution(int mask)
    {
        var fake = new Executor { Values = [mask] }; var reader = new SqlDocumentReleaseRightsReader(fake);
        var archive = await reader.ReadAsync(11, default);
        Assert.True(archive.Succeeded); Assert.Equal(mask, archive.Value!.RawMask);
        Assert.Equal((mask & 2) != 0, archive.Value.CanDownload);
        Assert.Equal("Release.Rights", fake.Name);
        Assert.Equal("""
            SELECT dbo.fn_ПраваНаОтправкуДокументаИзАрхива (@КодДокумента) AS Value;
            """, fake.Sql);
        using (var command = Parameters(fake))
        {
            var parameter = Assert.Single(command.Parameters.Cast<SqlParameter>());
            Assert.Equal("КодДокумента", parameter.ParameterName); Assert.Equal(DbType.Int32, parameter.DbType); Assert.Equal(11, parameter.Value);
        }
        var local = await reader.ReadAsync(null, default);
        Assert.True(local.Succeeded); Assert.Equal(2, fake.Reads); Assert.Equal(0, fake.Writes);
        using (var command = Parameters(fake))
        {
            var parameter = Assert.Single(command.Parameters.Cast<SqlParameter>());
            Assert.Equal(DbType.Int32, parameter.DbType); Assert.Same(DBNull.Value, parameter.Value);
        }
    }

    public static IEnumerable<object?[]> MalformedMasks() => new object?[] { null, DBNull.Value, -1, 8, int.MaxValue, "2", 2m, 2L, 2d, true }
        .Select(value => new[] { value });

    [Theory]
    [MemberData(nameof(MalformedMasks))]
    public async Task MalformedMaskNeverGrantsRights(object? value)
    {
        var fake = new Executor { Values = [value] };
        var result = await new SqlDocumentReleaseRightsReader(fake).ReadAsync(11, default);
        Assert.False(result.Succeeded); Assert.Null(result.Value); Assert.Equal(DocumentReleaseIssue.ProtocolFailure, result.Issue);
        Assert.Equal(1, fake.Reads); Assert.Equal(0, fake.Writes);
    }

    [Fact]
    public async Task RightsRejectsInvalidIdsCardinalityAndActuallyReobserves()
    {
        var fake = new Executor { Values = [2] }; var reader = new SqlDocumentReleaseRightsReader(fake);
        foreach (var id in new[] { 0, -1 }) Assert.Equal(DocumentReleaseIssue.InvalidInput, (await reader.ReadAsync(id, default)).Issue);
        Assert.Equal(0, fake.Reads);
        Assert.True((await reader.ReadAsync(11, default)).Value!.CanDownload);
        fake.Values = [4]; Assert.False((await reader.ReadAsync(11, default)).Value!.CanDownload);
        Assert.Equal(2, fake.Reads);
        foreach (var rows in new object?[][] { [], [2, 2] })
        { fake.Values = rows; Assert.Equal(DocumentReleaseIssue.ProtocolFailure, (await reader.ReadAsync(11, default)).Issue); }
        fake.NullList = true;
        Assert.Equal(DocumentReleaseIssue.ProtocolFailure, (await reader.ReadAsync(11, default)).Issue);
        fake.NullList = false; fake.NullRow = true; fake.Values = [2];
        Assert.Equal(DocumentReleaseIssue.ProtocolFailure, (await reader.ReadAsync(11, default)).Issue);
    }

    [Fact]
    public async Task ReasonUsesSeparateReplaceThenSplitReadWithTrimmedUnicodeParameterButRetainsRawCapture()
    {
        const string raw = "  Причина Å🦊  "; const string projected = "  SQL-result  ";
        var fake = new Executor { Values = [projected] }; var reader = new SqlDocumentReleaseReasonProjector(fake);
        var result = await reader.ProjectAsync(raw, default);
        Assert.True(result.Succeeded); Assert.True(result.Value!.RawValue == raw && result.Value.AuditValue == projected);
        Assert.Equal("Release.Reason", fake.Name);
        Assert.Equal("""
            SELECT Инвентаризация.dbo.fn_SplitWords (Инвентаризация.dbo.fn_ReplaceKeySymbols (@text)) AS Value;
            """, fake.Sql);
        using var command = Parameters(fake); var parameter = Assert.Single(command.Parameters.Cast<SqlParameter>());
        Assert.Equal("text", parameter.ParameterName); Assert.Equal(DbType.String, parameter.DbType);
        Assert.True(Equals(raw.Trim(), parameter.Value)); Assert.Equal(1, fake.Reads); Assert.Equal(0, fake.Writes);
        // The existing function may reduce a long capture. Only projected nvarchar(300) is the audit bound.
        fake.Values = [new string('я', 300)];
        var reduced = await reader.ProjectAsync(new string('я', 400), default);
        Assert.True(reduced.Succeeded); Assert.Equal(400, reduced.Value!.RawValue.Length); Assert.Equal(300, reduced.Value.AuditValue.Length);
    }

    public static IEnumerable<object?[]> MalformedReasons() => new object?[] { null, DBNull.Value, "", " \t ", new string('я', 301), 2, true }
        .Select(value => new[] { value });

    [Theory]
    [MemberData(nameof(MalformedReasons))]
    public async Task MissingMalformedOrOversizeProjectionNeverFallsBackToRawText(object? value)
    {
        var fake = new Executor { Values = [value] };
        var result = await new SqlDocumentReleaseReasonProjector(fake).ProjectAsync("synthetic raw", default);
        Assert.False(result.Succeeded); Assert.Null(result.Value); Assert.Equal(DocumentReleaseIssue.ProtocolFailure, result.Issue);
        Assert.Equal(1, fake.Reads); Assert.Equal(0, fake.Writes);
    }

    [Fact]
    public async Task ReasonRejectsInvalidInputAndNonSingleRowWithoutDispatchFallback()
    {
        var fake = new Executor(); var reader = new SqlDocumentReleaseReasonProjector(fake);
        foreach (var raw in new[] { null, "", "  ", " a " })
            Assert.Equal(DocumentReleaseIssue.InvalidInput, (await reader.ProjectAsync(raw!, default)).Issue);
        Assert.Equal(0, fake.Reads);
        foreach (var rows in new object?[][] { [], ["projected", "projected"] })
        { fake.Values = rows; Assert.Equal(DocumentReleaseIssue.ProtocolFailure, (await reader.ProjectAsync("raw", default)).Issue); }
        fake.NullList = true;
        Assert.Equal(DocumentReleaseIssue.ProtocolFailure, (await reader.ProjectAsync("raw", default)).Issue);
        fake.NullList = false; fake.NullRow = true; fake.Values = ["projected"];
        Assert.Equal(DocumentReleaseIssue.ProtocolFailure, (await reader.ProjectAsync("raw", default)).Issue);
    }

    [Fact]
    public async Task AuditUsesOnlyFiveOriginalTargetsOneAutocommitAndActualScopeIdentity()
    {
        var fake = new Executor { Values = [123m] }; var request = Request();
        var result = await new SqlArchiveDownloadAuditWriter(fake).WriteAsync(request, default);
        Assert.Equal(DocumentReleaseAuditStatus.Admitted, result.Status); Assert.Equal(123, result.AdmissionId);
        Assert.Equal(0, fake.Reads); Assert.Equal(1, fake.Writes); Assert.Equal(CommandType.Text, fake.CommandType);
        Assert.Equal("Release.ArchiveAudit", fake.Name);
        Assert.Equal("""
            INSERT INTO logSaveDisk (КодДокумента, КодИзображенияДокумента, СетевоеИмяКомпьютера, Путь, ПричинаСохранения) VALUES (@DocID,
                @ImageID, @CompName, @Path, @Reason);
            SELECT SCOPE_IDENTITY () AS Value;
            """,
            fake.Sql.Replace("\r\n", "\n", StringComparison.Ordinal));
        using var command = Parameters(fake);
        var parameters = command.Parameters.Cast<SqlParameter>().ToDictionary(x => x.ParameterName);
        Assert.Equal(new[] { "CompName", "DocID", "ImageID", "Path", "Reason" }, parameters.Keys.Order());
        Assert.Equal(DbType.Int32, parameters["DocID"].DbType); Assert.Equal(11, parameters["DocID"].Value);
        Assert.Equal(DbType.Int32, parameters["ImageID"].DbType); Assert.Equal(22, parameters["ImageID"].Value);
        foreach (var (name, size, value) in new[] { ("CompName", 50, request.MachineName), ("Path", 500, request.DestinationDirectory), ("Reason", 300, request.Reason.AuditValue) })
        {
            Assert.Equal(DbType.String, parameters[name].DbType); Assert.Equal(size, parameters[name].Size);
            Assert.True(Equals(value, parameters[name].Value));
        }
        Assert.DoesNotContain("КодСотрудника", fake.Sql, StringComparison.Ordinal);
        Assert.DoesNotContain("ВремяСохранения", fake.Sql, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AuditBoundariesAreCheckedBeforeExecutorAndNoInputIsTruncated()
    {
        var fake = new Executor { Values = [1m] }; var writer = new SqlArchiveDownloadAuditWriter(fake); var valid = Request();
        foreach (var request in new[] { null, valid with { DocumentId = 0 }, valid with { ImageId = -1 }, valid with { MachineName = null! },
            valid with { MachineName = " " }, valid with { MachineName = new string('m', 51) }, valid with { DestinationDirectory = " " },
            valid with { DestinationDirectory = new string('p', 501) }, valid with { Reason = null! } })
        {
            var result = await writer.WriteAsync(request!, default);
            Assert.Equal(DocumentReleaseAuditStatus.Failed, result.Status); Assert.Equal(DocumentReleaseIssue.InvalidInput, result.Issue);
        }
        Assert.Equal(0, fake.Writes);
        var atBounds = valid with { MachineName = new string('m', 50), DestinationDirectory = new string('p', 500),
            Reason = DocumentReleaseProjectedReason.FromProjection("raw", new string('я', 300)) };
        Assert.True(atBounds.IsValid); Assert.Equal(DocumentReleaseAuditStatus.Admitted, (await writer.WriteAsync(atBounds, default)).Status);
        using var command = Parameters(fake);
        Assert.Equal(50, ((string)command.Parameters["CompName"].Value).Length);
        Assert.Equal(500, ((string)command.Parameters["Path"].Value).Length);
        Assert.Equal(300, ((string)command.Parameters["Reason"].Value).Length);
    }

    public static IEnumerable<object?[]> ValidIdentities() => new object[] { 1m, (decimal)int.MaxValue, 17, 17L, (short)17, (byte)17 }
        .Select(value => new[] { value });

    [Theory]
    [MemberData(nameof(ValidIdentities))]
    public async Task OnlyActualIntegralPositiveIdentityIsAdmitted(object value)
    {
        var fake = new Executor { Values = [value] };
        var result = await new SqlArchiveDownloadAuditWriter(fake).WriteAsync(Request(), default);
        Assert.Equal(DocumentReleaseAuditStatus.Admitted, result.Status); Assert.True(result.AdmissionId > 0);
        Assert.Equal(Convert.ToInt32(value), result.AdmissionId); Assert.Equal(1, fake.Writes);
    }

    public static IEnumerable<object?[]> MalformedIdentities() => new object?[] { null, DBNull.Value, 0, -1m, 1.5m, (decimal)int.MaxValue + 1,
        long.MaxValue, decimal.MaxValue, "17", 17d, 17f, true }.Select(value => new[] { value });

    [Theory]
    [MemberData(nameof(MalformedIdentities))]
    public async Task MalformedReceiptAfterWriteRemainsUnknownWithoutIdentityOrReplay(object? value)
    {
        var fake = new Executor { Values = [value] };
        var result = await new SqlArchiveDownloadAuditWriter(fake).WriteAsync(Request(), default);
        Assert.Equal(DocumentReleaseAuditStatus.Unknown, result.Status); Assert.Equal(DocumentReleaseIssue.ProtocolFailure, result.Issue);
        Assert.Null(result.AdmissionId); Assert.Equal(1, fake.Writes); Assert.Equal(0, fake.Reads);
    }

    [Fact]
    public async Task MissingDuplicateOrNullReceiptCannotBeInterpretedAsNoWrite()
    {
        var fake = new Executor(); var writer = new SqlArchiveDownloadAuditWriter(fake);
        foreach (var rows in new object?[][] { [], [1m, 2m] })
        { fake.Values = rows; Assert.Equal(DocumentReleaseAuditStatus.Unknown, (await writer.WriteAsync(Request(), default)).Status); }
        fake.NullList = true;
        Assert.Equal(DocumentReleaseAuditStatus.Unknown, (await writer.WriteAsync(Request(), default)).Status);
        fake.NullList = false; fake.NullRow = true; fake.Values = [1m];
        Assert.Equal(DocumentReleaseAuditStatus.Unknown, (await writer.WriteAsync(Request(), default)).Status);
        Assert.Equal(4, fake.Writes); Assert.Equal(0, fake.Reads);
    }

    [Theory]
    [InlineData(DatabaseFailureKind.Timeout, DocumentReleaseIssue.TimedOut)]
    [InlineData(DatabaseFailureKind.Unavailable, DocumentReleaseIssue.Unavailable)]
    [InlineData(DatabaseFailureKind.AccessDenied, DocumentReleaseIssue.AccessDenied)]
    [InlineData(DatabaseFailureKind.Execution, DocumentReleaseIssue.ExecutionFailure)]
    public async Task SanitizedDatabaseFailurePreservesBothCategoryAndCommitUncertainty(DatabaseFailureKind kind, DocumentReleaseIssue issue)
    {
        var fake = new Executor { Failure = new DatabaseFailureException(kind, Guid.NewGuid()) };
        var rights = await new SqlDocumentReleaseRightsReader(fake).ReadAsync(11, default);
        var reason = await new SqlDocumentReleaseReasonProjector(fake).ProjectAsync("raw", default);
        Assert.Equal(issue, rights.Issue); Assert.Null(rights.Value); Assert.Equal(issue, reason.Issue); Assert.Null(reason.Value);
        var writer = new SqlArchiveDownloadAuditWriter(fake);
        var before = await writer.WriteAsync(Request(), default);
        Assert.Equal(DocumentReleaseAuditStatus.Failed, before.Status); Assert.Equal(issue, before.Issue);
        fake.Failure = new DatabaseFailureException(kind, Guid.NewGuid(), commitOutcomeUnknown: true);
        var after = await writer.WriteAsync(Request(), default);
        Assert.Equal(DocumentReleaseAuditStatus.Unknown, after.Status); Assert.Equal(issue, after.Issue); Assert.Null(after.AdmissionId);
        Assert.Equal(2, fake.Writes); Assert.Equal(2, fake.Reads);
    }

    [Fact]
    public async Task PreCancelledAuditAndAmbientTransactionDoNotEnterExecutor()
    {
        var fake = new Executor(); var writer = new SqlArchiveDownloadAuditWriter(fake);
        using var cancel = new CancellationTokenSource(); cancel.Cancel();
        var result = await writer.WriteAsync(Request(), cancel.Token);
        Assert.Equal(DocumentReleaseAuditStatus.Failed, result.Status); Assert.Equal(DocumentReleaseIssue.Cancelled, result.Issue);
        using (var scope = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled))
        {
            result = await writer.WriteAsync(Request(), default);
            Assert.Equal(DocumentReleaseAuditStatus.Failed, result.Status); Assert.Equal(DocumentReleaseIssue.InvalidInput, result.Issue);
        }
        Assert.Equal(0, fake.Writes); Assert.Equal(0, fake.Reads);
    }

    [Fact]
    public async Task CancellationAndUnclassifiedFailureFromStartedWriteNeverProveRollback()
    {
        var fake = new Executor(); var writer = new SqlArchiveDownloadAuditWriter(fake);
        foreach (var exception in new Exception[] { new OperationCanceledException(), new InvalidOperationException("private-driver-sentinel") })
        {
            fake.Failure = exception;
            var result = await writer.WriteAsync(Request(), default);
            Assert.Equal(DocumentReleaseAuditStatus.Unknown, result.Status); Assert.Null(result.AdmissionId);
            Assert.Equal(exception is OperationCanceledException ? DocumentReleaseIssue.Cancelled : DocumentReleaseIssue.ExecutionFailure, result.Issue);
            Assert.DoesNotContain("private-driver-sentinel", result.ToString(), StringComparison.Ordinal);
        }
        Assert.Equal(2, fake.Writes); Assert.Equal(0, fake.Reads);
    }

    [Fact]
    public async Task LateCancellationRetainsAcknowledgedAuditButInvalidatesRead()
    {
        using var cancel = new CancellationTokenSource();
        var fake = new Executor { Values = [123m], OnCall = () => cancel.Cancel() };
        var receipt = await new SqlArchiveDownloadAuditWriter(fake).WriteAsync(Request(), cancel.Token);
        Assert.Equal(DocumentReleaseAuditStatus.Admitted, receipt.Status); Assert.Equal(123, receipt.AdmissionId);
        using var readCancel = new CancellationTokenSource();
        fake.Values = [2]; fake.OnCall = () => readCancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new SqlDocumentReleaseRightsReader(fake).ReadAsync(11, readCancel.Token));
        using var reasonCancel = new CancellationTokenSource();
        fake.Values = ["projected"]; fake.OnCall = () => reasonCancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new SqlDocumentReleaseReasonProjector(fake).ProjectAsync("raw", reasonCancel.Token));
        Assert.Equal(1, fake.Writes); Assert.Equal(2, fake.Reads);
    }

    [Fact]
    public async Task PreCancelledReadsPreserveCallerTokenAndDoNotEnterExecutor()
    {
        var fake = new Executor(); using var cancel = new CancellationTokenSource(); cancel.Cancel();
        Assert.Equal(cancel.Token, (await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new SqlDocumentReleaseRightsReader(fake).ReadAsync(null, cancel.Token))).CancellationToken);
        Assert.Equal(cancel.Token, (await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new SqlDocumentReleaseReasonProjector(fake).ProjectAsync("raw", cancel.Token))).CancellationToken);
        Assert.Equal(0, fake.Reads); Assert.Equal(0, fake.Writes);
    }

    private static DocumentReleaseAuditRequest Request() => new(11, 22, "synthetic-machine", "synthetic-directory",
        DocumentReleaseProjectedReason.FromProjection("synthetic raw", "synthetic projected"));

    // Dapper's binding identity constructor is internal; only its construction uses reflection.
    // Parameter types/sizes/values are then exercised through actual public binding, without connection open or SQL.
    private static SqlCommand Parameters(Executor executor)
    {
        var command = new SqlCommand();
        using var connection = new SqlConnection();
        var constructor = typeof(SqlMapper.Identity).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, null,
            [typeof(string), typeof(CommandType?), typeof(IDbConnection), typeof(Type), typeof(Type)], null);
        Assert.NotNull(constructor);
        var identity = (SqlMapper.Identity)constructor.Invoke([executor.Sql, executor.CommandType, connection,
            typeof(DocumentReleaseScalarRow), typeof(DynamicParameters)]);
        ((SqlMapper.IDynamicParameters)Assert.IsType<DynamicParameters>(executor.Parameters)).AddParameters(command, identity);
        return command;
    }

    private sealed class Executor : INonTransactionalDatabaseExecutor
    {
        internal object?[] Values { get; set; } = [];
        internal Exception? Failure { get; set; }
        internal Action? OnCall { get; set; }
        internal bool NullList { get; set; }
        internal bool NullRow { get; set; }
        internal int Reads { get; private set; }
        internal int Writes { get; private set; }
        internal string Name { get; private set; } = "";
        internal string Sql { get; private set; } = "";
        internal object? Parameters { get; private set; }
        internal CommandType CommandType { get; private set; }
        public Task<IReadOnlyList<T>> QueryAsync<T>(string name, string sql, object? parameters, CancellationToken token, CommandType commandType = CommandType.Text)
        { Reads++; return Call<T>(name, sql, parameters, commandType); }
        public Task<IReadOnlyList<T>> ExecuteNonAtomicAsync<T>(string name, string sql, object? parameters, CancellationToken token, CommandType commandType = CommandType.Text)
        { Writes++; return Call<T>(name, sql, parameters, commandType); }
        private Task<IReadOnlyList<T>> Call<T>(string name, string sql, object? parameters, CommandType commandType)
        {
            Assert.Null(Transaction.Current);
            Name = name; Sql = sql; Parameters = parameters; CommandType = commandType;
            OnCall?.Invoke();
            if (Failure is not null) return Task.FromException<IReadOnlyList<T>>(Failure);
            if (NullList) return Task.FromResult<IReadOnlyList<T>>(null!);
            Assert.Equal(typeof(DocumentReleaseScalarRow), typeof(T));
            IReadOnlyList<T> rows = Values.Select(value => (T)(object)(NullRow ? null! : new DocumentReleaseScalarRow { Value = value })).ToArray();
            return Task.FromResult(rows);
        }
    }
}
