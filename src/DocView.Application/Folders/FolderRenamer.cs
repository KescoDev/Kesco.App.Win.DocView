using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Интерфейс записи имён собственных рабочих папок; каждый вызов повторно проверяет подтверждённого владельца в источнике данных.</summary>
public interface IFolderWriter
{
    /// <summary>Атомарно переименовывает существующую собственную папку и возвращает сохранённое имя либо null для отсутствующей или неразрешённой папки.</summary>
    /// <remarks>
    /// No rename of roots or substituted employees. Providers own their transaction and preserve hierarchy/documents.
    /// Cancellation is propagated; failure/cancellation during commit can require a fresh read to determine the outcome.
    /// Calls may overlap; no implicit retries. The caller owns/observes the Task.
    /// </remarks>
    Task<WorkFolder?> RenameAsync(WorkFolderKey folder, string name, CancellationToken cancellationToken);
}

/// <summary>Безопасная ошибка записи: требует сверки, поскольку потерянный ответ не подтверждает откат.</summary>
public sealed class FolderWriteException(string diagnosticReference) : Exception("Не удалось подтвердить сохранение. Обновите дерево перед повтором.")
{
    /// <summary>Безопасная ссылка связи для поддержки; не SQL, параметры и сообщение сервера.</summary>
    public string DiagnosticReference { get; } = diagnosticReference;
}

/// <summary>Переименование собственной папки из диалога дерева; нормализует имя по прежним правилам до записи.</summary>
/// <remarks>
/// Runs without a UI context, with a 30-second default deadline and one atomic provider operation.
/// No retry or post-write cancellation check: a confirmed commit must be reported as success.
/// Logs identities/outcome/duration only. Presentation owns each Task and prevents duplicate submissions.
/// </remarks>
public sealed class FolderRenamer(IFolderWriter writer, ILogger<FolderRenamer> logger, TimeSpan? timeout = null)
{
    /// <summary>Отклоняет корневые и пустые запросы до ввода-вывода; поставщик независимо перепроверяет текущего владельца.</summary>
    public async Task<WorkFolder?> RenameAsync(WorkFolderKey folder, string input, CancellationToken cancellationToken)
    {
        if (folder.FolderId is null) throw new ArgumentException("Рабочий корень нельзя переименовать.", nameof(folder));
        string name = FolderName.ForRename(input);
        using var deadline = new DocView.Application.DatabaseAwareDeadline(timeout ?? TimeSpan.FromSeconds(30));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);
        using var scope = logger.BeginScope(new Dictionary<string, object> { ["OperationId"] = Guid.NewGuid(),
            ["Operation"] = "Folder.Rename", ["EmployeeId"] = folder.EmployeeId, ["FolderId"] = folder.FolderId.Value });
        var watch = Stopwatch.StartNew();
        string outcome = "Failed";
        logger.LogInformation("Folder rename started");
        try
        {
            linked.Token.ThrowIfCancellationRequested();
            var result = await writer.RenameAsync(folder, name, linked.Token).ConfigureAwait(false);
            if (result is not null && result.Key != folder) throw new InvalidDataException("Provider returned another folder.");
            outcome = result is null ? "Unavailable" : "Completed";
            return result;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { outcome = "CancelledReconcile"; throw; }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        { outcome = "TimedOutReconcile"; throw new TimeoutException("Folder rename deadline exceeded; reconcile state."); }
        catch (Exception error) { logger.LogError(error,"Folder rename failed: {ExceptionType}", error.GetType().Name); throw; }
        finally { logger.LogInformation("Folder rename ended: {Outcome}; elapsed {ElapsedMs} ms", outcome, watch.ElapsedMilliseconds); }
    }
}
