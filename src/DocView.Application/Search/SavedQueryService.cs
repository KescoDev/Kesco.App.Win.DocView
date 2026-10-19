using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Интерфейс хранения запросов текущего оператора с исходными независимыми командами сохранения, переименования и удаления.</summary>
public interface ISavedQueryStore
{
    /// <summary>Читает только названия в порядке имени и идентификатора с ограниченной дополнительной строкой проверки продолжения.</summary>
    Task<SavedQueryPage> ListAsync(PageRequest page, CancellationToken token);
    /// <summary>Читает исходный ограниченный XML одного разрешённого запроса; null означает недоступность или отсутствие.</summary>
    Task<SavedQuerySnapshot?> ReadAsync(int id, CancellationToken token);
    /// <summary>Сохраняет исходные наборы столбцов сохранения и переименования и порядок конфликтов; частичные последствия требуют сверки, а не повторов.</summary>
    Task<SavedQueryReceipt> SaveAsync(SavedQueryWrite request, CancellationToken token);
    /// <summary>Удаляет только неизменный разрешённый снимок; документы и найденные результаты не удаляет.</summary>
    Task<SavedQueryReceipt> DeleteAsync(SavedQuerySnapshot expected, CancellationToken token);
}

/// <summary>Безопасная ошибка сохранения запросов без SQL, имён, XML и подробностей соединения.</summary>
public sealed class SavedQueryException(Guid operationId, bool commitOutcomeUnknown,
    SavedQueryConfirmedSteps confirmedSteps = SavedQueryConfirmedSteps.None, int? confirmedSourceId = null)
    : Exception("Не удалось выполнить операцию с сохранённым запросом. Обновите список перед повтором.")
{
    /// <summary>Связь с диагностикой DataAccess.</summary>
    public Guid OperationId { get; } = operationId;
    /// <summary>Ошибка ответа возможна после фиксации записи; требуется сверка чтением.</summary>
    public bool CommitOutcomeUnknown { get; } = commitOutcomeUnknown;
    /// <summary>Ранее отдельно завершённые команды; последующая ошибка не откатывает их.</summary>
    public SavedQueryConfirmedSteps ConfirmedSteps { get; } = confirmedSteps;
    /// <summary>Фактический исходный идентификатор только после наблюдаемого завершения исходного сохранения или переименования; новый идентификатор не угадывается.</summary>
    public int? ConfirmedSourceId { get; } = confirmedSourceId;
}

/// <summary>Отменённая реальная операция сохранённого запроса с удержанием ранних последствий и возможной неопределённости отправки.</summary>
/// <remarks>No names/XML/provider messages. The caller must refresh instead of retrying or claiming rollback.</remarks>
public sealed class SavedQueryCanceledException(Guid operationId, bool outcomeUnknown, SavedQueryConfirmedSteps confirmedSteps,
    int? confirmedSourceId, CancellationToken token) : OperationCanceledException("Saved-query operation was cancelled; refresh required.", token)
{
    /// <summary>Безопасная ссылка связи отменённой операции.</summary>
    public Guid OperationId { get; } = operationId;
    /// <summary>Отправленное независимое изменение могло завершиться.</summary>
    public bool OutcomeUnknown { get; } = outcomeUnknown;
    /// <summary>Подтверждённые ранние изменения сохраняются при отмене следующего шага.</summary>
    public SavedQueryConfirmedSteps ConfirmedSteps { get; } = confirmedSteps;
    /// <summary>Фактический наблюдаемый исходный идентификатор, если исходная команда завершилась до отмены.</summary>
    public int? ConfirmedSourceId { get; } = confirmedSourceId;
}

