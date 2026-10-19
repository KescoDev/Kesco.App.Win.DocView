using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Интерфейс хранения разрешённых снимков работы сотрудников, атомарных изменений и завершения работы; реализуется отдельно для каждой СУБД.</summary>
public interface IWorkBatchStore
{
    /// <summary>Возвращает null при недоступности любого документа или запрошенного сотрудника; чтение не имеет побочных эффектов.</summary>
    Task<WorkBatchSnapshot?> ReadBatchAsync(int employeeId, IReadOnlyList<int> documentIds, CancellationToken token);
    /// <summary>Перепроверяет весь доступ до записи, владеет транзакцией, сохраняет существующие триггеры и откатывает ошибки до фиксации.</summary>
    /// <remarks>Null means access/target loss with no changes. No retry after an uncertain commit response.</remarks>
    Task<WorkBatchReceipt?> ApplyBatchAsync(WorkBatchRequest request, CancellationToken token);
    /// <summary>Перепроверяет все права и атомарно восстанавливает запрошенные пары; посторонние размещения и сообщения не меняются.</summary>
    Task<WorkBatchReceipt?> ReplayBatchAsync(IReadOnlyList<WorkMembershipChange> changes, CancellationToken token);
}

/// <summary>Граница приложения для размещения нескольких выбранных документов и завершения работы, вызываемая контроллером MVVM с очередью.</summary>
/// <remarks>Copies inputs before asynchronous work. Caller owns tasks; no UI context. Default deadline 30 seconds.
/// Reads reject stale cancellation; confirmed writes survive late cancellation. Logs counts and duration, never titles/messages.</remarks>
public sealed class WorkBatchService(IWorkBatchStore store, ILogger<WorkBatchService> logger, TimeSpan? timeout = null)
{
    /// <summary>Ограничивает зафиксированные наборы независимо от страниц WPF и пределов параметров поставщика.</summary>
    public const int MaximumDocuments = 1000;
    /// <summary>Читает полный ограниченный снимок; отсутствующие элементы не превращают выбор в частично исполнимый.</summary>
    public Task<WorkBatchSnapshot?> ReadAsync(int employeeId, IReadOnlyList<int> ids, CancellationToken token)
    {
        var captured = Capture(employeeId, ids);
        return RunAsync("WorkBatch.Read", captured.Length, async ct =>
        {
            var state = await store.ReadBatchAsync(employeeId, captured, ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            if (state is not null && (state.Documents.Count != captured.Length ||
                !state.Documents.Select(x => x.DocumentId).Order().SequenceEqual(captured) ||
                state.Documents.Any(x => x.EmployeeId != employeeId || x.Placements.Any(p => p.WorkItemId <= 0 || p.Folder.EmployeeId != employeeId) ||
                    x.Placements.Select(p => p.Folder).Distinct().Count() != x.Placements.Count) ||
                state.Documents.Sum(x => x.Placements.Count) > 10000 ||
                state.Documents.SelectMany(x => x.Placements).Select(x => x.WorkItemId).Distinct().Count() != state.Documents.Sum(x => x.Placements.Count) ||
                state.UnreadDocumentIds.Distinct().Count() != state.UnreadDocumentIds.Count || state.UnreadDocumentIds.Except(captured).Any()))
                throw new InvalidDataException("Invalid work batch snapshot.");
            return state;
        }, token);
    }
    /// <summary>Применяет только явные изменения папок либо после подтверждения удаляет все принадлежности с необязательным прочтением сообщений.</summary>
    public Task<WorkBatchReceipt?> ApplyAsync(WorkBatchRequest request, CancellationToken token)
    {
        var ids = Capture(request.EmployeeId, request.DocumentIds); var changes = request.Changes.ToArray();
        if (changes.Length > 256 || (long)ids.Length * changes.Length > 10000 ||
            changes.Any(x => x.Folder.EmployeeId != request.EmployeeId) || changes.Select(x => x.Folder).Distinct().Count() != changes.Length ||
            (request.EndWork && changes.Length != 0) || (!request.EndWork && request.ReadMessages))
            throw new ArgumentException("Invalid or oversized work batch.");
        var captured = request with { DocumentIds = ids, Changes = changes };
        return RunAsync("WorkBatch.Apply", ids.Length, async ct =>
        {
            var receipt = await store.ApplyBatchAsync(captured, ct).ConfigureAwait(false);
            if (receipt is not null && (receipt.Added < 0 || receipt.Removed < 0 || receipt.ReadDocuments < 0 ||
                receipt.Added > (long)ids.Length * changes.Count(x => x.Present) ||
                receipt.ReadDocuments > (request.ReadMessages ? ids.Length : 0))) throw new InvalidDataException("Invalid work batch receipt.");
            if (receipt is not null) ValidateReceipt(receipt, request.EmployeeId, ids);
            return receipt;
        }, token);
    }
    /// <summary>Повторяет полное пользовательское действие одной транзакцией; подтверждённые результаты сохраняются при поздней отмене.</summary>
    /// <remarks>Used by WorkHistory. Each pair is idempotently set to its target state; no automatic retry.</remarks>
    public Task<WorkBatchReceipt?> ReplayAsync(IReadOnlyList<WorkMembershipChange> changes, CancellationToken token)
    {
        var captured = CaptureChanges(changes);
        int employee = captured[0].Folder.EmployeeId;
        var ids = captured.Select(x => x.DocumentId).Distinct().ToArray();
        return RunAsync("WorkBatch.Replay", ids.Length, async ct =>
        {
            var receipt = await store.ReplayBatchAsync(captured, ct).ConfigureAwait(false);
            if (receipt is not null) ValidateReceipt(receipt, employee, ids);
            return receipt;
        }, token);
    }
    /// <summary>Фиксирует ограниченные уникальные переходы принадлежности до сохранения истории и выполнения поставщиком.</summary>
    internal static WorkMembershipChange[] CaptureChanges(IReadOnlyList<WorkMembershipChange> changes)
    {
        var copy = changes.ToArray();
        if (copy.Length is 0 or > 10000 || copy.Any(x => x.DocumentId <= 0 || x.Folder.EmployeeId != copy[0].Folder.EmployeeId) ||
            copy.Select(x => (x.DocumentId, x.Folder)).Distinct().Count() != copy.Length ||
            copy.Select(x => x.DocumentId).Distinct().Count() > MaximumDocuments)
            throw new ArgumentException("Invalid work history changes.");
        return copy;
    }
    private static void ValidateReceipt(WorkBatchReceipt receipt, int employee, IReadOnlyList<int> ids)
    {
        if (receipt.Added < 0 || receipt.Removed < 0 || receipt.ReadDocuments < 0 ||
            receipt.Changes.Count != (long)receipt.Added + receipt.Removed ||
            receipt.Changes.Count(x => x.Present) != receipt.Added ||
            receipt.Changes.Any(x => x.Folder.EmployeeId != employee || !ids.Contains(x.DocumentId)))
            throw new InvalidDataException("Invalid committed membership changes.");
        if (receipt.Changes.Count > 0) CaptureChanges(receipt.Changes);
    }
    private static int[] Capture(int employeeId, IReadOnlyList<int> ids)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(employeeId);
        var captured = ids.ToArray();
        if (captured.Length is 0 or > MaximumDocuments || captured.Any(x => x <= 0) || captured.Distinct().Count() != captured.Length)
            throw new ArgumentException("Invalid document selection.");
        Array.Sort(captured); return captured;
    }
    /// <summary>Управляет сроком и структурированным результатом; диагностика поставщика остаётся за границей безопасной ошибки.</summary>
    private async Task<T> RunAsync<T>(string operation, int count, Func<CancellationToken, Task<T>> action, CancellationToken token)
    {
        using var deadline = new DocView.Application.DatabaseAwareDeadline(timeout ?? TimeSpan.FromSeconds(30));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        using var scope = logger.BeginScope(new Dictionary<string, object>
        {
            ["OperationId"] = Guid.NewGuid(),
            ["Operation"] = operation,
            ["DocumentCount"] = count,
            ["Provider"] = store.GetType().Name
        });
        var watch = Stopwatch.StartNew(); string outcome = "Failed"; logger.LogInformation("Work batch started");
        try { linked.Token.ThrowIfCancellationRequested(); var value = await action(linked.Token).ConfigureAwait(false); outcome = "Completed"; return value; }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { outcome = "Cancelled"; throw; }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested) { outcome = "TimedOut"; throw new TimeoutException("Work batch deadline exceeded."); }
        catch (Exception error) { logger.LogError(error, "Work batch failed: {ExceptionType}", error.GetType().Name); throw; }
        finally { logger.LogInformation("Work batch ended: {Outcome}; elapsed {ElapsedMs} ms", outcome, watch.ElapsedMilliseconds); }
    }
}
