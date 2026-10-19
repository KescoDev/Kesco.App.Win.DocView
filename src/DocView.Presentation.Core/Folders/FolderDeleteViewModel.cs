using System.ComponentModel;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Контроллер и состояние MVVM одного явного подтверждения удаления поддерева, независимые от WPF и SQL.</summary>
/// <remarks>
/// FolderViewModel captures the target before showing the passive confirmation view. Only ConfirmAsync starts a write;
/// opening, declining or closing without confirmation has no side effects. At most one task runs on the calling presentation
/// context. Dispose cancels/observes it, retaining a confirmed commit. Unknown outcomes disable retry until workspace refresh.
/// </remarks>
public sealed class FolderDeleteViewModel : IFolderOperation
{
    private readonly FolderDeleter deleter;
    private readonly CancellationTokenSource lifetime = new();
    private Task active = Task.CompletedTask;
    private Task? disposal;
    private bool disposed;
    /// <summary>Принимает только собственный некорневой узел; проверка прав поставщиком обязательна.</summary>
    public FolderDeleteViewModel(FolderNode folder, FolderDeleter deleter)
    {
        if (!folder.CanDelete) throw new ArgumentException("Folder cannot be deleted.", nameof(folder));
        Target = folder.Key; Name = folder.Name; this.deleter = deleter;
    }
    /// <summary>Неизменяемый идентификатор, явно описанный представлением подтверждения.</summary>
    public WorkFolderKey Target { get; }
    /// <summary>Зафиксированное название только для подтверждения; не используется как идентификатор и не журналируется.</summary>
    public string Name { get; }
    /// <summary>Подтверждённый транзакционный результат, сохраняемый даже при гонке закрытия с ответом фиксации.</summary>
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

    /// <summary>Запускает ровно одно подтверждённое удаление; повторные щелчки ожидают общую задачу, неопределённые исходы не повторяются.</summary>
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
