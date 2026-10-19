using System.ComponentModel;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Принадлежит одному немодальному диалогу переименования; фиксирует цель до возможного выбора другого узла дерева пользователем.</summary>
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
    /// <summary>Владеет одной неизменяемой целью; корень или рабочая область только для чтения отклоняются до открытия диалога.</summary>
    public FolderRenameViewModel(FolderNode folder, FolderRenamer renamer)
    {
        if (!folder.CanRename) throw new ArgumentException("Folder cannot be renamed.", nameof(folder));
        Target = folder.Key; OriginalName = folder.Name; this.renamer = renamer;
    }
    /// <summary>Зафиксированная папка, независимая от последующего выбора архива.</summary>
    public WorkFolderKey Target { get; }
    /// <summary>Начальная подпись для заполнения поля ввода.</summary>
    public string OriginalName { get; }
    /// <inheritdoc />
    public string InitialName => OriginalName;
    /// <inheritdoc />
    public bool IsComplete => SavedFolder is not null || Unchanged;
    /// <summary>Предотвращает перекрывающиеся записи и сохраняет диалог открытым до определения результата сохранения.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Запрещает повтор до закрытия окна и обновления архива.</summary>
    public bool RequiresRefresh { get; private set; }
    /// <summary>Подтверждённый поставщиком результат; применяется к дереву архива только после фиксации.</summary>
    public WorkFolder? SavedFolder { get; private set; }
    /// <summary>Закрывает диалог без записи, когда нормализованный ввод точно совпадает с исходной подписью.</summary>
    public bool Unchanged { get; private set; }
    /// <summary>Сообщение проверки или безопасное сообщение зависимости, никогда не исходное серверное исключение.</summary>
    public string Error { get; private set; } = "";
    /// <summary>Одно уведомление после каждого согласованного перехода состояния; диалог читает все свойства.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Проверяет в контексте вызывающего кода и владеет асинхронным сохранением до завершения.</summary>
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

    /// <summary>Отменяет единственный принадлежащий модели запрос и асинхронно ждёт наблюдения фиксации или отката до освобождения признака отмены.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= DisposeCoreAsync());

    private async Task DisposeCoreAsync()
    {
        disposed = true; lifetime.Cancel();
        await active;
        lifetime.Dispose();
    }
}
