using DocView.Domain;

namespace DocView.Simulation;

public sealed partial class SimulatedFoundSearchStore
{
    /// <summary>Explicit operator identity for the synthetic SID-owned Found root.</summary>
    internal int OperatorId => currentEmployeeId;

    /// <summary>Reads one source-ordered page without publishing a replacement found set.</summary>
    /// <remarks>The caller has already checked the saved-query owner/snapshot. Null criteria means the
    /// current operator's persisted Found. Gate serializes membership snapshots against found writes.</remarks>
    internal async Task<FoundDocumentPage> ReadResultsAsync(FoundCriteriaSearch? criteria, PageRequest page, CancellationToken token)
    {
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var matches = criteria is null ? found : MatchCriteria(criteria, token);
            var rows = matches.Select(id => documents[id]).OrderByDescending(x => x.DocumentDate)
                .ThenByDescending(x => x.DocumentId).Skip(page.Offset).Take(page.Size + 1)
                .Select(DisplayRow).ToArray();
            token.ThrowIfCancellationRequested();
            return new(rows.Take(page.Size).ToArray(), rows.Length > page.Size);
        }
        finally { gate.Release(); }
    }

    /// <summary>Rechecks a selected result without treating its identity as a Work membership.</summary>
    internal async Task<FoundDocument?> ReadResultAsync(FoundCriteriaSearch? criteria, int id, CancellationToken token)
    {
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var matches = criteria is null ? found : MatchCriteria(criteria, token);
            token.ThrowIfCancellationRequested();
            return matches.Contains(id) ? DisplayRow(documents[id]) : null;
        }
        finally { gate.Release(); }
    }

    /// <summary>Keeps the source title fallback and the same explicit description used by search predicates.</summary>
    private FoundDocument DisplayRow(FoundDocument document) => document with
    {
        Title = document.Title.TrimEnd(' ').Length == 0 ? document.TypeName : document.Title,
        Description = descriptions.GetValueOrDefault(document.DocumentId) ?? document.Description
    };
}
