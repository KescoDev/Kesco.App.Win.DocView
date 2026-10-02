using System.ComponentModel;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>MVVM controller/state for one explicit subtree-deletion confirmation, independent of WPF and SQL.</summary>
/// <remarks>
/// FolderController captures the target before showing the passive confirmation view. Only ConfirmAsync starts a write;
/// opening, declining or closing without confirmation has no side effects. At most one task runs on the calling presentation
/// context. Dispose cancels/observes it, retaining a confirmed commit. Unknown outcomes disable retry until workspace refresh.
/// </remarks>
public sealed class FolderDeleteController : IFolderOperation
{
    private readonly FolderDeleter deleter;
    private readonly CancellationTokenSource lifetime = new();
    private Task active = Task.CompletedTask;
    private Task? disposal;
    private bool disposed;
    /// <summary>Accepts only an own non-root node; provider authorization is still mandatory.</summary>
    public FolderDeleteController(FolderNode folder, FolderDeleter deleter)
    {
        if (!folder.CanDelete) throw new ArgumentException("Folder cannot be deleted.", nameof(folder));
        Target = folder.Key; Name = folder.Name; this.deleter = deleter;
    }
    /// <summary>Immutable identity explicitly described by the confirmation view.</summary>
    public WorkFolderKey Target { get; }
    /// <summary>Captured caption for confirmation only; never used as an identity or logged.</summary>
    public string Name { get; }
    /// <summary>Confirmed transactional outcome, retained even if close races the commit response.</summary>
    public FolderDeletion? Result { get; private set; }
    /// <inheritdoc />
    public bool IsBusy { get; private set; }
    /// <inheritdoc />
    public bool RequiresRefresh { get; private set; }
    /// <inheritdoc />
    public bool IsComplete => Result is not null;
    /// <inheritdoc />
    public string Error { get; private set; } = "";
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Starts exactly one confirmed deletion; duplicate clicks share the task, uncertain outcomes cannot be retried.</summary>
    public Task ConfirmAsync()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (IsBusy) return active;
        if (RequiresRefresh || IsComplete) return Task.CompletedTask;
        IsBusy = true; Error = ""; active = DeleteCoreAsync(); Changed(); return active;
    }
    private async Task DeleteCoreAsync()
    {
        try
        {
            Result = await deleter.DeleteAsync(Target, lifetime.Token);
            if (Result is null) { Error = "Папка удалена или больше недоступна. Обновите дерево."; RequiresRefresh = true; }
        }
        catch (OperationCanceledException) { Error = "Удаление отменено. Обновите дерево, чтобы проверить результат."; RequiresRefresh = true; }
        catch (FolderWriteException error) { Error = $"{error.Message} Код: {error.DiagnosticReference}"; RequiresRefresh = true; }
        catch (TimeoutException) { Error = "Время удаления истекло. Обновите дерево перед повтором."; RequiresRefresh = true; }
        catch (Exception) { Error = "Не удалось подтвердить удаление. Обновите дерево перед повтором."; RequiresRefresh = true; }
        finally { IsBusy = false; Changed(); }
    }
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
    /// <inheritdoc />
    public ValueTask DisposeAsync() => new(disposal ??= DisposeCoreAsync());
    private async Task DisposeCoreAsync() { disposed = true; lifetime.Cancel(); await active; lifetime.Dispose(); }
}
