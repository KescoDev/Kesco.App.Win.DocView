using System.ComponentModel;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Owns the document chooser's lower people/link/preview surface without WPF or write-side effects.</summary>
/// <remarks>Called on the presentation context after scoped metadata selection. One latest selection slot bounds
/// replacement; a separate latest slot pages people. Each selection owns and disposes its linked cancellation
/// source and MenuList controller. The supplied preview is exclusively owned here; the shared renderer is not.
/// Caller awaits tasks; shutdown cancels and drains reads/decoding before returning. Provider failures are visible.</remarks>
public sealed class SearchDocumentPickerSurface(CatalogBrowser browser, PreviewViewModel? preview = null) : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly LatestOperation selection = new(), people = new();
    private DocumentLinkPopupController? ownedLinks;
    private CancellationTokenSource? cardLifetime;
    private SearchResultsContext? context;
    private int documentId;
    private long revision;
    private bool closed;
    /// <summary>Owned page-wise decoder state, absent when the stand has no renderer adapter.</summary>
    public PreviewViewModel? Preview => preview;
    /// <summary>Only one current person page; no document contents enter the list.</summary>
    public IReadOnlyList<LookupEntry> People { get; private set; } = [];
    /// <summary>Current person offset.</summary>
    public int PeopleOffset { get; private set; }
    /// <summary>Authoritative look-ahead for explicit person paging.</summary>
    public bool HasMorePeople { get; private set; }
    /// <summary>Current scoped MenuList controller, published only after its initial bounded reads.</summary>
    public DocumentLinkPopupController? Links { get; private set; }
    /// <summary>Initial surface replacement is still active; explicit person paging waits for its completion.</summary>
    public bool IsLoading { get; private set; }
    /// <summary>Safe metadata-side error; preview/link controllers expose their own errors separately.</summary>
    public string Status { get; private set; } = "";
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Invalidates old content immediately; null selection clears the surface and still drains prior work.</summary>
    public Task SelectAsync(SearchResultsContext scope, DocumentDetails? details)
    {
        if (closed) return Task.CompletedTask;
        long version = ++revision; cardLifetime?.Cancel(); people.Cancel(); preview?.Clear();
        People = []; PeopleOffset = 0; HasMorePeople = false; Links = null; Status = "";
        context = details is null ? null : scope; documentId = details?.DocumentId ?? 0; Changed();
        return selection.RunAsync(async token =>
        {
            if (ownedLinks is { } previous) { ownedLinks = null; await previous.DisposeAsync(); }
            cardLifetime?.Dispose(); cardLifetime = null; token.ThrowIfCancellationRequested();
            if (details is null) return (Page: new LookupPage([], false), Problem: "");
            cardLifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
            var currentLinks = ownedLinks = new(browser, scope, details.DocumentId, ownerToken: cardLifetime.Token);
            var names = ReadPeopleAsync();
            await Task.WhenAll(names, currentLinks.LoadAsync(), preview?.SelectContextAsync(scope, details, cardLifetime.Token) ?? Task.CompletedTask);
            return await names;

            async Task<(LookupPage Page, string Problem)> ReadPeopleAsync()
            {
                try { return (await browser.DocumentPeopleAsync(scope, details.DocumentId, new(), cardLifetime.Token), ""); }
                catch (OperationCanceledException) when (cardLifetime.IsCancellationRequested) { throw; }
                catch (Exception) { return (new([], false), "Не удалось прочитать лиц документа."); }
            }
        }, value =>
        {
            if (version != revision) return;
            People = value.Page.Items; HasMorePeople = value.Page.HasMore; Status = value.Problem; Links = ownedLinks; Changed();
        }, _ => { Status = "Не удалось загрузить сведения документа."; Changed(); }, busy => { IsLoading = busy; Changed(); });
    }
    /// <summary>Rechecks the captured document scope for one explicit person page; stale selection cannot publish.</summary>
    public Task PeoplePageAsync(int offset)
    {
        if (closed || IsLoading || context is not { } scope || documentId <= 0) return Task.CompletedTask;
        var request = new PageRequest(offset); int id = documentId; long version = revision;
        return people.RunAsync(ct => browser.DocumentPeopleAsync(scope, id, request, ct), page =>
        { if (version != revision) return; People = page.Items; PeopleOffset = offset; HasMorePeople = page.HasMore; Status = ""; Changed(); },
            _ => { Status = "Не удалось прочитать следующую страницу лиц."; Changed(); }, _ => { });
    }
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
    /// <summary>Cancels all displayed and pending content, then disposes owned controllers before their adapters.</summary>
    public async ValueTask DisposeAsync()
    {
        if (closed) return; closed = true; revision++; cardLifetime?.Cancel(); selection.Cancel(); people.Cancel(); preview?.Clear();
        await Task.WhenAll(selection.DisposeAsync().AsTask(), people.DisposeAsync().AsTask());
        if (ownedLinks is { } links) await links.DisposeAsync();
        if (preview is not null) await preview.DisposeAsync();
        cardLifetime?.Dispose(); ownedLinks = Links = null; People = [];
    }
}
