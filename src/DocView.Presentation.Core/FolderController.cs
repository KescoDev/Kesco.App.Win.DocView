using DocView.Application;
using System.ComponentModel;

namespace DocView.Presentation.Core;

/// <summary>MVVM controller for folder commands: captures a destination, owns one editor and reconciles its result with the archive model.</summary>
/// <remarks>
/// WPF creates/closes views but delegates workflow decisions here. Called on the presentation context; no WPF types
/// or concrete providers are referenced. MainWindow awaits completion and disposal; shutdown cancels/observes the write.
/// Refresh and additional editors stay disabled until reconciliation completes. There are no automatic write retries.
/// </remarks>
public sealed class FolderController(ArchiveViewModel archive, FolderRenamer? renamer, FolderCreator? creator, FolderDeleter? deleter = null, FolderMover? mover = null) : INotifyPropertyChanged, IAsyncDisposable
{
    private IFolderOperation? activeEditor;
    private Task completion = Task.CompletedTask;
    private Task? disposal;
    private bool stopping;
    /// <summary>Current edit state, shared with its passive dialog until reconciliation finishes.</summary>
    public IFolderOperation? ActiveEditor
    { get => activeEditor; private set { if (ReferenceEquals(activeEditor, value)) return; activeEditor = value; PropertyChanged?.Invoke(this, new(null)); } }
    /// <summary>Publishes editor lifetime transitions so shell commands update without a concrete View callback.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Creation is available only for an own root/folder while no folder operation is active.</summary>
    public bool CanCreate => !stopping && !archive.IsBusy && ActiveEditor is null && creator is not null && archive.SelectedFolder?.CanCreate == true;
    /// <summary>Rename additionally excludes employee roots.</summary>
    public bool CanRename => !stopping && !archive.IsBusy && ActiveEditor is null && renamer is not null && archive.SelectedFolder?.CanRename == true;
    /// <summary>Deletion requires an own non-root folder and exclusive ownership of the confirmation workflow.</summary>
    public bool CanDelete => !stopping && !archive.IsBusy && ActiveEditor is null && deleter is not null && archive.SelectedFolder?.CanDelete == true;

    /// <summary>Move is available for an own non-root source while no hierarchy operation is active.</summary>
    public bool CanMove => !stopping && !archive.IsBusy && ActiveEditor is null && mover is not null && archive.SelectedFolder?.CanRename == true;

    /// <summary>Captures one source for either a drag or destination dialog; opening alone never writes.</summary>
    public FolderMoveController BeginMove()
    {
        if (!CanMove) throw new InvalidOperationException("Folder move is unavailable.");
        var operation = new FolderMoveController(archive.SelectedFolder!, archive.Folders, mover!);
        ActiveEditor = operation; return operation;
    }

    /// <summary>Captures the confirmed target without writing; only the child controller's explicit confirmation invokes deletion.</summary>
    public FolderDeleteController BeginDelete()
    {
        if (!CanDelete) throw new InvalidOperationException("Folder deletion is unavailable.");
        var operation = new FolderDeleteController(archive.SelectedFolder!, deleter!);
        ActiveEditor = operation; return operation;
    }

    /// <summary>Captures the selected parent before the view opens; later navigation cannot redirect the write.</summary>
    public IFolderNameEditor BeginCreate()
    {
        if (!CanCreate) throw new InvalidOperationException("Folder creation is unavailable.");
        var editor = new FolderCreateViewModel(archive.SelectedFolder!, creator!);
        ActiveEditor = editor; return editor;
    }

    /// <summary>Captures the selected non-root folder before the view opens.</summary>
    public IFolderNameEditor BeginRename()
    {
        if (!CanRename) throw new InvalidOperationException("Folder rename is unavailable.");
        var editor = new FolderRenameViewModel(archive.SelectedFolder!, renamer!);
        ActiveEditor = editor; return editor;
    }

    /// <summary>Observes editor shutdown, applies confirmed state and refreshes uncertain outcomes; repeated close callbacks share one task.</summary>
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
            if (editor is FolderMoveController { Result: { } moved }) await archive.ApplyMovedFolderAsync(moved);
            else if (editor is FolderDeleteController { Result: { } deletion }) await archive.ApplyDeletedFolderAsync(deletion);
            else if (editor is IFolderNameEditor { SavedFolder: { } saved })
            {
                if (editor is FolderCreateViewModel) await archive.ApplyCreatedFolderAsync(saved);
                else archive.ApplyRenamedFolder(saved);
            }
            else if (editor.RequiresRefresh) await archive.RefreshAsync();
        }
        finally { ActiveEditor = null; }
    }

    /// <summary>Cancels the active write and drains reconciliation before the owning archive model is disposed.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= DisposeCoreAsync());
    private async Task DisposeCoreAsync()
    {
        stopping = true;
        if (ActiveEditor is { } editor) await editor.DisposeAsync();
        await completion;
        ActiveEditor = null;
    }
}
