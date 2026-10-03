using System.ComponentModel;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>One detached, cancellable DocGrid person submenu for a captured authorized document.</summary>
/// <remarks>Owned by the main View while the context menu is open; it cancels/drains on dismissal or
/// workspace change. One LatestOperation slot serializes reads and rejects late completions.
/// It never writes links, settings or work placements. The View owns/awaits every returned Task.</remarks>
public sealed class DocumentPeopleViewModel(CatalogBrowser browser, DocumentReadContext context, int documentId) : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly LatestOperation load = new();
    /// <summary>The captured source document; navigation must still recheck it under catalog filters.</summary>
    public int DocumentId => documentId;
    /// <summary>Captured source context; the owning View cancels the submenu when that context changes.</summary>
    public DocumentReadContext Context => context;
    /// <summary>Only the current bounded, authorized person page.</summary>
    public IReadOnlyList<LookupEntry> Items { get; private set; } = [];
    /// <summary>Current page position.</summary>
    public int Offset { get; private set; }
    /// <summary>The provider returned a look-ahead row.</summary>
    public bool HasMore { get; private set; }
    /// <summary>The current replacement read is active.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Safe loading/failure feedback inside the submenu.</summary>
    public string Status { get; private set; } = "Загрузка…";
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Reads another explicit page; changing document requires a new captured controller.</summary>
    public Task ReadAsync(int offset = 0) => load.RunAsync(token => browser.DocumentPeopleAsync(context, documentId, new(offset), token), page =>
    { Items = page.Items; Offset = offset; HasMore = page.HasMore; Status = Items.Count == 0 ? "Лица документа недоступны." : ""; },
        _ => { Items = []; HasMore = false; Status = "Не удалось загрузить лица документа."; }, busy => { IsBusy = busy; PropertyChanged?.Invoke(this, new(null)); });
    /// <summary>Invalidates stale menu entries immediately; the owner subsequently awaits disposal.</summary>
    public void Cancel() => load.Cancel();
    /// <summary>Waits for its one active dependency before shared application services are released.</summary>
    public ValueTask DisposeAsync() => load.DisposeAsync();
}
