using DocView.Application;
using System.ComponentModel;

namespace DocView.Presentation.Core;

/// <summary>Контроллер MVVM команд папок: фиксирует назначение, владеет одним редактором и согласует результат с моделью архива.</summary>
/// <remarks>
/// WPF creates/closes views but delegates workflow decisions here. Called on the presentation context; no WPF types
/// or concrete providers are referenced. MainWindow awaits completion and disposal; shutdown cancels/observes the write.
/// Refresh and additional editors stay disabled until reconciliation completes. There are no automatic write retries.
/// </remarks>
public sealed class FolderViewModel(ArchiveViewModel archive, FolderRenamer? renamer, FolderCreator? creator, FolderDeleter? deleter = null, FolderMover? mover = null) : INotifyPropertyChanged, IAsyncDisposable
{
    private IFolderOperation? activeEditor;
    private Task completion = Task.CompletedTask;
    private Task? disposal;
    private bool stopping;
    /// <summary>Текущее состояние редактирования, общее с пассивным окном до окончания сверки.</summary>
    public IFolderOperation? ActiveEditor
    { get => activeEditor; private set { if (ReferenceEquals(activeEditor, value)) return; activeEditor = value; PropertyChanged?.Invoke(this, new(null)); } }
    /// <summary>Публикует переходы времени жизни редактора для обновления команд оболочки без обратного вызова конкретного представления.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Создание доступно только в собственном корне или папке при отсутствии активной операции папки.</summary>
    public bool CanCreate => !stopping && !archive.IsBusy && ActiveEditor is null && creator is not null && archive.SelectedFolder?.CanCreate == true;
    /// <summary>Переименование дополнительно исключает корни сотрудников.</summary>
    public bool CanRename => !stopping && !archive.IsBusy && ActiveEditor is null && renamer is not null && archive.SelectedFolder?.CanRename == true;
    /// <summary>Удаление требует собственной некорневой папки и исключительного владения процессом подтверждения.</summary>
    public bool CanDelete => !stopping && !archive.IsBusy && ActiveEditor is null && deleter is not null && archive.SelectedFolder?.CanDelete == true;

    /// <summary>Перемещение доступно для собственного некорневого источника при отсутствии операции иерархии.</summary>
    public bool CanMove => !stopping && !archive.IsBusy && ActiveEditor is null && mover is not null && archive.SelectedFolder?.CanRename == true;

    /// <summary>Фиксирует один источник перетаскивания или окна назначения; само открытие не записывает данные.</summary>
    public FolderMoveViewModel BeginMove()
    {
        if (!CanMove) throw new InvalidOperationException("Folder move is unavailable.");
        var operation = new FolderMoveViewModel(archive.SelectedFolder!, archive.Folders, mover!);
        ActiveEditor = operation; return operation;
    }

    /// <summary>Фиксирует подтверждённую цель без записи; удаление вызывает только явное подтверждение дочернего контроллера.</summary>
    public FolderDeleteViewModel BeginDelete()
    {
        if (!CanDelete) throw new InvalidOperationException("Folder deletion is unavailable.");
        var operation = new FolderDeleteViewModel(archive.SelectedFolder!, deleter!);
        ActiveEditor = operation; return operation;
    }

    /// <summary>Фиксирует выбранного родителя до открытия представления; поздняя навигация не перенаправляет запись.</summary>
    public IFolderNameEditor BeginCreate()
    {
        if (!CanCreate) throw new InvalidOperationException("Folder creation is unavailable.");
        var editor = new FolderCreateViewModel(archive.SelectedFolder!, creator!);
        ActiveEditor = editor; return editor;
    }

    /// <summary>Фиксирует выбранную некорневую папку до открытия представления.</summary>
    public IFolderNameEditor BeginRename()
    {
        if (!CanRename) throw new InvalidOperationException("Folder rename is unavailable.");
        var editor = new FolderRenameViewModel(archive.SelectedFolder!, renamer!);
        ActiveEditor = editor; return editor;
    }

    /// <summary>Наблюдает закрытие редактора, применяет подтверждённое состояние и обновляет неопределённые результаты; повторные вызовы закрытия используют одну задачу.</summary>
    public Task CompleteAsync(IFolderOperation editor)
    {
        if (!completion.IsCompleted) return completion;
        if (!ReferenceEquals(editor, ActiveEditor)) return Task.CompletedTask;
        return completion = CompleteCoreAsync(editor);
    }

    private async Task CompleteCoreAsync(IFolderOperation editor)
    {
        try
        {
            await editor.DisposeAsync();
            if (stopping) return;
            if (editor is FolderMoveViewModel { Result: { } moved }) await archive.ApplyMovedFolderAsync(moved);
            else if (editor is FolderDeleteViewModel { Result: { } deletion }) await archive.ApplyDeletedFolderAsync(deletion);
            else if (editor is IFolderNameEditor { SavedFolder: { } saved })
            {
                if (editor is FolderCreateViewModel) await archive.ApplyCreatedFolderAsync(saved);
                else archive.ApplyRenamedFolder(saved);
            }
            else if (editor.RequiresRefresh) await archive.RefreshAsync();
        }
        finally { ActiveEditor = null; }
    }

    /// <summary>Отменяет активную запись и дожидается сверки до освобождения модели архива владельцем.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= DisposeCoreAsync());
    private async Task DisposeCoreAsync()
    {
        stopping = true;
        if (ActiveEditor is { } editor) await editor.DisposeAsync();
        await completion;
        ActiveEditor = null;
    }
}
