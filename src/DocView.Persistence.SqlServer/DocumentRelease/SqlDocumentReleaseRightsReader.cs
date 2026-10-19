using System.Data;
using Dapper;
using DocView.Application;
using DocView.DataAccess;

namespace DocView.Persistence.SqlServer;

/// <summary>Original single scalar send-rights call for a positive archive ID or explicit unsaved null input.</summary>
/// <remarks>Future A release composition uses the finite Application owner. No cached/batch/employee/edit right,
/// view join, source observation or write. Existing DataAccess owns connection/results/timeouts and safe SQL logs.
/// SQL syntax targets SQL2008R2; actual driver/server compatibility remains a separate runtime gate.</remarks>
public sealed class SqlDocumentReleaseRightsReader(IDatabaseExecutor database) : IDocumentReleaseRightsReader
{
    private readonly IDatabaseExecutor executor = database ?? throw new ArgumentNullException(nameof(database));
    internal const string Sql = """
        SELECT dbo.fn_ПраваНаОтправкуДокументаИзАрхива (@КодДокумента) AS Value;
        """;

    /// <inheritdoc />
    public async Task<DocumentReleaseReadResult<DocumentReleaseRightsObservation>> ReadAsync(int? documentId, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (documentId is <= 0) return DocumentReleaseReadResult<DocumentReleaseRightsObservation>.Failed(DocumentReleaseIssue.InvalidInput);
        var parameters = new DynamicParameters();
        parameters.Add("@КодДокумента", documentId.HasValue ? documentId.Value : DBNull.Value, DbType.Int32);
        try
        {
            var rows = await executor.QueryAsync<DocumentReleaseScalarRow>("Release.Rights", Sql, parameters, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            return rows is { Count: 1 } && rows[0]?.Value is int mask && mask is >= 0 and <= 7
                ? DocumentReleaseReadResult<DocumentReleaseRightsObservation>.Completed(DocumentReleaseRightsObservation.FromMask(mask))
                : DocumentReleaseReadResult<DocumentReleaseRightsObservation>.Failed(DocumentReleaseIssue.ProtocolFailure);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (DatabaseFailureException failure)
        { return DocumentReleaseReadResult<DocumentReleaseRightsObservation>.Failed(DocumentReleaseSqlFailures.Classify(failure)); }
        catch (Exception) { return DocumentReleaseReadResult<DocumentReleaseRightsObservation>.Failed(DocumentReleaseIssue.ExecutionFailure); }
    }
}

/// <summary>Provider-only scalar mapping that retains original types instead of coercing malformed text into valid data.</summary>
internal sealed class DocumentReleaseScalarRow
{
    /// <summary>Dapper maps its single Value column; each primitive validates cardinality and exact scalar type.</summary>
    public object? Value { get; set; }
}

/// <summary>Maps existing sanitized database categories without publishing SQL/input or changing the executor.</summary>
internal static class DocumentReleaseSqlFailures
{
    internal static DocumentReleaseIssue Classify(DatabaseFailureException failure) => failure.Kind switch
    {
        DatabaseFailureKind.Timeout => DocumentReleaseIssue.TimedOut,
        DatabaseFailureKind.Unavailable => DocumentReleaseIssue.Unavailable,
        DatabaseFailureKind.AccessDenied => DocumentReleaseIssue.AccessDenied,
        _ => DocumentReleaseIssue.ExecutionFailure
    };
}
