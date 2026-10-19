using DocView.Application;
using DocView.Domain;

namespace DocView.Simulation;

/// <summary>Стенд сохранённых запросов текущего оператора с атомарными проверками снимков и ограниченными страницами только имён.</summary>
/// <remarks>One asynchronous semaphore serializes reads/writes for this application-lifetime adapter.
/// Cancellation is checked before committing a replacement dictionary; no production collation/encoding is
/// simulated. Optional representability policy provides explicit DIV-029 fixtures. No database is modified.</remarks>
public sealed class SimulatedSavedQueryStore : ISavedQueryStore, IDisposable
{
    // Protects the complete query dictionary and identity allocator as a single atomic state.
    private readonly SemaphoreSlim gate = new(1, 1);
    private Dictionary<int, SavedQuerySnapshot> queries;
    private int nextId;
    private readonly Func<string, bool> representable;
    /// <summary>Копирует явно разрешённые тестовые данные оператора; по умолчанию пуст и не выводит имена рабочих запросов.</summary>
    public SimulatedSavedQueryStore(IEnumerable<SavedQuerySnapshot>? initial = null, Func<string, bool>? representable = null)
    {
        queries = (initial ?? []).ToDictionary(x => x.Id);
        foreach (var row in queries.Values) _ = new SavedQueryWrite(row.Name, row.Xml, row);
        nextId = queries.Count == 0 ? 0 : queries.Keys.Max();
        this.representable = representable ?? (_ => true);
    }
    /// <inheritdoc />
    public Task<SavedQueryPage> ListAsync(PageRequest page, CancellationToken token) => Locked(() =>
    {
        var rows = queries.Values.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.Id)
            .Skip(page.Offset).Take(page.Size + 1).Select(x => new SavedQuerySummary(x.Id, x.Name)).ToArray();
        return new SavedQueryPage(rows.Take(page.Size).ToArray(), rows.Length > page.Size);
    }, token);
    /// <summary>Поиск позиции идентификатора в имитаторе с тем же порядком, что ListAsync, без передачи предыдущих страниц.</summary>
    public Task<int?> LocateAsync(int id, CancellationToken token) => Locked(() =>
    {
        int index = 0;
        foreach (var query in queries.Values.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.Id))
        { if (query.Id == id) return (int?)(index / 100 * 100); index++; }
        return null;
    }, token);
    /// <inheritdoc />
    public Task<SavedQuerySnapshot?> ReadAsync(int id, CancellationToken token) => Locked(() => queries.GetValueOrDefault(id), token);
    /// <inheritdoc />
    public Task<SavedQueryReceipt> SaveAsync(SavedQueryWrite request, CancellationToken token) => Locked<SavedQueryReceipt>(() =>
    {
        if (!representable(request.Name) || !representable(request.Xml)) return new(SavedQueryOutcome.EncodingUnsupported);
        if (request.Source is { } source)
        {
            if (!queries.TryGetValue(source.Id, out var actual)) return new(SavedQueryOutcome.Missing);
            if (actual != source) return new(SavedQueryOutcome.Changed);
        }
        var conflicts = queries.Values.Where(x => x.Id != request.Source?.Id &&
            StringComparer.OrdinalIgnoreCase.Equals(x.Name.TrimEnd(' '), request.Name.TrimEnd(' '))).Take(2).ToArray();
        if (conflicts.Length > 1) return new(SavedQueryOutcome.AmbiguousName);
        var conflict = conflicts.SingleOrDefault();
        if (conflict is not null && request.ConfirmedConflict?.Id != conflict.Id)
            return new(SavedQueryOutcome.NameConflict, Conflict: conflict);
        if (conflict != request.ConfirmedConflict) return new(SavedQueryOutcome.Changed);
        int id = request.Source?.Id ?? checked(nextId + 1);
        var replacement = new Dictionary<int, SavedQuerySnapshot>(queries);
        if (conflict is not null) replacement.Remove(conflict.Id);
        replacement[id] = new(id, request.Name, request.Xml);
        token.ThrowIfCancellationRequested(); queries = replacement; nextId = Math.Max(nextId, id);
        return new(SavedQueryOutcome.Completed, id);
    }, token);
    /// <inheritdoc />
    public Task<SavedQueryReceipt> DeleteAsync(SavedQuerySnapshot expected, CancellationToken token) => Locked<SavedQueryReceipt>(() =>
    {
        if (!queries.TryGetValue(expected.Id, out var actual)) return new(SavedQueryOutcome.Missing);
        if (actual != expected) return new(SavedQueryOutcome.Changed);
        var replacement = new Dictionary<int, SavedQuerySnapshot>(queries); replacement.Remove(expected.Id);
        token.ThrowIfCancellationRequested(); queries = replacement;
        return new(SavedQueryOutcome.Completed, expected.Id);
    }, token);
    /// <summary>Управляет захватом и освобождением семафора; вызывающая сторона ожидает каждую операцию, включая отменённых ожидающих.</summary>
    private async Task<T> Locked<T>(Func<T> operation, CancellationToken token)
    {
        await gate.WaitAsync(token).ConfigureAwait(false);
        try { token.ThrowIfCancellationRequested(); return operation(); }
        finally { gate.Release(); }
    }
    /// <summary>Сборка зависимостей освобождает после завершения команд всех контроллеров окон.</summary>
    public void Dispose() => gate.Dispose();
}
