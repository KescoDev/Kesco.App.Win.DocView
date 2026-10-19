using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Интерфейс поиска основной таблицы только для чтения: сохранённый Found и прямое выполнение сохранённого запроса используют типизированные контексты доступа.</summary>
/// <remarks>Providers retain SID/substitution restrictions on every read. No method updates found membership,
/// saved queries, read marks or work placements. Callers await operations and own their cancellation.</remarks>
public interface ISearchResultsReader
{
    /// <summary>Читает страницу результатов по убыванию даты с разрешением равенства по идентификатору и одной строкой проверки продолжения.</summary>
    Task<FoundDocumentPage> ReadDocumentsAsync(SearchResultsContext context, PageRequest page, CancellationToken token);
    /// <summary>Перепроверяет текущую принадлежность источнику и возвращает видимую карточку метаданных либо null после потери доступа или принадлежности.</summary>
    Task<DocumentDetails?> ReadDetailsAsync(SearchResultsContext context, int documentId, CancellationToken token);
    /// <summary>Читает только разрешённые названия запросов одного владельца узла; XML загружается отложенно.</summary>
    Task<SavedQueryPage> ReadQueriesAsync(int employeeId, PageRequest page, CancellationToken token);
    /// <summary>Получает исходный XML одного разрешённого узла сохранённого запроса без выполнения.</summary>
    Task<SavedQuerySnapshot?> ReadQueryAsync(int employeeId, int queryId, CancellationToken token);
    /// <summary>Находит страницу из 100 строк для одного разрешённого имени без выдачи и перебора всего справочника.</summary>
    Task<int?> LocateQueryAsync(int employeeId, int queryId, CancellationToken token)
        => throw new NotSupportedException("Saved query location is unavailable.");
}

/// <summary>Проверяет навигацию поиска только для чтения, оставляя разбор, подтверждение и выдачу последней версии слою MVVM.</summary>
/// <remarks>Used by the main workspace's search-results controller. No UI context is required; cancellation and a
/// 30-second deadline propagate to providers. Calls may overlap; controller request slots bound them. Tasks are
/// owned/awaited by the caller, no retries or background tasks are created. Logs contain no query names/XML/content.</remarks>
public sealed class SearchResultsBrowser(ISearchResultsReader reader, ILogger<SearchResultsBrowser> logger, TimeSpan? timeout = null)
{
    /// <summary>Восстанавливает новый сохранённый узел по идентификатору ограниченным чтением поставщика; null означает отзыв доступа или удаление.</summary>
    public Task<int?> LocateQueryAsync(int employeeId, int id, CancellationToken token = default) => RunAsync("SearchResults.LocateQuery", async ct =>
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(employeeId); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);
        var result = await reader.LocateQueryAsync(employeeId, id, ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        if (result is { } offset && (offset < 0 || offset % 100 != 0)) throw new InvalidDataException("Invalid query offset.");
        return result;
    }, token);
    /// <summary>Читает ограниченную страницу и отклоняет устаревшие отменённые, чрезмерные и дублирующиеся результаты.</summary>
    public Task<FoundDocumentPage> DocumentsAsync(SearchResultsContext context, PageRequest page, CancellationToken token) => RunAsync("SearchResults.List", async ct =>
    {
        ArgumentNullException.ThrowIfNull(context); ArgumentNullException.ThrowIfNull(page);
        var result = await reader.ReadDocumentsAsync(context, page, ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        if (result.Items.Count > page.Size || result.Items.Any(x => x.DocumentId <= 0 || x.MainImageId is <= 0) ||
            result.Items.Select(x => x.DocumentId).Distinct().Count() != result.Items.Count)
            throw new InvalidDataException("Invalid search result page.");
        return result;
    }, token);
    /// <summary>Загружает зафиксированный идентификатор только в текущем типизированном источнике; null означает потерю принадлежности.</summary>
    public Task<DocumentDetails?> DetailsAsync(SearchResultsContext context, int id, CancellationToken token) => RunAsync("SearchResults.Card", async ct =>
    {
        ArgumentNullException.ThrowIfNull(context); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);
        var result = await reader.ReadDetailsAsync(context, id, ct).ConfigureAwait(false); ct.ThrowIfCancellationRequested();
        if (result is not null && result.DocumentId != id) throw new InvalidDataException("Mismatched search card.");
        return result;
    }, token);
    /// <summary>Отложенно читает дочерние сохранённые запросы; поставщик отвечает за полномочия представленных сотрудников.</summary>
    public Task<SavedQueryPage> QueriesAsync(int employeeId, PageRequest page, CancellationToken token) => RunAsync("SearchResults.Queries", async ct =>
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(employeeId);
        ArgumentNullException.ThrowIfNull(page);
        var result = await reader.ReadQueriesAsync(employeeId, page, ct).ConfigureAwait(false); ct.ThrowIfCancellationRequested();
        if (result.Items.Count > page.Size || result.Items.Any(x => x.Id <= 0) || result.Items.Select(x => x.Id).Distinct().Count() != result.Items.Count)
            throw new InvalidDataException("Invalid query page.");
        return result;
    }, token);
    /// <summary>Читает один ограниченный исходный снимок перед проверкой; отсутствие не превращается в неограниченный запрос.</summary>
    public Task<SavedQuerySnapshot?> QueryAsync(int employeeId, int id, CancellationToken token) => RunAsync("SearchResults.Query", async ct =>
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(employeeId); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);
        var result = await reader.ReadQueryAsync(employeeId, id, ct).ConfigureAwait(false); ct.ThrowIfCancellationRequested();
        if (result is not null && (result.Id != id || result.Xml.Length is < 1 or > 262144)) throw new InvalidDataException("Invalid saved-query snapshot.");
        return result;
    }, token);
    private async Task<T> RunAsync<T>(string operation, Func<CancellationToken, Task<T>> action, CancellationToken token)
    {
        using var deadline = new DocView.Application.DatabaseAwareDeadline(timeout ?? TimeSpan.FromSeconds(30));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        using var scope = logger.BeginScope(new Dictionary<string, object> { ["OperationId"] = Guid.NewGuid(), ["Operation"] = operation, ["Provider"] = reader.GetType().Name });
        var watch = Stopwatch.StartNew(); string outcome = "Failed"; logger.LogInformation("Search result read started");
        try { linked.Token.ThrowIfCancellationRequested(); var result = await action(linked.Token).ConfigureAwait(false); outcome = "Completed"; return result; }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { outcome = "Cancelled"; throw; }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested) { outcome = "TimedOut"; throw new TimeoutException("Search result read deadline exceeded."); }
        catch (Exception error) { logger.LogError(error, "Search result read failed: {ExceptionType}", error.GetType().Name); throw; }
        finally { logger.LogInformation("Search result read ended: {Outcome}; elapsed {ElapsedMs} ms", outcome, watch.ElapsedMilliseconds); }
    }
}
