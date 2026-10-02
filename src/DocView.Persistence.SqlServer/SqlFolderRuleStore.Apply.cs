using DocView.Application;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

public sealed partial class SqlFolderRuleStore
{
    /// <inheritdoc />
    public async Task<FolderRulePreview> PreviewAsync(FolderRuleApplyRequest request, CancellationToken token)
    {
        var rows = await ExecuteAsync(false, "Preview", FolderRuleSql.Apply(false), ApplyParameters(request), token).ConfigureAwait(false);
        if (rows.Count == 0) return new(FolderRuleOutcome.Unavailable);
        var first = rows[0];
        return new(first.Outcome, first.Matched, first.Added, first.Removed,
            Array.AsReadOnly(rows.Where(x => x.DocumentId.HasValue).Select(x => x.DocumentId!.Value).ToArray()));
    }

    /// <inheritdoc />
    public async Task<FolderRuleApplyResult> ApplyAsync(FolderRuleApplyRequest request, CancellationToken token)
    {
        var rows = await ExecuteAsync(true, "Apply", FolderRuleSql.Apply(true), ApplyParameters(request), token).ConfigureAwait(false);
        if (rows.Count == 0) return new(FolderRuleOutcome.Unavailable);
        var first = rows[0];
        if (first.Outcome != FolderRuleOutcome.Completed) return new(first.Outcome);
        return new(first.Outcome, first.Matched, new(first.Added, first.Removed, 0)
        {
            Changes = Array.AsReadOnly(rows.Where(x => x.DocumentId.HasValue).Select(x => new WorkMembershipChange(
                x.DocumentId!.Value, new(request.Source.EmployeeId, x.ChangedFolderId), x.Present!.Value)).ToArray())
        });
    }

    private static Dictionary<string, object?> ApplyParameters(FolderRuleApplyRequest request)
    {
        var values = Parameters(request.Rule.Destination, [request.Rule]);
        AddDefinition(values, request.Rule.Definition);
        values["SourceId"] = request.Source.FolderId;
        values["IncludeSubfolders"] = request.IncludeSubfolders;
        return values;
    }
}
