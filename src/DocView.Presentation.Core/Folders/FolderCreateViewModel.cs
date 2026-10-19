using System.ComponentModel;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Владеет одной попыткой создания папки и фиксирует родителя независимо от последующего выбора дерева.</summary>
/// <remarks>
/// Called on the window's UI context; at most one write runs. Blank/oversize input can be corrected locally.
/// Failed or cancelled writes require refresh before another attempt, since a lost commit response can hide a created folder.
/// Dispose cancels and observes the shared task; confirmed success is retained even after cancellation.
/// </remarks>
public sealed class FolderCreateViewModel : IFolderNameEditor
{
    private readonly FolderCreator creator;
    private readonly CancellationTokenSource lifetime = new();
    private Task active = Task.CompletedTask;
    private Task? disposal;
    private bool disposed;
    /// <summary>Принимает собственный корень или папку; возможность интерфейса не заменяет разрешения поставщика.</summary>
    public FolderCreateViewModel(FolderNode parent, FolderCreator creator)
    {
        if (!parent.CanCreate) throw new ArgumentException("Parent does not allow creation.", nameof(parent));
        Parent = parent.Key; this.creator = creator;
    }
    /// <summary>Зафиксированное назначение, удаление или отзыв доступа к которому поставщик должен проверить повторно.</summary>
    public WorkFolderKey Parent { get; }
    /// <inheritdoc />
    public string InitialName => "Новая папка";
    /// <inheritdoc />
    public bool IsBusy { get; private set; }
    /// <inheritdoc />
    public bool RequiresRefresh { get; private set; }
    /// <inheritdoc />
    public WorkFolder? SavedFolder { get; private set; }
    /// <inheritdoc />
    public bool IsComplete => SavedFolder is not null;
    /// <inheritdoc />
    public string Error { get; private set; } = "";
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <inheritdoc />
    public Task SaveAsync(string input)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (IsBusy) return active;
        if (RequiresRefresh || IsComplete) return Task.CompletedTask;
        try { FolderName.ForCreation(input); }
        catch (ArgumentException error) { Error = error.Message; Changed(); return Task.CompletedTask; }
        Error = ""; IsBusy = true;
        active = SaveCoreAsync(input); Changed();
        return active;
    }

    private async Task SaveCoreAsync(string input)
    {
        try
        {
            SavedFolder = await creator.CreateAsync(Parent, input, lifetime.Token);
            if (SavedFolder is null) { Error = "Папка назначения удалена или больше недоступна. Обновите дерево."; RequiresRefresh = true; }
        }
        catch (OperationCanceledException) { Error = "Создание отменено. Обновите дерево, чтобы проверить результат."; RequiresRefresh = true; }
        catch (FolderWriteException error) { Error = $"{error.Message} Код: {error.DiagnosticReference}"; RequiresRefresh = true; }
        catch (TimeoutException) { Error = "Время создания истекло. Обновите дерево перед повтором."; RequiresRefresh = true; }
        catch (Exception) { Error = "Не удалось подтвердить создание. Обновите дерево перед повтором."; RequiresRefresh = true; }
        finally { IsBusy = false; Changed(); }
    }

    private void Changed() => PropertyChanged?.Invoke(this, new(null));
    /// <inheritdoc />
    public ValueTask DisposeAsync() => new(disposal ??= DisposeCoreAsync());
    private async Task DisposeCoreAsync()
    {
        disposed = true; lifetime.Cancel(); await active; lifetime.Dispose();
    }
}
