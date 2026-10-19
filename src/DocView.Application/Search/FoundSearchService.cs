using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Сохранение списка найденного для текущего пользователя независимо от СУБД и средств интерфейса.</summary>
public interface IFoundSearchStore
{
    /// <summary>Атомарно применяет разрешённые совпадения к собственному результату вызывающей стороны. Null означает отсутствие единственного текущего оператора.</summary>
    /// <remarks>Provider rechecks identity/document access. Cancellation before commit rolls back; after commit the
    /// confirmed receipt wins. Uncertain writes require a read before any explicit retry. No automatic retry.</remarks>
    Task<FoundSearchReceipt?> SearchAsync(FoundIdSearch request, CancellationToken token);
    /// <summary>Атомарно применяет уже проверенный типизированный запрос AND; неограниченные запросы требуют подтверждения вызывающей стороны.</summary>
    Task<FoundSearchReceipt?> SearchCriteriaAsync(FoundCriteriaSearch request, CancellationToken token);
    /// <summary>Возвращает только текущие видимые найденные документы в пределах запрошенной страницы; прочтение не меняет.</summary>
    Task<FoundDocumentPage> ReadAsync(PageRequest page, CancellationToken token);
}

/// <summary>Необязательный интерфейс изменения принадлежности найденному текущего оператора, независимый от удаления документов и критериев поиска.</summary>
public interface IFoundResultEditor
{
    /// <summary>Атомарно удаляет один зафиксированный идентификатор документа из найденного оператора; отсутствие не вызывает изменений.</summary>
    /// <remarks>Rechecks identity/access inside the transaction. Never deletes the document, work membership or a saved query.</remarks>
    Task<FoundSearchReceipt?> RemoveAsync(int documentId, CancellationToken token);
}

/// <summary>Безопасная ошибка сохранения поиска; интерфейс обязан выполнить сверку до предложения следующего изменения.</summary>
public sealed class FoundSearchException(Guid operationId, bool commitOutcomeUnknown)
    : Exception("Не удалось обновить найденные документы. Обновите результаты.")
{
    /// <summary>Связь с централизованной диагностикой БД без SQL и сведений о соединении.</summary>
    public Guid OperationId { get; } = operationId;
    /// <summary>Признак возможной уже состоявшейся фиксации БД несмотря на ошибку ответа.</summary>
    public bool CommitOutcomeUnknown { get; } = commitOutcomeUnknown;
}

/// <summary>Отсутствующая проверенная возможность интеграции, обнаруженная до изменения найденного; не считается пустым результатом.</summary>
public sealed class FoundSearchDependencyException : Exception
{
    /// <summary>Сообщает о недоступной прежней иерархии сотрудников без раскрытия SQL поставщика и данных соединения.</summary>
    public FoundSearchDependencyException() : base("Поиск сообщений от руководителей/подчинённых недоступен: исходная иерархия сотрудников отсутствует или недоступна.") { }
}

