using DocView.Application;

namespace DocView.Presentation.Core;

/// <summary>MVC controller for folder commands: captures a destination, owns one editor and reconciles its result with the archive model.</summary>
/// <remarks>
/// WPF creates/closes views but delegates workflow decisions here. Called on the presentation context; no WPF types
/// or concrete providers are referenced. MainWindow awaits completion and disposal; shutdown cancels/observes the write.
/// Refresh and additional editors stay disabled until reconciliation completes. There are no automatic write retries.
/// </remarks>
public sealed class FolderController(ArchiveViewModel archive, FolderRenamer? renamer, FolderCreator? creator) : IAsyncDisposable
{
    private Task completion = Task.CompletedTask;
    private Task? disposal;
    private bool stopping;
    /// <summary>Current edit state, shared with its passive dialog until reconciliation finishes.</summary>
    public IFolderNameEditor? ActiveEditor { get; private set; }
    /// <summary>Creation is available only for an own root/folder while no folder operation is active.</summary>
    public bool CanCreate => !stopping && !archive.IsBusy && ActiveEditor is null && creator is not null && archive.SelectedFolder?.CanCreate == true;
    /// <summary>Rename additionally excludes employee roots.</summary>
    public bool CanRename => !stopping && !archive.IsBusy && ActiveEditor is null && renamer is not null && archive.SelectedFolder?.CanRename == true;

    /// <summary>Captures the selected parent before the view opens; later navigation cannot redirect the write.</summary>
    public IFolderNameEditor BeginCreate()
    {
        if (!CanCreate) throw new InvalidOperationException("Folder creation is unavailable.");
        return ActiveEditor = new FolderCreateViewModel(archive.SelectedFolder!, creator!);
    }

    /// <summary>Captures the selected non-root folder before the view opens.</summary>
    public IFolderNameEditor BeginRename()
    {
        if (!CanRename) throw new InvalidOperationException("Folder rename is unavailable.");
        return ActiveEditor = new FolderRenameViewModel(archive.SelectedFolder!, renamer!);
    }

    /// <summary>Observes editor shutdown, applies confirmed state and refreshes uncertain outcomes; repeated close callbacks share one task.</summary>
    public Task CompleteAsync(IFolderNameEditor editor)
    {
        if (!completion.IsCompleted) return completion;
        if (!ReferenceEquals(editor, ActiveEditor)) return Task.CompletedTask;
        return completion = CompleteCoreAsync(editor);
    }

    private async Task CompleteCoreAsync(IFolderNameEditor editor)
    {
        try
        {
            await editor.DisposeAsync();
            if (stopping) return;
            if (editor.SavedFolder is { } saved)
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
