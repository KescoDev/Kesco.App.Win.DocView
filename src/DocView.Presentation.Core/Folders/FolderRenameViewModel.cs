using System.ComponentModel;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Owned by one modeless rename dialog; captures the target before the user can select another tree node.</summary>
/// <remarks>
/// Called on the owning UI context. At most one save runs; duplicate submissions share that Task.
/// Closing cancels and observes the save. A confirmed result survives late cancellation. Failed/cancelled writes
/// require a fresh workspace read before another attempt, preventing blind retries after an unknown commit outcome.
/// </remarks>
public sealed class FolderRenameViewModel : IFolderNameEditor
{
    private readonly FolderRenamer renamer;
    private readonly CancellationTokenSource lifetime = new();
    private Task active = Task.CompletedTask;
    private bool disposed;
    private Task? disposal;
    /// <summary>Owns one immutable target; a root/read-only workspace is rejected before a dialog opens.</summary>
    public FolderRenameViewModel(FolderNode folder, FolderRenamer renamer)
    {
        if (!folder.CanRename) throw new ArgumentException("Folder cannot be renamed.", nameof(folder));
        Target = folder.Key; OriginalName = folder.Name; this.renamer = renamer;
    }
    /// <summary>Captured folder, independent of subsequent archive selection.</summary>
    public WorkFolderKey Target { get; }
    /// <summary>Initial caption used to populate the entry field.</summary>
    public string OriginalName { get; }
    /// <inheritdoc />
    public string InitialName => OriginalName;
    /// <inheritdoc />
    public bool IsComplete => SavedFolder is not null || Unchanged;
    /// <summary>Prevents overlapping writes and keeps the dialog open while a save settles.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Prevents retry until the window closes and the archive is refreshed.</summary>
    public bool RequiresRefresh { get; private set; }
    /// <summary>Provider-confirmed result; applied to the archive tree only after commit.</summary>
    public WorkFolder? SavedFolder { get; private set; }
    /// <summary>Closes the dialog without a write when its normalized input exactly matches the original caption.</summary>
    public bool Unchanged { get; private set; }
    /// <summary>Validation or sanitized dependency message, never the raw server exception.</summary>
    public string Error { get; private set; } = "";
    /// <summary>One notification after each coherent state transition; the dialog reads all properties.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Validates on the calling context and owns the asynchronous save until it finishes.</summary>
    public Task SaveAsync(string input)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (IsBusy) return active;
        if (RequiresRefresh || SavedFolder is not null || Unchanged) return Task.CompletedTask;
        string name;
        try { name = FolderName.ForRename(input); }
        catch (ArgumentException) { Error = "Введите название папки."; Changed(); return Task.CompletedTask; }
        if (name == OriginalName) { Unchanged = true; Error = ""; Changed(); return Task.CompletedTask; }
        Error = ""; IsBusy = true;
        active = SaveCoreAsync(input);
        Changed();
        return active;
    }

    private async Task SaveCoreAsync(string name)
    {
        try
        {
            SavedFolder = await renamer.RenameAsync(Target, name, lifetime.Token);
            if (SavedFolder is null) { Error = "Папка удалена или больше недоступна для переименования. Обновите дерево."; RequiresRefresh = true; }
        }
        catch (OperationCanceledException) { Error = "Сохранение отменено. Обновите дерево, чтобы проверить название."; RequiresRefresh = true; }
        catch (FolderWriteException error) { Error = $"{error.Message} Код: {error.DiagnosticReference}"; RequiresRefresh = true; }
        catch (TimeoutException) { Error = "Время сохранения истекло. Обновите дерево перед повтором."; RequiresRefresh = true; }
        catch (Exception) { Error = "Не удалось подтвердить сохранение. Обновите дерево перед повтором."; RequiresRefresh = true; }
        finally { IsBusy = false; Changed(); }
    }

    private void Changed() => PropertyChanged?.Invoke(this, new(null));

    /// <summary>Cancels the sole owned request and waits asynchronously for commit/rollback observation before releasing its token.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= DisposeCoreAsync());

    private async Task DisposeCoreAsync()
    {
        disposed = true; lifetime.Cancel();
        await active;
        lifetime.Dispose();
    }
}
