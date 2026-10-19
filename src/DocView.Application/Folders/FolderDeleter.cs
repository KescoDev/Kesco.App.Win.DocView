using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Подтверждённое удаление одного собственного поддерева и его принадлежности рабочим спискам, но не архивных документов и файлов.</summary>
/// <param name="Folder">Identity explicitly confirmed by the user.</param>
/// <param name="Parent">Actual surviving parent at deletion time; an employee root is represented by a null folder ID.</param>
/// <param name="DeletedFolders">Number of removed folders, including the confirmed target.</param>
/// <param name="RemovedWorkItems">Work-list memberships removed from that subtree; other memberships remain intact.</param>
public sealed record FolderDeletion(WorkFolderKey Folder, WorkFolderKey Parent, int DeletedFolders, int RemovedWorkItems);

/// <summary>Независимый от поставщика интерфейс удаления собственного поддерева рабочих папок после явного подтверждения пользователя.</summary>
public interface IFolderDeleter
{
    /// <summary>Атомарно удаляет текущее поддерево либо возвращает null при недоступности цели или владельца; корни запрещены.</summary>
    /// <remarks>
    /// Recheck current identity and hierarchy inside the transaction. Remove work memberships and folders in child-first order,
    /// preserving existing triggers and cascades without deleting documents/files. Provider owns connections/locks and supports
    /// cancellation/deadlines. Calls may overlap; serialize conflicting tree writes. Never retry an uncertain commit automatically.
    /// </remarks>
    Task<FolderDeletion?> DeleteAsync(WorkFolderKey folder, CancellationToken cancellationToken);
}

/// <summary>Операция приложения для удаления папки через MVVM; обеспечивает защиту корня, срок и инварианты возвращённого результата.</summary>
/// <remarks>
/// Called after confirmation by FolderDeleteViewModel. Captures no UI context; caller owns/awaits the task.
/// Defaults to 30 seconds. Cancellation before commit rolls back; an uncertain response requires refresh, while a confirmed
/// commit survives late cancellation. Logs IDs/timing/outcomes, never captions, SQL or document contents. No automatic retries.
/// </remarks>
public sealed class FolderDeleter(IFolderDeleter provider, ILogger<FolderDeleter> logger, TimeSpan? timeout = null)
{
    /// <summary>Удаляет зафиксированную собственную некорневую папку и проверяет зафиксированный результат поставщика.</summary>
    public async Task<FolderDeletion?> DeleteAsync(WorkFolderKey folder, CancellationToken cancellationToken)
    {
        if (folder.FolderId is null) throw new ArgumentException("An employee root cannot be deleted.", nameof(folder));
        using var deadline = new DocView.Application.DatabaseAwareDeadline(timeout ?? TimeSpan.FromSeconds(30));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);
        using var scope = logger.BeginScope(new Dictionary<string, object>
        {
            ["OperationId"] = Guid.NewGuid(),
            ["Operation"] = "Folder.Delete",
            ["EmployeeId"] = folder.EmployeeId,
            ["FolderId"] = folder.FolderId.Value,
            ["Provider"] = provider.GetType().Name
        });
        var watch = Stopwatch.StartNew(); string outcome = "Failed";
        logger.LogInformation("Folder deletion started");
        try
        {
            linked.Token.ThrowIfCancellationRequested();
            var result = await provider.DeleteAsync(folder, linked.Token).ConfigureAwait(false);
            if (result is not null && (result.Folder != folder || result.Parent.EmployeeId != folder.EmployeeId ||
                result.Parent == folder || result.DeletedFolders < 1 || result.RemovedWorkItems < 0))
                throw new InvalidDataException("Provider returned an invalid folder deletion result.");
            outcome = result is null ? "Unavailable" : "Completed";
            return result;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { outcome = "CancelledReconcile"; throw; }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        { outcome = "TimedOutReconcile"; throw new TimeoutException("Folder deletion deadline exceeded; reconcile state."); }
        catch (Exception error) { logger.LogError(error, "Folder deletion failed: {ExceptionType}", error.GetType().Name); throw; }
        finally { logger.LogInformation("Folder deletion ended: {Outcome}; elapsed {ElapsedMs} ms", outcome, watch.ElapsedMilliseconds); }
    }
}
