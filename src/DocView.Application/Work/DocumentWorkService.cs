using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Независимые от БД разрешённый поиск документа, чтение размещений и идемпотентная вставка в разрешённую папку.</summary>
public interface IDocumentWorkStore
{
    /// <summary>Возвращает размещения текущего сотрудника либо null для отсутствующих и недоступных документов и подставного сотрудника.</summary>
    Task<DocumentWorkState?> ReadAsync(int documentId, int employeeId, CancellationToken cancellationToken);
    /// <summary>Атомарно добавляет одну принадлежность, перепроверяя текущие личность, документ и папку и упорядочивая дублирующие вставки. Null означает недоступность.</summary>
    /// <remarks>Provider owns connection/transaction. Preserve existing memberships, archive data and trigger effects; no implicit retry.</remarks>
    Task<WorkPlacementReceipt?> AddAsync(int documentId, WorkFolderKey destination, CancellationToken cancellationToken);
}

/// <summary>Безопасная ошибка поставщика размещений; исходные SQL, сообщения драйвера и данные соединения не пересекают границу.</summary>
public sealed class DocumentWorkException(string diagnosticReference) : Exception("Не удалось выполнить операцию с документом. Обновите данные.")
{
    /// <summary>Непрозрачная ссылка на структурированную диагностику, подходящая для интерфейса.</summary>
    public string DiagnosticReference { get; } = diagnosticReference;
}

/// <summary>Операции DocumentWorkViewModel: поиск по идентификатору, чтение размещений и добавление документа в разрешённую работу зафиксированного сотрудника.</summary>
/// <remarks>
/// Caller owns/awaits tasks. No UI context; cancellation/deadline propagate to the provider, default 30 seconds.
/// Reads reject late cancellation; committed writes survive it. No automatic retry after an uncertain response.
/// Logs non-sensitive IDs, outcome and duration; no document names/content. Authorizations are rechecked by the provider.
/// </remarks>
public sealed class DocumentWorkService(IDocumentWorkStore store, ILogger<DocumentWorkService> logger, TimeSpan? timeout = null)
{
    /// <summary>Читает разрешённый документ независимо от существования принадлежности рабочему списку.</summary>
    public Task<DocumentWorkState?> ReadAsync(int documentId, int employeeId, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(documentId); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(employeeId);
        return RunAsync("DocumentWork.Read", documentId, async cancellation =>
        {
            var state = await store.ReadAsync(documentId, employeeId, cancellation).ConfigureAwait(false);
            cancellation.ThrowIfCancellationRequested();
            if (state is not null && (state.DocumentId != documentId || state.EmployeeId != employeeId || state.Placements.Count > 10000 ||
                state.Placements.Any(x => x.WorkItemId <= 0 || x.Folder.EmployeeId != employeeId) ||
                state.Placements.Select(x => x.WorkItemId).Distinct().Count() != state.Placements.Count ||
                state.Placements.Select(x => x.Folder).Distinct().Count() != state.Placements.Count))
                throw new InvalidDataException("Invalid document placement snapshot.");
            return state;
        }, token);
    }
    /// <summary>Добавляет одну принадлежность и проверяет зафиксированный идентификатор; повторная вставка существующей принадлежности не меняет данные.</summary>
    public Task<WorkPlacementReceipt?> AddAsync(int documentId, WorkFolderKey destination, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(documentId);
        return RunAsync("DocumentWork.Add", documentId, async cancellation =>
        {
            var receipt = await store.AddAsync(documentId, destination, cancellation).ConfigureAwait(false);
            if (receipt is not null && (receipt.DocumentId != documentId || receipt.Placement.Folder != destination || receipt.Placement.WorkItemId <= 0))
                throw new InvalidDataException("Invalid committed work placement.");
            return receipt;
        }, token);
    }
    /// <summary>Управляет единым сроком и наблюдает ошибки без журналирования закрытых сообщений поставщика.</summary>
    private async Task<T> RunAsync<T>(string operation, int documentId, Func<CancellationToken, Task<T>> action, CancellationToken token)
    {
        using var deadline = new DocView.Application.DatabaseAwareDeadline(timeout ?? TimeSpan.FromSeconds(30));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        using var scope = logger.BeginScope(new Dictionary<string, object>
        {
            ["OperationId"] = Guid.NewGuid(),
            ["Operation"] = operation,
            ["DocumentId"] = documentId,
            ["Provider"] = store.GetType().Name
        });
        var watch = Stopwatch.StartNew(); string outcome = "Failed"; logger.LogInformation("Document work operation started");
        try { linked.Token.ThrowIfCancellationRequested(); var result = await action(linked.Token).ConfigureAwait(false); outcome = "Completed"; return result; }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { outcome = "Cancelled"; throw; }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested) { outcome = "TimedOut"; throw new TimeoutException("Document work deadline exceeded."); }
        catch (Exception error) { logger.LogError(error, "Document work failed: {ExceptionType}", error.GetType().Name); throw; }
        finally { logger.LogInformation("Document work ended: {Outcome}; elapsed {ElapsedMs} ms", outcome, watch.ElapsedMilliseconds); }
    }
}
