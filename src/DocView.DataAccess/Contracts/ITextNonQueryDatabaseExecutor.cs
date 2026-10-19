using System.Collections.Immutable;

namespace DocView.DataAccess;

/// <summary>Executes an original text nonquery with exact scalar wire types and no client transaction.</summary>
/// <remarks>The connection/command and finite deadline belong to DataAccess. Dispatch uncertainty is retained;
/// cancellation cannot establish rollback. No wrapper SELECT, implicit retry or ambient enlistment is allowed.</remarks>
public interface ITextNonQueryDatabaseExecutor : IDatabaseExecutor
{
    /// <summary>Returns the driver's affected-row response, without logging SQL or parameter contents.</summary>
    Task<DatabaseNonQueryResult> ExecuteTextAsync(string operationName, string sql,
        ImmutableArray<DatabaseProcedureParameter> parameters, CancellationToken token);
}
