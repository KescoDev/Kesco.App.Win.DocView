using System.Data;
using Dapper;
using DocView.Application;
using DocView.DataAccess;

namespace DocView.Persistence.SqlServer;

/// <summary>Исходный единственный скалярный вызов прав отправки для положительного архивного идентификатора либо явного null несохранённого ввода.</summary>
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

/// <summary>Скалярное сопоставление только поставщика с сохранением исходных типов вместо превращения неверного текста в допустимые данные.</summary>
internal sealed class DocumentReleaseScalarRow
{
    /// <summary>Dapper сопоставляет единственный столбец Value; каждая простая операция проверяет количество и точный скалярный тип.</summary>
    public object? Value { get; set; }
}

/// <summary>Сопоставляет существующие безопасные категории БД без выдачи SQL и ввода и без изменения исполнителя.</summary>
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
