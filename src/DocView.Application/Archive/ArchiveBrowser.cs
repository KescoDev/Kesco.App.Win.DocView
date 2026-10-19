using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Управляет чтением рабочих областей, рабочего списка и карточки метаданных по запросам модели представления архива.</summary>
/// <remarks>
/// No writes or transaction spanning requests. Can run on any context; never requires a UI dispatcher.
/// The caller owns/awaits each Task and supplies cancellation. A deadline also cancels provider work.
/// Does not retry implicitly. Logs correlation, outcome and duration without titles, contents or connection strings.
/// </remarks>
public sealed class ArchiveBrowser(IArchiveReader reader, ILogger<ArchiveBrowser> logger, TimeSpan? timeout = null, IManagementDiagnostics? management = null)
{
    private readonly TimeSpan deadline = timeout ?? TimeSpan.FromSeconds(30);

    /// <summary>Загружает и проверяет разрешённый снимок навигации до передачи в интерфейс.</summary>
    public Task<ArchiveWorkspace> LoadWorkspaceAsync(CancellationToken cancellationToken) => RunAsync("Workspace", async token =>
    {
        var workspace = await reader.GetWorkspaceAsync(token).ConfigureAwait(false);
        WorkspaceRules.Validate(workspace);
        return workspace;
    }, cancellationToken);

    /// <summary>Загружает одну страницу папки; поставщик обязан проверять видимость строк даже при подставном идентификаторе папки.</summary>
    public Task<DocumentPage> LoadDocumentsAsync(WorkFolderKey folder, PageRequest page, CancellationToken cancellationToken) =>
        RunAsync("WorkDocuments", async token =>
        {
            var result = await reader.GetDocumentsAsync(folder, page, token).ConfigureAwait(false);
            if (result.Items.Count > page.Size || result.Items.Select(x => x.WorkItemId).Distinct().Count() != result.Items.Count)
                throw new InvalidDataException("Invalid provider page.");
            return result;
        }, cancellationToken);

    /// <summary>Загружает карточку метаданных без открытия изображения и отметки о прочтении, свойственных прежней реализации.</summary>
    public Task<DocumentDetails?> LoadDocumentAsync(WorkFolderKey folder, int documentId, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(documentId);
        return RunAsync("DocumentCard", async token =>
        {
            var result = await reader.GetDocumentAsync(folder, documentId, token).ConfigureAwait(false);
            if (result is not null && result.DocumentId != documentId) throw new InvalidDataException("Provider returned another document.");
            return result;
        }, cancellationToken);
    }

    /// <summary>Управляет сроком запроса и диагностикой; сохраняет отмену вызывающей стороны и различает превышение времени зависимости.</summary>
    private async Task<T> RunAsync<T>(string operation, Func<CancellationToken, Task<T>> action, CancellationToken cancellationToken)
    {
        using var timer = new DocView.Application.DatabaseAwareDeadline(deadline);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timer.Token);
        using var measurement = new ManagementOperationSpan(management, operation, "ArchiveRead");
        using var scope = logger.BeginScope(new Dictionary<string, object> { ["OperationId"] = ManagementOperationSpan.CurrentId!.Value, ["Operation"] = operation, ["Provider"] = reader.GetType().Name });
        var watch = Stopwatch.StartNew();
        string outcome = "Failed";
        logger.LogInformation("Operation started on thread {ThreadId}", Environment.CurrentManagedThreadId);
        try
        {
            linked.Token.ThrowIfCancellationRequested();
            var result = await action(linked.Token).ConfigureAwait(false);
            linked.Token.ThrowIfCancellationRequested();
            outcome = "Completed";
            return result;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { outcome = "Cancelled"; throw; }
        catch (OperationCanceledException) when (timer.IsCancellationRequested)
        {
            outcome = "TimedOut";
            logger.LogWarning("Archive deadline exceeded");
            throw new TimeoutException("Archive operation exceeded its deadline.");
        }
        catch (Exception error)
        {
            // Сообщения исключений могут содержать SQL или внешние данные; записываем только типы цепочки.
            var types = new List<string>();
            for (Exception? current = error; current is not null; current = current.InnerException) types.Add(current.GetType().Name);
            logger.LogError(error,"Archive operation failed: {ExceptionTypes}", string.Join(" -> ", types));
            throw;
        }
        finally { measurement.End(outcome == "Completed" ? OperationOutcome.Success : outcome == "Cancelled" ? OperationOutcome.Cancelled : outcome == "TimedOut" ? OperationOutcome.Timeout : OperationOutcome.Error); logger.LogInformation("Operation ended: {Outcome}; elapsed {ElapsedMs} ms", outcome, watch.ElapsedMilliseconds); }
    }
}
