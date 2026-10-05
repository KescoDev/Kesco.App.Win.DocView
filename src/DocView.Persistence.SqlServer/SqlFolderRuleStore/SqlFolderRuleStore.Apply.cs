using System.Collections.Immutable;
using System.Data;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

public sealed partial class SqlFolderRuleStore
{
    /// <inheritdoc />
    public async Task<FolderRulePreview> PreviewAsync(FolderRuleApplyRequest request, CancellationToken token)
    {
        request.Validate();
        var rows = await ExecuteAsync(false, "Preview", FolderRuleSql.OriginalPreview, ApplyParameters(request), token).ConfigureAwait(false);
        if (rows.Count == 0) return new(FolderRuleOutcome.Unavailable);
        var first = rows[0];
        return new(first.Outcome, first.Matched, first.Added, first.Removed,
            Array.AsReadOnly(rows.Where(x => x.DocumentId.HasValue).Select(x => x.DocumentId!.Value).ToArray()))
        { UsesAuthorizedViewScope = true };
    }

    /// <inheritdoc />
    public async Task<FolderRuleApplyResult> ApplyAsync(FolderRuleApplyRequest request, CancellationToken token)
    {
        request.Validate();
        var rows = await ExecuteAsync(false, "Apply.Preflight", FolderRuleSql.OriginalPreview, ApplyParameters(request), token).ConfigureAwait(false);
        if (rows.Count == 0) return new(FolderRuleOutcome.Unavailable);
        var first = rows[0];
        if (first.Outcome != FolderRuleOutcome.Completed) return new(first.Outcome);
        if (database is not INonQueryDatabaseExecutor commands)
            throw new NotSupportedException("Rule application requires the original nonquery procedure boundary.");
        var parameters = ImmutableArray.CreateBuilder<DatabaseProcedureParameter>();
        parameters.Add(new("@КодПравилаПапкиДокументов", SqlDbType.Int, request.Rule.Id));
        if (request.Source.FolderId is { } source) parameters.Add(new("@КодПапкиПрименения", SqlDbType.Int, source));
        parameters.Add(new("@ПрименятьВоВложенных", SqlDbType.Bit, request.IncludeSubfolders));
        try
        {
            _ = await commands.ExecuteProcedureAsync("FolderRule.Apply", "sp_ПрименитьПравилоПапкиДокументов", parameters.ToImmutable(), token).ConfigureAwait(false);
            // The original RPC returns no causally attributable membership receipt. Never infer one from independent reads.
            return new(FolderRuleOutcome.AppliedWithoutTransitionReceipt);
        }
        catch (DatabaseNonQueryException error) { throw new FolderRuleException(error.Failure.OperationId.ToString("N")); }
        catch (DatabaseNonQueryCanceledException error) when (error.DispatchAttempted) { throw new FolderRuleException(error.OperationId.ToString("N")); }
    }

    private static Dictionary<string, object?> ApplyParameters(FolderRuleApplyRequest request)
    {
        var values = Parameters(request.Rule.Destination, [request.Rule]);
        AddDefinition(values, request.Rule.Definition);
        values["SourceId"] = request.Source.FolderId;
        values["RuleId"] = request.Rule.Id;
        values["IncludeSubfolders"] = request.IncludeSubfolders;
        return values;
    }
}
