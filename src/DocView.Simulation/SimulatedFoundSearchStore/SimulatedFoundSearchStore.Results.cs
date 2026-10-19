using DocView.Domain;

namespace DocView.Simulation;

public sealed partial class SimulatedFoundSearchStore
{
    /// <summary>Явная личность оператора искусственного корня Found, принадлежащего SID.</summary>
    internal int OperatorId => currentEmployeeId;

    /// <summary>Читает одну страницу в исходном порядке без публикации заменяющего найденного.</summary>
    /// <remarks>The caller has already checked the saved-query owner/snapshot. Null criteria means the
    /// current operator's persisted Found. Gate serializes membership snapshots against found writes.</remarks>
    internal async Task<FoundDocumentPage> ReadResultsAsync(FoundCriteriaSearch? criteria, PageRequest page, CancellationToken token)
    {
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var matches = criteria is null ? found : MatchCriteria(criteria, token);
            var rows = SimulatedDocumentOrder.Found(matches.Select(id => DisplayRow(documents[id])),page.Sort)
                .Skip(page.Offset).Take(page.Size + 1).ToArray();
            token.ThrowIfCancellationRequested();
            return new(rows.Take(page.Size).ToArray(), rows.Length > page.Size);
        }
        finally { gate.Release(); }
    }

    /// <summary>Перепроверяет выбранный результат без признания идентификатора принадлежностью Work.</summary>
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

    /// <summary>Сохраняет исходную подстановку заголовка и то же явное описание, которое используют поисковые условия.</summary>
    private FoundDocument DisplayRow(FoundDocument document) => document with
    {
        Title = document.Title.TrimEnd(' ').Length == 0 ? document.TypeName : document.Title,
        Description = descriptions.GetValueOrDefault(document.DocumentId) ?? document.Description
    };
}