/// <summary>Операция поиска и действий над множествами для контроллера найденного и проверок контрактов без интерфейса.</summary>
/// <remarks>Caller owns and serializes mutations. No UI context; cancellation and a 30-second dependency deadline
/// propagate to the provider. Committed receipts are retained even if cancellation arrives after commit.
/// Only safe operation IDs/counts/types and duration are logged; no criteria or document titles.</remarks>
public sealed class FoundSearchService(IFoundSearchStore store, ILogger<FoundSearchService> logger, TimeSpan? timeout = null)
{
    /// <summary>Признак поддержки выбранным поставщиком прежнего удаления одной строки из найденного.</summary>
    public bool SupportsRemoval => store is IFoundResultEditor;
    /// <summary>Удаляет один положительный зафиксированный идентификатор с тем же наблюдаемым сроком и контрактом подтверждённой квитанции, что у поиска.</summary>
    public Task<FoundSearchReceipt?> RemoveAsync(int documentId, CancellationToken token)
    {
        if (documentId <= 0) throw new ArgumentOutOfRangeException(nameof(documentId));
        if (store is not IFoundResultEditor editor) throw new NotSupportedException("Found removal is unavailable.");
        return RunAsync("Found.Remove", async ct =>
        {
            var receipt = await editor.RemoveAsync(documentId, ct).ConfigureAwait(false);
            ValidateReceipt(receipt); return receipt;
        }, token);
    }
    /// <summary>Применяет зафиксированный типизированный критерий и проверяет подтверждённую квитанцию без повторения.</summary>
    public Task<FoundSearchReceipt?> SearchAsync(FoundIdSearch request, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request);
        return RunAsync("Found.Search", async ct =>
        {
            var result = await store.SearchAsync(request, ct).ConfigureAwait(false);
            ValidateReceipt(result);
            return result;
        }, token);
    }
    /// <summary>Выполняет зафиксированные проверенные критерии с теми же сроком, транзакцией и квитанцией, что у поиска по идентификатору.</summary>
    public Task<FoundSearchReceipt?> SearchCriteriaAsync(FoundCriteriaSearch request, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request);
        return RunAsync("Found.SearchCriteria", async ct =>
        {
            var result = await store.SearchCriteriaAsync(request, ct).ConfigureAwait(false);
            ValidateReceipt(result);
            return result;
        }, token);
    }
    /// <summary>Проверяет зафиксированные количества и отмечает согласованное расхождение, не отбрасывая подтверждённый прежний результат.</summary>
    private void ValidateReceipt(FoundSearchReceipt? result)
    {
        if (result is null) return;
        if (result.Count < 0 || result.MissingContentCount < 0 || result.MissingContentCount > result.Count ||
            result.SignatureWithoutFormCount < 0 || result.SignatureWithoutFormCount > result.Count)
            throw new InvalidDataException("Invalid found count.");
        if (result.MissingContentCount > 0)
            logger.LogError("Document content integrity violation in found results: {MissingContentCount} of {Count}", result.MissingContentCount, result.Count);
        if (result.SignatureWithoutFormCount > 0)
            logger.LogError("Completion signature without electronic form in found results: {SignatureWithoutFormCount} of {Count}", result.SignatureWithoutFormCount, result.Count);
    }

    /// <summary>Читает ограниченную страницу и отклоняет отменённые, чрезмерные и дублирующиеся результаты поставщика.</summary>
    public Task<FoundDocumentPage> ReadAsync(PageRequest page, CancellationToken token) => RunAsync("Found.Read", async ct =>
    {
        var result = await store.ReadAsync(page, ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        if (result.Items.Count > page.Size || result.Items.Any(x => x.DocumentId <= 0) ||
            result.Items.Select(x => x.DocumentId).Distinct().Count() != result.Items.Count)
            throw new InvalidDataException("Invalid found page.");
        return result;
    }, token);

    /// <summary>Управляет сроком зависимости и записывает безопасный окончательный результат; изменение не повторяет.</summary>
    private async Task<T> RunAsync<T>(string operation, Func<CancellationToken, Task<T>> action, CancellationToken token)
    {
        using var deadline = new DocView.Application.DatabaseAwareDeadline(timeout ?? TimeSpan.FromSeconds(30));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        using var scope = logger.BeginScope(new Dictionary<string, object> { ["OperationId"] = Guid.NewGuid(), ["Operation"] = operation, ["Provider"] = store.GetType().Name });
        var watch = Stopwatch.StartNew(); string outcome = "Failed"; logger.LogInformation("Found operation started");
        try { linked.Token.ThrowIfCancellationRequested(); var result = await action(linked.Token).ConfigureAwait(false); outcome = "Completed"; return result; }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { outcome = "Cancelled"; throw; }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested) { outcome = "TimedOut"; throw new TimeoutException("Found search deadline exceeded."); }
        catch (Exception error) { logger.LogError(error,"Found operation failed: {ExceptionType}", error.GetType().Name); throw; }
        finally { logger.LogInformation("Found operation ended: {Outcome}; elapsed {ElapsedMs} ms", outcome, watch.ElapsedMilliseconds); }
    }
}
