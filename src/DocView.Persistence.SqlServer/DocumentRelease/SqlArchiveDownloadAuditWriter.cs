using System.Data;
using System.Transactions;
using Dapper;
using DocView.Application;
using DocView.DataAccess;

namespace DocView.Persistence.SqlServer;

/// <summary>Исходный единичный архивный аудит выгрузки с ровно пятью клиентскими параметрами и фактическим положительным идентификатором.</summary>
/// <remarks>Used only through future A admission composition after successful reason projection, before mark/output.
/// No current wiring. DataAccess owns autocommit connection/command/results and native timeout; no transaction,
/// retry, rights read, employee/time parameter/readback, compensation or local-source audit. Unknown prevents replay.
/// Server trigger/defaults own employee/time and authorization. SQL targets2008R2; positive native runtime unverified.</remarks>
public sealed class SqlArchiveDownloadAuditWriter(INonTransactionalDatabaseExecutor database) : IArchiveDownloadAuditWriter
{
    private readonly INonTransactionalDatabaseExecutor executor = database ?? throw new ArgumentNullException(nameof(database));
    internal const string Sql = """
        INSERT INTO logSaveDisk (КодДокумента, КодИзображенияДокумента, СетевоеИмяКомпьютера, Путь, ПричинаСохранения) VALUES (@DocID,
            @ImageID, @CompName, @Path, @Reason);
        SELECT SCOPE_IDENTITY () AS Value;
        """;

    /// <inheritdoc />
    public async Task<DocumentReleaseAuditResult> WriteAsync(DocumentReleaseAuditRequest request, CancellationToken token)
    {
        if (token.IsCancellationRequested) return DocumentReleaseAuditResult.Failed(DocumentReleaseIssue.Cancelled);
        if (request is null || !request.IsValid || Transaction.Current is not null)
            return DocumentReleaseAuditResult.Failed(DocumentReleaseIssue.InvalidInput);
        var parameters = new DynamicParameters();
        parameters.Add("@DocID", request.DocumentId, DbType.Int32);
        parameters.Add("@ImageID", request.ImageId, DbType.Int32);
        parameters.Add("@CompName", request.MachineName, DbType.String, size: DocumentReleaseAuditRequest.MaximumMachineLength);
        parameters.Add("@Path", request.DestinationDirectory, DbType.String, size: DocumentReleaseAuditRequest.MaximumDirectoryLength);
        parameters.Add("@Reason", request.Reason.AuditValue, DbType.String, size: DocumentReleaseAuditRequest.MaximumReasonLength);
        // Неклассифицированное исключение после входа в исполнитель не позволяет надёжно сделать вывод об откате.
        try
        {
            var rows = await executor.ExecuteNonAtomicAsync<DocumentReleaseScalarRow>("Release.ArchiveAudit", Sql, parameters, token).ConfigureAwait(false);
            return rows is { Count: 1 } && TryIdentity(rows[0]?.Value, out int identity)
                ? DocumentReleaseAuditResult.Admitted(identity) : DocumentReleaseAuditResult.Unknown(DocumentReleaseIssue.ProtocolFailure);
        }
        catch (DatabaseFailureException failure)
        {
            var issue = DocumentReleaseSqlFailures.Classify(failure);
            return failure.CommitOutcomeUnknown ? DocumentReleaseAuditResult.Unknown(issue) : DocumentReleaseAuditResult.Failed(issue);
        }
        catch (OperationCanceledException) { return DocumentReleaseAuditResult.Unknown(DocumentReleaseIssue.Cancelled); }
        catch (Exception) { return DocumentReleaseAuditResult.Unknown(DocumentReleaseIssue.ExecutionFailure); }
    }

    /// <summary>Проверяет фактический скалярный идентификатор без округления, переполнения, разбора строк и допуска нуля.</summary>
    private static bool TryIdentity(object? value, out int identity)
    {
        decimal number = value switch { decimal d => d, int i => i, long l => l, short s => s, byte b => b, _ => 0m };
        if (number <= 0 || number > int.MaxValue || decimal.Truncate(number) != number) { identity = 0; return false; }
        identity = (int)number; return true;
    }
}