/// <summary>Операции сохранения, загрузки, переименования и удаления; интерфейс отвечает за сериализацию и явное подтверждение перезаписи.</summary>
/// <remarks>Captures no WPF context. One active call and sixteen waiting share a 30-second queue/dependency deadline, propagated cancellation
/// and safe timing logs. The caller awaits tasks and reconciles after uncertain writes. Raw source XML is retained.</remarks>
public sealed class SavedQueryService(ISavedQueryStore store, ILegacySearchXmlAdapter adapter, ILogger<SavedQueryService> logger)
{
    // Serializes this session's saved-query commands in bounded async ownership, replacing client employee-row locks.
    private readonly SemaphoreSlim gate = new(1, 1);
    private int waiting;
    /// <summary>Отложенно читает названия; отклоняет чрезмерные и дублирующиеся страницы до передачи интерфейсу.</summary>
    public Task<SavedQueryPage> ListAsync(PageRequest page, CancellationToken token) => Run("SavedQuery.List", async ct =>
    {
        var result = await store.ListAsync(page, ct).ConfigureAwait(false); ct.ThrowIfCancellationRequested();
        if (result.Items.Count > page.Size || result.Items.Any(x => x.Id <= 0 || x.Name.Length > 300) || result.Items.Select(x => x.Id).Distinct().Count() != result.Items.Count)
            throw new InvalidDataException("Invalid saved-query page.");
        return result;
    }, token);
    /// <summary>Получает исходный XML выбранного запроса без исправления и автоматического выполнения.</summary>
    public Task<SavedQuerySnapshot?> ReadAsync(int id, CancellationToken token)
    {
        if (id <= 0) throw new ArgumentOutOfRangeException(nameof(id));
        return Run("SavedQuery.Read", async ct =>
        {
            var result = await store.ReadAsync(id, ct).ConfigureAwait(false); ct.ThrowIfCancellationRequested();
            if (result is not null && (result.Id != id || result.Xml.Length > 262144 || result.Name.Length > 300))
                throw new InvalidDataException("Saved query exceeds supported editor capacity.");
            return result;
        }, token);
    }
    /// <summary>Проверяет ограниченную XML-оболочку вне потока интерфейса; доступные для проверки ошибки критериев не мешают сохранить запрос.</summary>
    public Task<SavedQueryReceipt> SaveAsync(SavedQueryWrite request, CancellationToken token) => Run("SavedQuery.Save", async ct =>
    {
        if (!request.RenameOnly)
        {
            var normalized = await Task.Run(() => adapter.Normalize(request.Xml), ct).ConfigureAwait(false);
            if (!normalized.ParsedOptions) throw new ArgumentException("XML запроса невалиден: исправьте его структуру перед сохранением.");
        }
        return ValidateReceipt(await store.SaveAsync(request, ct).ConfigureAwait(false));
    }, token);
    /// <summary>Удаляет явно подтверждённый зафиксированный снимок без повторения и изменения его прежних результатов.</summary>
    public Task<SavedQueryReceipt> DeleteAsync(SavedQuerySnapshot expected, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(expected);
        if (expected.Id <= 0 || expected.Xml.Length > 262144) throw new ArgumentException("Invalid saved query.");
        return Run("SavedQuery.Delete", async ct => ValidateReceipt(await store.DeleteAsync(expected, ct).ConfigureAwait(false)), token);
    }
    /// <summary>Отклоняет неверные квитанции поставщика до принятия зафиксированного идентификатора и снимка перезаписи.</summary>
    private static SavedQueryReceipt ValidateReceipt(SavedQueryReceipt receipt)
    {
        if (!Enum.IsDefined(receipt.Outcome) || receipt.Outcome == SavedQueryOutcome.Completed && receipt.Id is not > 0 ||
            receipt.Outcome == SavedQueryOutcome.NameConflict && receipt.Conflict is null ||
            receipt.Outcome != SavedQueryOutcome.NameConflict && receipt.Conflict is not null)
            throw new InvalidDataException("Invalid saved-query receipt.");
        if (receipt.Conflict is { } conflict) _ = new SavedQueryWrite(conflict.Name, conflict.Xml, conflict);
        return receipt;
    }
    /// <summary>Управляет сроком и наблюдает ошибки и отмену, записывая только идентификатор и тип операции и длительность.</summary>
    private async Task<T> Run<T>(string operation, Func<CancellationToken, Task<T>> action, CancellationToken token)
    {
        if (Interlocked.Increment(ref waiting) > 17)
        { Interlocked.Decrement(ref waiting); throw new SavedQueryException(Guid.NewGuid(), false); }
        bool entered = false;
        using var deadline = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromSeconds(30));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        IDisposable? scope = null; var watch = Stopwatch.StartNew(); string outcome = "Failed";
        try
        {
            try { scope = logger.BeginScope(new Dictionary<string, object> { ["OperationId"] = Guid.NewGuid(), ["Operation"] = operation, ["Provider"] = store.GetType().Name }); } catch { }
            await gate.WaitAsync(linked.Token).ConfigureAwait(false); entered = true;
            try { logger.LogInformation("Saved-query operation started"); } catch { }
            var result = await action(linked.Token).ConfigureAwait(false); outcome = "Completed"; return result;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { outcome = "Cancelled"; throw; }
        catch (SavedQueryCanceledException error) when (deadline.IsCancellationRequested)
        { outcome = "TimedOut"; throw new SavedQueryException(error.OperationId, error.OutcomeUnknown, error.ConfirmedSteps, error.ConfirmedSourceId); }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested) { outcome = "TimedOut"; throw new TimeoutException("Saved-query deadline exceeded."); }
        catch (Exception error) { try { logger.LogError(error, "Saved-query operation failed: {ExceptionType}", error.GetType().Name); } catch { } throw; }
        finally
        {
            if (entered) gate.Release(); Interlocked.Decrement(ref waiting);
            try { logger.LogInformation("Saved-query operation ended: {Outcome}; elapsed {ElapsedMs} ms", outcome, watch.ElapsedMilliseconds); } catch { }
            try { scope?.Dispose(); } catch { }
        }
    }
}
