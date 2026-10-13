using System.ComponentModel;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Portable read-only SelectDocUniversal workflow for the single linked-search anchor (DIV-049).</summary>
/// <remarks>An owned View supplies reviewed criteria and awaits commands on its presentation context. Three latest
/// slots serialize page, card and acceptance reads; a selection/page change invalidates every older completion.
/// Providers own deadlines and independently recheck authorization and predicate membership. No Found mutations,
/// Work capabilities, read marks, send permissions or database locks are acquired. Dispose drains all slots.</remarks>
public sealed class SearchDocumentPickerViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly SearchResultsBrowser browser;
    private readonly LatestOperation page = new(), card = new(), acceptance = new();
    private long revision;
    private bool closed;
    private string pageStatus = "";
    /// <summary>Captured reviewed read scope; changing criteria creates a new picker, never mutates this context.</summary>
    public AdHocQueryDocumentContext Context { get; }
    /// <summary>Rows read in bounded portions; retained rows never confer continuing access.</summary>
    public IReadOnlyList<FoundDocument> Documents { get; private set; } = [];
    /// <summary>Current provider page offset.</summary>
    public int Offset { get; private set; }
    /// <summary>Provider look-ahead, without a full-result count.</summary>
    public bool HasMore { get; private set; }
    /// <summary>True only after a successful first-page read, including a confirmed empty result.</summary>
    public bool Loaded { get; private set; }
    /// <summary>Page request owns the navigation slot.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Only the next portion is loading; existing rows and card remain interactive.</summary>
    public bool IsAppending { get; private set; }
    /// <summary>Current metadata request owns the selection slot.</summary>
    public bool IsSelecting { get; private set; }
    /// <summary>Final revalidation is in progress; the View should disable duplicate OK input.</summary>
    public bool IsAccepting { get; private set; }
    /// <summary>Explicit current-page identity, not an automatic first-row selection.</summary>
    public int? SelectedId { get; private set; }
    /// <summary>Authorized card for the current selection, also used by scoped preview/people/links.</summary>
    public DocumentDetails? Details { get; private set; }
    /// <summary>Selection may be confirmed only after a current metadata read; OK performs another read.</summary>
    public bool CanAccept => !closed && !IsBusy && !IsSelecting && !IsAccepting && Details is not null;
    /// <summary>Safe read, empty and integrity feedback; source rows remain visible on an integrity diagnosis.</summary>
    public string Status { get; private set; } = "";
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Captures an already reviewed query and actual operator without starting any database operation.</summary>
    public SearchDocumentPickerViewModel(SearchResultsBrowser browser, int employeeId, FoundCriteriaSearch query)
    { this.browser = browser; Context = new(employeeId, query); }
    /// <summary>Replaces one bounded viewport, clears the old card immediately and never chooses its first row.</summary>
    public Task LoadPageAsync(int offset = 0, CancellationToken token = default)
    {
        if (closed) return Task.CompletedTask;
        var request = new PageRequest(offset); revision++; ClearSelection(); IsAppending = false;
        Documents = []; HasMore = false; Loaded = false; pageStatus = ""; Status = "Загрузка документов…"; Changed();
        return page.RunAsync(async ct => { using var route = DatabaseActivity.RoutePanel(this, "List"); return await browser.DocumentsAsync(Context, request, ct); }, value =>
        {
            Documents = value.Items; HasMore = value.HasMore; Offset = offset; Loaded = true;
            pageStatus = value.Items.Any(x => x.ContentMissing || x.SignatureWithoutForm)
                ? "Ошибка целостности: есть документ без содержимого или подпись без формы. Результаты сохранены."
                : value.Items.Count == 0 ? "Документы не найдены." : "";
            Status = pageStatus;
            Changed();
        }, _ => { Status = "Не удалось прочитать документы. Повторите загрузку."; Changed(); },
            busy => { IsBusy = busy; Changed(); }, token);
    }
    /// <summary>Appends a single provider page without invalidating the selected card. A refresh supersedes this read.</summary>
    public Task LoadMoreAsync(CancellationToken token = default)
    {
        if (closed || IsBusy || !HasMore || !Loaded) return Task.CompletedTask;
        int next = checked(Offset + 100);
        IsAppending = true;
        return page.RunAsync(async ct =>
        {
            using var route = DatabaseActivity.RoutePanel(this, "List");
            return await browser.DocumentsAsync(Context, new PageRequest(next), ct);
        }, value =>
        {
            Documents = Documents.Concat(value.Items).DistinctBy(row => row.DocumentId).ToArray();
            Offset = next; HasMore = value.HasMore;
            pageStatus = Documents.Any(row => row.ContentMissing || row.SignatureWithoutForm)
                ? "Ошибка целостности: есть документ без содержимого или подпись без формы. Результаты сохранены." : "";
            Status = pageStatus; Changed();
        }, _ => { Status = "Не удалось дочитать документы. Повторите загрузку."; Changed(); },
            busy => { IsBusy = busy; if (!busy) IsAppending = false; Changed(); }, token);
    }
    /// <summary>Rechecks one explicit current-page selection; late metadata cannot replace a newer card.</summary>
    public Task SelectAsync(int? id, CancellationToken token = default)
    {
        if (closed) return Task.CompletedTask;
        revision++; ClearSelection();
        if (IsBusy && !IsAppending || id is null || !Documents.Any(x => x.DocumentId == id)) { Changed(); return Task.CompletedTask; }
        SelectedId = id; Status = pageStatus; Changed();
        return card.RunAsync(async ct => { using var route = DatabaseActivity.RoutePanel(this, "List"); return await browser.DetailsAsync(Context, id.Value, ct); }, details =>
        { Details = details; if (details is null) Status = "Документ больше не входит в доступный результат."; Changed(); },
            _ => { Status = "Не удалось прочитать выбранный документ."; Changed(); },
            busy => { IsSelecting = busy; Changed(); }, token);
    }
    /// <summary>Returns one freshly authorized card or null; cancellation, page changes and revoked access never yield a stale choice.</summary>
    public async Task<DocumentDetails?> AcceptAsync(CancellationToken token = default)
    {
        if (!CanAccept || Details is not { } snapshot) return null;
        long expected = revision; DocumentDetails? accepted = null;
        await acceptance.RunAsync(async ct => { using var route = DatabaseActivity.RoutePanel(this, "List"); return await browser.DetailsAsync(Context, snapshot.DocumentId, ct); }, details =>
        {
            if (expected != revision || SelectedId != snapshot.DocumentId) return;
            accepted = Details = details;
            if (details is null) Status = "Документ больше не доступен по этому запросу. Выберите другой.";
            Changed();
        }, _ => { Status = "Не удалось подтвердить выбор документа. Повторите после обновления."; Changed(); },
            busy => { IsAccepting = busy; Changed(); }, token);
        return !closed && !token.IsCancellationRequested && expected == revision ? accepted : null;
    }
    private void ClearSelection()
    { card.Cancel(); acceptance.Cancel(); SelectedId = null; Details = null; }
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
    /// <summary>Invalidates receipts and drains reads before the owning View disposes preview/provider dependencies.</summary>
    public async ValueTask DisposeAsync()
    {
        if (closed) return; closed = true; revision++; page.Cancel(); ClearSelection();
        await Task.WhenAll(page.DisposeAsync().AsTask(), card.DisposeAsync().AsTask(), acceptance.DisposeAsync().AsTask());
    }
}
