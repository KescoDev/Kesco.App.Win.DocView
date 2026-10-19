using System.ComponentModel;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Owns the document chooser's lower people/link/preview surface without WPF or write-side effects.</summary>
/// <remarks>Called on the presentation context after scoped metadata selection. One latest selection slot bounds
/// replacement; a separate latest slot pages people. Each selection owns and disposes its linked cancellation
/// source and MenuList controller. The supplied preview is exclusively owned here; the shared renderer is not.
/// Caller awaits tasks; shutdown cancels and drains reads/decoding before returning. Provider failures are visible.</remarks>
public sealed class SearchDocumentPickerSurface(CatalogBrowser browser, SearchResultsBrowser results, PreviewViewModel? preview = null) : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly LatestOperation selection = new(), people = new(), previewTarget = new();
    private DocumentLinkPopupViewModel? ownedLinks;
    private CancellationTokenSource? cardLifetime;
    private AdHocQueryDocumentContext? context;
    private int documentId;
    private long revision;
    private bool closed;
    private SearchResultsContext? targetContext;
    private int targetDocumentId;
    private bool pendingRefresh;
    /// <summary>Grid-selected anchor, independent of the document currently displayed in the linked preview.</summary>
    public int AnchorDocumentId => documentId;
    /// <summary>Captured intended preview scope, including a direct-link anchor while metadata/decoding is still pending.</summary>
    public SearchResultsContext? PreviewContext => targetContext;
    /// <summary>Intended displayed document ID; notification subscriptions use it only as an invalidation hint.</summary>
    public int PreviewDocumentId => targetDocumentId;
    /// <summary>Owned page-wise decoder state, absent when the stand has no renderer adapter.</summary>
    public PreviewViewModel? Preview => preview;
    /// <summary>Name of the actual preview target; it never replaces the grid's selected anchor.</summary>
    public string PreviewCaption { get; private set; } = "";
    /// <summary>Only one current person page; no document contents enter the list.</summary>
    public IReadOnlyList<LookupEntry> People { get; private set; } = [];
    /// <summary>Current person offset.</summary>
    public int PeopleOffset { get; private set; }
    /// <summary>Authoritative look-ahead for explicit person paging.</summary>
    public bool HasMorePeople { get; private set; }
    /// <summary>Current scoped MenuList controller, published only after its initial bounded reads.</summary>
    public DocumentLinkPopupViewModel? Links { get; private set; }
    /// <summary>Initial surface replacement is still active; explicit person paging waits for its completion.</summary>
    public bool IsLoading { get; private set; }
    /// <summary>Safe metadata-side error; preview/link controllers expose their own errors separately.</summary>
    public string Status { get; private set; } = "";
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Invalidates old content immediately; null selection clears the surface and still drains prior work.</summary>
    public async Task SelectAsync(AdHocQueryDocumentContext scope, DocumentDetails? details)
    {
        if (closed) return;
        long version = ++revision; cardLifetime?.Cancel(); people.Cancel(); previewTarget.Cancel(); preview?.Clear();
        People = []; PeopleOffset = 0; HasMorePeople = false; Links = null; Status = "";
        PreviewCaption = details is null ? "" : SearchLinkedDocumentDraft.CaptionFor(details);
        context = details is null ? null : scope; documentId = details?.DocumentId ?? 0;
        targetContext = context; targetDocumentId = documentId; pendingRefresh = false; Changed();
        await selection.RunAsync(async token =>
        {
            using var route = DatabaseActivity.RoutePanel(this, "List");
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
        if (version == revision && pendingRefresh && !closed) { pendingRefresh = false; await RefreshPreviewAsync(); }
    }
    /// <summary>Rechecks the captured document scope for one explicit person page; stale selection cannot publish.</summary>
    public Task PeoplePageAsync(int offset)
    {
        if (closed || IsLoading || context is not { } scope || documentId <= 0) return Task.CompletedTask;
        var request = new PageRequest(offset); int id = documentId; long version = revision;
        return people.RunAsync(async ct => { using var route = DatabaseActivity.RoutePanel(this, "List"); return await browser.DocumentPeopleAsync(scope, id, request, ct); }, page =>
        { if (version != revision) return; People = page.Items; PeopleOffset = offset; HasMorePeople = page.HasMore; Status = ""; Changed(); },
            _ => { Status = "Не удалось прочитать следующую страницу лиц."; Changed(); }, _ => { });
    }
    /// <summary>Previews one current direct relation under a source-and-target scope, without changing anchor/people/link roots.</summary>
    public Task PreviewRelatedAsync(int targetId, CatalogLinkDirection direction)
    {
        if (closed || IsLoading || context is not { } origin || documentId <= 0) return Task.CompletedTask;
        var scope = new SearchLinkedPreviewContext(origin, documentId, targetId, direction);
        return PreviewTargetAsync(scope, targetId);
    }
    /// <summary>Restores the selected result's preview after a relation was inspected, rechecking its query membership.</summary>
    public Task RestorePreviewAsync() => !closed && !IsLoading && context is { } origin && documentId > 0
        ? PreviewTargetAsync(origin, documentId) : Task.CompletedTask;
    /// <summary>One latest slot owns target metadata and decoding; changing selection cancels both and clears old pixels first.</summary>
    private Task PreviewTargetAsync(SearchResultsContext scope, int targetId)
    {
        long version = revision; targetContext = scope; targetDocumentId = targetId; preview?.Clear(); PreviewCaption = ""; Status = ""; Changed();
        return previewTarget.RunAsync(async token =>
        {
            using var route = DatabaseActivity.RoutePanel(this, "List");
            var details = await results.DetailsAsync(scope, targetId, token); token.ThrowIfCancellationRequested();
            if (details is not null && preview is not null) await preview.SelectContextAsync(scope, details, token);
            return details;
        }, details =>
        {
            if (version != revision) return;
            PreviewCaption = details is null ? "" : SearchLinkedDocumentDraft.CaptionFor(details);
            Status = details is null ? "Документ или связь больше не доступны. Выбор в списке сохранён." : ""; Changed();
        }, _ => { Status = "Не удалось открыть документ для просмотра. Выбор в списке сохранён."; Changed(); }, _ => { });
    }
    /// <summary>Rechecks intended anchor/target through the same latest slot as explicit linked navigation.</summary>
    /// <remarks>Main's sole notification consumer awaits this on the presentation context. Initial selection
    /// defers one coalesced refresh to its owned Task. A new user target cancels stale reads; available variant
    /// viewport survives refresh. Null/failed authorization clears preview pixels without altering the result-grid selection.</remarks>
    public Task RefreshPreviewAsync(CancellationToken token = default)
    {
        if (closed || targetContext is not { } scope || targetDocumentId <= 0) return Task.CompletedTask;
        if (IsLoading) { pendingRefresh = true; return Task.CompletedTask; }
        int id = targetDocumentId; long version = revision;
        return previewTarget.RunAsync(async ct =>
        {
            using var route = DatabaseActivity.RoutePanel(this, "List");
            var details = await results.DetailsAsync(scope, id, ct); ct.ThrowIfCancellationRequested();
            if (details is not null && details.DocumentId != id) throw new InvalidDataException("Wrong nested preview target.");
            if (details is null) { preview?.Clear(); return null; }
            if (preview is not null)
            {
                if (preview.ContentContext == scope && preview.ContentDocumentId == id) await preview.RefreshContextAsync(scope, details, ct);
                else await preview.SelectContextAsync(scope, details, ct);
            }
            return details;
        }, details =>
        {
            if (version != revision || targetContext != scope || targetDocumentId != id) return;
            PreviewCaption = details is null ? "" : SearchLinkedDocumentDraft.CaptionFor(details);
            Status = details is null ? "Документ или связь больше не доступны. Выбор в списке сохранён." : ""; Changed();
        }, _ => { preview?.Clear(); PreviewCaption = ""; Status = "Не удалось обновить просмотр. Выбор в списке сохранён."; Changed(); }, _ => { }, token);
    }
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
    /// <summary>Refreshes only the current image's composed pixels, using this picker's own authorized target.</summary>
    public Task<bool> RefreshOverlaysAsync(DocumentSignatureScope scope, CancellationToken token = default) =>
        !closed && !IsLoading && targetContext == scope.Origin && targetDocumentId == scope.DocumentId && preview is not null
            ? preview.RefreshOverlaysAsync(scope, token) : Task.FromResult(false);
    /// <summary>Cancels all displayed and pending content, then disposes owned controllers before their adapters.</summary>
    public async ValueTask DisposeAsync()
    {
        if (closed) return; closed = true; revision++; cardLifetime?.Cancel(); selection.Cancel(); people.Cancel(); previewTarget.Cancel(); preview?.Clear();
        try
        {
            await SearchWindowShutdown.DrainAllAsync(
                () => Task.WhenAll(selection.DisposeAsync().AsTask(), people.DisposeAsync().AsTask(), previewTarget.DisposeAsync().AsTask()),
                () => ownedLinks?.DisposeAsync().AsTask() ?? Task.CompletedTask,
                () => preview?.DisposeAsync().AsTask() ?? Task.CompletedTask);
        }
        finally { cardLifetime?.Dispose(); ownedLinks = Links = null; People = []; }
    }
}
