using System.Data;
using Dapper;
using DocView.Application;
using DocView.DataAccess;

namespace DocView.Persistence.SqlServer;

/// <summary>Исходное SQL-преобразование причины выгрузки с отдельным сохранением исходных данных и отказом при неуспешной нормализации.</summary>
/// <remarks>Called before archive audit by DocumentReleaseAdmission. Existing replace-then-split function order,
/// one Unicode parameter/read; no client normalization/fallback/truncation. DataAccess owns connection/result
/// and finite native deadline. SQL2008R2 function deployment remains a runtime gate.</remarks>
public sealed class SqlDocumentReleaseReasonProjector(IDatabaseExecutor database) : IDocumentReleaseReasonProjector
{
    private readonly IDatabaseExecutor executor = database ?? throw new ArgumentNullException(nameof(database));
    internal const string Sql = """
        SELECT Инвентаризация.dbo.fn_SplitWords (Инвентаризация.dbo.fn_ReplaceKeySymbols (@text)) AS Value;
        """;

    /// <inheritdoc />
    public async Task<DocumentReleaseReadResult<DocumentReleaseProjectedReason>> ProjectAsync(string rawReason, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(rawReason) || rawReason.Trim().Length < 2)
            return DocumentReleaseReadResult<DocumentReleaseProjectedReason>.Failed(DocumentReleaseIssue.InvalidInput);
        var parameters = new DynamicParameters(); parameters.Add("@text", rawReason.Trim(), DbType.String);
        try
        {
            var rows = await executor.QueryAsync<DocumentReleaseScalarRow>("Release.Reason", Sql, parameters, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            return rows is { Count: 1 } && rows[0]?.Value is string value && !string.IsNullOrWhiteSpace(value) &&
                value.Length <= DocumentReleaseAuditRequest.MaximumReasonLength
                ? DocumentReleaseReadResult<DocumentReleaseProjectedReason>.Completed(DocumentReleaseProjectedReason.FromProjection(rawReason, value))
                : DocumentReleaseReadResult<DocumentReleaseProjectedReason>.Failed(DocumentReleaseIssue.ProtocolFailure);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (DatabaseFailureException failure)
        { return DocumentReleaseReadResult<DocumentReleaseProjectedReason>.Failed(DocumentReleaseSqlFailures.Classify(failure)); }
        catch (Exception) { return DocumentReleaseReadResult<DocumentReleaseProjectedReason>.Failed(DocumentReleaseIssue.ExecutionFailure); }
    }
}
