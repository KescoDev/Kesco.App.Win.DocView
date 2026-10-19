using DocView.Application;
using DocView.Domain;

namespace DocView.Simulation;

/// <summary>Навигация поиска стенда только для чтения поверх существующего механизма критериев и явных хранилищ запросов владельцев.</summary>
/// <remarks>Composition owns all borrowed stores; this adapter copies only metadata fixtures and owner mapping.
/// A represented query owner must be explicitly supplied. Found remains restricted to the engine's operator.
/// Calls propagate cancellation without retries or background tasks. Query XML is rechecked before each read;
/// these separate in-memory snapshots emulate membership, not SQL transaction/isolation or production grants.</remarks>
public sealed class SimulatedSearchResultsReader : ISearchResultsReader
{
    private readonly SimulatedFoundSearchStore found;
    private readonly IReadOnlyDictionary<int, ISavedQueryStore> queries;
    private readonly IReadOnlyDictionary<int, DocumentDetails> metadata;

    /// <summary>Копирует явные сведения карточек стенда; отсутствие метаданных является ошибкой тестовых данных, а не выдуманным документом.</summary>
    public SimulatedSearchResultsReader(SimulatedFoundSearchStore found,
        IReadOnlyDictionary<int, ISavedQueryStore> queryOwners, IEnumerable<DocumentDetails> metadata)
    {
        this.found = found;
        queries = queryOwners.ToDictionary(x => x.Key, x => x.Value);
        this.metadata = metadata.ToDictionary(x => x.DocumentId);
    }

    /// <inheritdoc />
    public async Task<FoundDocumentPage> ReadDocumentsAsync(SearchResultsContext context, PageRequest page, CancellationToken token)
    {
        if (!await IsCurrentAsync(context, token).ConfigureAwait(false)) return new([], false);
        return await found.ReadResultsAsync(Query(context), page, token).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<DocumentDetails?> ReadDetailsAsync(SearchResultsContext context, int documentId, CancellationToken token)
    {
        if (!await IsCurrentAsync(context, token).ConfigureAwait(false)) return null;
        var row = await found.ReadResultAsync(Query(context), documentId, token).ConfigureAwait(false);
        if (row is null) return null;
        if (!metadata.TryGetValue(documentId, out var card)) throw new InvalidOperationException("Missing synthetic search card metadata.");
        return card with { Title = row.Title, TypeName = row.TypeName, Number = row.Number,
            DocumentDate = row.DocumentDate, Description = row.Description, MainImageId = row.MainImageId };
    }

    /// <inheritdoc />
    public Task<SavedQueryPage> ReadQueriesAsync(int employeeId, PageRequest page, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return queries.TryGetValue(employeeId, out var source) ? source.ListAsync(page, token) : Task.FromResult(new SavedQueryPage([], false));
    }

    /// <inheritdoc />
    public Task<SavedQuerySnapshot?> ReadQueryAsync(int employeeId, int queryId, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return queries.TryGetValue(employeeId, out var source) ? source.ReadAsync(queryId, token) : Task.FromResult<SavedQuerySnapshot?>(null);
    }
    /// <inheritdoc />
    public Task<int?> LocateQueryAsync(int employeeId, int queryId, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return queries.TryGetValue(employeeId, out var store) && store is SimulatedSavedQueryStore simulated
            ? simulated.LocateAsync(queryId, token) : Task.FromResult<int?>(null);
    }

    /// <summary>Идентичности владельца недостаточно: сохранённый XML должен совпадать с точным проверенным источником.</summary>
    private async Task<bool> IsCurrentAsync(SearchResultsContext context, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (context is SearchLinkedPreviewContext related)
            return related.EmployeeId == found.OperatorId &&
                await found.ReadResultAsync(related.Origin.Query, related.SourceDocumentId, token).ConfigureAwait(false) is not null;
        if (context is FoundDocumentContext or AdHocQueryDocumentContext) return context.EmployeeId == found.OperatorId;
        if (context is not SavedQueryDocumentContext saved) throw new ArgumentException("Unknown search context.");
        var current = await ReadQueryAsync(saved.EmployeeId, saved.Snapshot.Id, token).ConfigureAwait(false);
        return current is not null && StringComparer.Ordinal.Equals(current.Xml, saved.Snapshot.Xml);
    }
    private static FoundCriteriaSearch? Query(SearchResultsContext context) => context switch
    {
        FoundDocumentContext => null, SavedQueryDocumentContext saved => saved.Query, AdHocQueryDocumentContext direct => direct.Query,
        SearchLinkedPreviewContext related => new([new DocumentIdsCriterion([related.TargetDocumentId]),
            new DocumentRelationCriterion(related.SourceDocumentId, bases: related.Direction == CatalogLinkDirection.Bases,
                results: related.Direction == CatalogLinkDirection.Results)], FoundSearchMode.Replace),
        _ => throw new ArgumentException("Unknown search context.")
    };
}
