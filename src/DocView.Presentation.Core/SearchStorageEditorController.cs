using System.ComponentModel;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Owns the source storage field's asynchronous name resolution without editing its original criterion value.</summary>
/// <remarks>The WPF field editor owns and awaits this controller. One latest slot bounds name reads and rejects late
/// completion after an explicit chooser result or shutdown. Failure leaves the ID visible and the draft unchanged.</remarks>
public sealed class SearchStorageEditorController : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly CatalogBrowser browser;
    private readonly LatestOperation name = new();
    /// <summary>Detached condition, applied only by the source search owner's exact XML session.</summary>
    public SearchStorageDraft Draft { get; }
    /// <summary>Directory name or original-code fallback.</summary>
    public string Caption { get; private set; }
    /// <summary>Optional read failure, separate from user input validation.</summary>
    public string Status { get; private set; } = "";
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Captures input; no directory access occurs until LoadNameAsync.</summary>
    public SearchStorageEditorController(SearchEditorOption option, CatalogBrowser browser)
    { this.browser = browser; Draft = new(option); Caption = Draft.Caption; }
    /// <summary>Resolves only the stored ID's route; opening the editor does not choose or rewrite that ID.</summary>
    public Task LoadNameAsync()
    {
        if (Draft.Id is not { } id) return Task.CompletedTask;
        return name.RunAsync(ct => browser.StorageRouteAsync(id, ct), route =>
        { Caption = route.Count == 0 ? Draft.Caption : route[^1].Entry.Caption; Status = route.Count == 0 ? "Исходное хранилище недоступно." : ""; Changed(); },
        _ => { Status = "Имя хранилища недоступно. Исходный код сохранён."; Changed(); }, _ => { });
    }
    /// <summary>Supersedes any name load with the explicit detached chooser result.</summary>
    public void Choose(StorageDirectoryEntry entry) { name.Cancel(); Draft.Choose(entry); Caption = entry.Caption; Status = ""; Changed(); }
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
    /// <inheritdoc />
    public ValueTask DisposeAsync() => name.DisposeAsync();
}
