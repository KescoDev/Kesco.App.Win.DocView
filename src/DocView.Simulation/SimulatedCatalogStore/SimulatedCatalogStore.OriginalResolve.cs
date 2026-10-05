using DocView.Application;
using DocView.Domain;

namespace DocView.Simulation;

public sealed partial class SimulatedCatalogStore
{
    /// <inheritdoc />
    /// <remarks>One owned in-memory gate simulates original server state. SavedAt is an explicit fixture fact;
    /// image archive dates never stand in for it. A known original filter reset changes only the document-date
    /// preference and returns an actual session; no native database or file operation occurs.</remarks>
    public async Task<CatalogResolution> ResolveOriginalAsync(int documentId, CatalogResolutionHint hint, CatalogPreferences context, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(documentId); ArgumentNullException.ThrowIfNull(hint);
        await gate.WaitAsync(token).ConfigureAwait(false);
        bool changedByResolve = false;
        try
        {
            Check(context);
            var doc = documents.SingleOrDefault(x => x.Row.DocumentId == documentId &&
                (context.CurrentOrganizationId is null || x.People.Contains(context.CurrentOrganizationId.Value)));
            if (doc is null) return new(null, "Исходный путь документа не подтверждён.");
            var current = context;
            if (context.DocumentDateFilter > 0)
            {
                if (doc.SavedAt is not { } saved) throw new CatalogAccessException(Guid.NewGuid(), false);
                if (saved < From(context.DocumentDateFilter, time.GetUtcNow().UtcDateTime))
                {
                    if (hint.CatalogPath is not null) return new(null, "Исходный фильтр даты сохранения исключает документ.");
                    current = new(context.CurrentOrganizationId, context.Grouping, context.IncludeSublevels, 0, context.ArchiveDateFilter);
                    preferences = current;
                    changedByResolve = true;
                }
            }
            var people = doc.People.Where(x => x != context.CurrentOrganizationId).ToArray();
            int person = hint.CatalogPath?.PersonId is { } preferred && (preferred == 0 ? people.Length == 0 : people.Contains(preferred))
                ? preferred : people.FirstOrDefault();
            var path = CatalogPath.Root;
            foreach (char axis in current.Order) path = path.With(axis == 'L' ? CatalogAxis.Person : CatalogAxis.Type, axis == 'L' ? person : doc.Row.TypeId);
            var ancestry = new List<int>(); var seen = new HashSet<int>(); int? next = path.TypeId;
            while (next is { } id)
            {
                if (!seen.Add(id) || ancestry.Count == 128) throw new InvalidDataException("Invalid synthetic source hierarchy.");
                var type = types.SingleOrDefault(x => x.Id == id) ?? throw new CatalogPathUnavailableException();
                ancestry.Add(id); next = type.Parent;
            }
            ancestry.Reverse(); var route = CatalogRoute.Create(path, current, ancestry);
            if (context.IncludeSublevels && hint.CatalogPath is { } oldPath && route.Contains(oldPath))
            {
                path = oldPath;
                route = Array.AsReadOnly(route.TakeWhile(x => x != oldPath).Append(oldPath).ToArray());
            }
            return new(path, null, route)
            {
                ReconciledSession = current == context ? null : new CatalogSession(1, current)
                { CurrentOrganizationCaption = Entries(LookupKind.Person).FirstOrDefault(x => x.Id == current.CurrentOrganizationId)?.Caption }
            };
        }
        catch (Exception) when (changedByResolve) { throw new CatalogAccessException(Guid.NewGuid(), true); }
        finally { gate.Release(); }
    }
}
