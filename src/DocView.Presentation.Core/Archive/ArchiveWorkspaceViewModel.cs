using System.Collections.ObjectModel;
using System.ComponentModel;
using DocView.Domain;
using DocView.Application;

namespace DocView.Presentation.Core;

/// <summary>One row in the legacy shared DocGrid, retaining its source identity without inventing work placements.</summary>
/// <remarks>Only Work is eligible for existing work/read-mark actions. Catalog/search rows have their own selectors;
/// incoming shared rows retain a distinct selector and no owner Work capability.
/// Mapping is bounded by the current server page and creates no visual containers.</remarks>
public sealed record ArchiveDocumentRow(int DocumentId, string Title, string TypeName, string Number, DateTime? DocumentDate,
    string Description, bool IsRead, string AccountingMarks, DateTime? MessageAt, string AutomationId, WorkDocument? Work)
{
    // Separate refresh snapshots must not compare equal: WPF caches item peers by equality,
    // but their item references are weak. Reusing a peer for a retired equal snapshot can
    // detach its cells from the live row. Business/selection identity remains AutomationId.
    private readonly object snapshotIdentity = new();

    /// <summary>Projects an authorized work row, preserving the historical automation selector.</summary>
    public static ArchiveDocumentRow From(WorkDocument row) => new(row.DocumentId, row.Title, row.TypeName, row.Number, row.DocumentDate,
        row.Description, row.IsRead, row.AccountingMarks, row.MessageAt, $"Document.{row.WorkItemId}", row);
    /// <summary>Projects a shared row with its own selector and no owner Work mutation/read-mark capability.</summary>
    public static ArchiveDocumentRow FromShared(WorkDocument row) => new(row.DocumentId, row.Title, row.TypeName, row.Number, row.DocumentDate,
        row.Description, row.IsRead, row.AccountingMarks, row.MessageAt, $"SharedDocument.{row.WorkItemId}", null);
    /// <summary>Projects an archive row; a document code does not become a WorkItemId.</summary>
    public static ArchiveDocumentRow From(CatalogDocument row) => new(row.DocumentId, row.Title, row.TypeName, row.Number, row.DocumentDate,
        row.Description, row.IsRead, row.AccountingMarks, null, $"Catalog.Document.{row.DocumentId}", null);
    /// <summary>Projects a search row with no synthetic Work placement or mutation capability.</summary>
    public static ArchiveDocumentRow From(FoundDocument row) => new(row.DocumentId, row.Title, row.TypeName, row.Number, row.DocumentDate,
        row.Description, row.IsRead, row.AccountingMarks, null, $"Found.Document.{row.DocumentId}", null);
}

/// <summary>Portable MVVM coordinator for the legacy shared navigation tree, DocGrid and document surface.</summary>
/// <remarks>The View calls and awaits methods on its context. Catalog owns a bounded queue; work owns its existing
/// request slots. Context switches cancel old reads and invalidate selection continuations. Preview/messages
/// remain owned by ArchiveViewModel; this coordinator owns/drains Catalog, Search, Shared and their subscriptions.
/// It performs no SQL, decoding, read marks or work mutations.</remarks>
public sealed partial class ArchiveWorkspaceViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly ArchiveViewModel work;
    private readonly LatestOperation linkCapability = new();
    private readonly WorkspaceSelection selection = new();
    private string selectionError = "";
    private long selectionRevision;
    private IReadOnlyList<FoundDocument>? searchPage;
    private IReadOnlyList<SearchNavigationNode>? searchRoots;
    private IReadOnlyList<WorkDocument>? workPage;
    private IReadOnlyList<WorkDocument>? sharedPage;
    private IReadOnlyList<SharedFolderNode>? sharedRoots;
    private IReadOnlyList<CatalogDocument>? catalogPage;
    private IReadOnlyList<FolderNode>? workRoots;
    private IReadOnlyList<CatalogNavigationNode>? catalogRoots;
    private IReadOnlyList<CatalogDocumentNode>? pinnedRoots;
    private bool closed;
    private readonly HashSet<CatalogPath> expansions = [];
    /// <summary>Creates one coordinator for one main window; does not eagerly read the catalog.</summary>
    public ArchiveWorkspaceViewModel(ArchiveViewModel work, CatalogViewModel catalog, SearchResultsViewModel? search = null, WorkspaceDisplayViewModel? display = null, SharedFoldersViewModel? shared = null)
    { this.work = work; Catalog = catalog; Search = search; Shared = shared; this.display = display; work.PropertyChanged += Changed; catalog.PropertyChanged += Changed; if (search is not null) search.PropertyChanged += Changed; if (shared is not null) shared.PropertyChanged += Changed; if (work.ReadMarks is { } marks) marks.PropertyChanged += ReadMarksChanged; Publish(); }
    private readonly WorkspaceDisplayViewModel? display;
    /// <summary>Active source style for column preferences; never substitutes for ReadContext authorization.</summary>
    public DocumentListStyle ListStyle => IsShared ? Shared!.Selected?.Access == SharedFolderAccess.FullAccess ? DocumentListStyle.FullAccessWork : DocumentListStyle.SharedWork : IsSearch ? Search!.ReadContext is SavedQueryDocumentContext ? DocumentListStyle.SavedQuery : DocumentListStyle.Found :
        IsCatalog ? Catalog.ReadContext is DocumentNodeContext ? DocumentListStyle.Document : DocumentListStyle.Catalog :
        work.SelectedFolder is { CanManageWork: false } ? DocumentListStyle.SharedWork : DocumentListStyle.Work;
    /// <summary>Independent archive navigation/settings/grant controller; never controls work-folder rights.</summary>
    public CatalogViewModel Catalog { get; }
    /// <summary>Read-only Found/saved-query source, owned and drained by this coordinator.</summary>
    public SearchResultsViewModel? Search { get; }
    /// <summary>Separate shared authority/read owner; its foreign owner never enters the normal Work tree.</summary>
    public SharedFoldersViewModel? Shared { get; }
    /// <summary>The shared grid currently displays a captured incoming shared-folder context.</summary>
    public bool IsShared { get; private set; }
    /// <summary>True only for Work; absence of Catalog is not a Work capability.</summary>
    public bool IsWork => !IsCatalog && !IsSearch && !IsShared && !IsExternalFile;
    /// <summary>Shared grid currently displays Found or a saved query.</summary>
    public bool IsSearch { get; private set; }
    /// <summary>Catalog and work roots share the same legacy TreeView; collections are replaced only when identities change.</summary>
    public ObservableCollection<object> Folders { get; } = [];
    private IReadOnlyList<ExternalNavigationNode> externalRoots = [];
    /// <summary>Installs source links without changing current SQL context, selection or dirty draft.</summary>
    public void ConfigureExternalNavigation(IReadOnlyList<ExternalNavigationNode> roots)
    {
        if (closed || externalRoots.Count != 0 || roots.Count > 4 || roots.Select(root => root.Kind).Distinct().Count() != roots.Count)
            throw new InvalidOperationException("External navigation is already configured or invalid.");
        externalRoots = roots.ToArray(); workRoots = null; Publish();
    }
    /// <summary>Current bounded shared-list projection, with explicit row capabilities.</summary>
    public IReadOnlyList<ArchiveDocumentRow> Documents { get; private set; } = [];
    /// <summary>The shared View currently displays catalog data instead of work data.</summary>
    public bool IsCatalog { get; private set; }
    /// <summary>True only while publishing a confirmed projection; View binding updates must not become new navigation commands.</summary>
    public bool IsApplyingState { get; private set; }
    /// <summary>Source Links toolbar is available only after a rechecked direct-link presence read for the current single card.</summary>
    public bool HasDocumentLinks { get; private set; }
    /// <summary>Current authorized metadata for the common document surface.</summary>
    public DocumentDetails? Details => IsExternalFile ? null : IsShared ? Shared!.Details : IsSearch ? Search!.Details : IsCatalog ? Catalog.Details : work.Details;
    /// <summary>Actual source context for an authorized shared-grid card, with no fabricated work membership.</summary>
    public DocumentReadContext? ReadContext => IsExternalFile ? null : IsShared ? Shared!.ReadContext : IsSearch ? Search!.ReadContext : IsCatalog ? Catalog.ReadContext : work.SelectedFolder is { } folder ? new WorkDocumentContext(folder.Key) : null;
    /// <summary>Current navigation progress.</summary>
    public string Status => IsShared ? Shared!.Status : IsSearch ? Search!.Status : IsCatalog ? Catalog.Status : work.Status;
    /// <summary>Sanitized work errors; catalog reports safe errors in Status.</summary>
    public string Error => selectionError.Length > 0 ? selectionError : IsShared ? Shared!.Error : IsSearch ? Search!.IntegrityError : IsCatalog ? "" : work.Error;
    /// <summary>Source-verified visible selection, mapped to this generation's current page instances.</summary>
    public IReadOnlyList<ArchiveDocumentRow> VisibleSelection => selection.Visible(Documents);
    /// <summary>Total chosen identities in the active source, including other pages.</summary>
    public int SelectedCount => selection.Count;
    /// <summary>Detached command capture for the active Work source; providers must recheck every supplied identity.</summary>
    public WorkDocument[] CaptureWorkSelection() => IsWork ? selection.Rows.Where(x => x.Work is not null).Select(x => x.Work!).ToArray() : [];
    /// <summary>Captured shared-origin IDs from all selected pages; the write service limits and reauthorizes them.</summary>
    public int[] CaptureSharedSelection() => IsShared ? selection.Rows.Select(x => x.DocumentId).ToArray() : [];
    /// <summary>Captured source-neutral archive identities across pages, without synthesizing Work membership.</summary>
    public int[] CaptureMessageSelection() => CapturedMessageDocumentSelection.Supports(ReadContext) ? selection.Rows.Select(row => row.DocumentId).ToArray() : [];
    /// <summary>Includes retained rows on other pages in the original pre-compose read decision.</summary>
    public bool HasUnreadMessageSelection => selection.Rows.Any(row => !row.IsRead);
    /// <summary>Explicitly clears all pages of selection and their document surface.</summary>
    public async Task ClearSelectionAsync() { if (!await PrepareNavigationAsync()) return; selection.Clear(); selectionError = ""; selectionRevision++; ClearSurface(); work.ClearDocumentSelection(); if (IsShared) Shared!.ClearDocumentSelection(); else if (IsSearch) Search!.ClearDocumentSelection(); else if (IsCatalog) Catalog.ClearDocumentSelection(); Publish(); }
    /// <summary>Current list operation owns its corresponding request slot.</summary>
    public bool IsBusy => IsPreparingNavigation || (IsShared ? Shared!.IsBusy : IsSearch ? (Search!.IsBusy || Search.IsWriting) : IsCatalog ? Catalog.IsBusy : work.IsBusy);
    /// <summary>Current metadata loading state.</summary>
    public bool IsCardBusy => IsShared ? Shared!.IsCardBusy : IsSearch ? Search!.IsCardBusy : IsCatalog ? Catalog.IsBusy : work.IsCardBusy;
    /// <summary>Current bounded list offset.</summary>
    public int Offset => IsShared ? Shared!.Offset : IsSearch ? Search!.Offset : IsCatalog ? Catalog.Offset : work.Offset;
    /// <summary>Current list look-ahead capability.</summary>
    public bool HasMore => IsShared ? Shared!.HasMore : IsSearch ? Search!.HasMore : IsCatalog ? Catalog.HasMore : work.HasMore;
    /// <summary>Current provider ordering, shared by header commands and display profiles.</summary>
    public DocumentSort Sort => IsShared ? Shared!.Sort : IsSearch ? Search!.Sort : IsCatalog ? Catalog.Sort : work.Sort;
    /// <summary>Preserves the source header cycle, invalidates media and awaits server-side first-page ordering.</summary>
    public Task SortByAsync(DocumentSortField field) => SetSortAsync(Sort.Click(field));
    /// <summary>Applies an already validated style profile without sorting only the current page.</summary>
    public async Task SetSortAsync(DocumentSort sort)
    {
        if (closed || Catalog.IsWriting || Search?.IsWriting == true) return;
        if (!await PrepareNavigationAsync()) return;
        selectionRevision++; ClearSurface(); var style = ListStyle;
        selection.Clear(); selectionError = "";
        // Persist confirmed user intent in request order; a superseded load must not restore an older preference.
        if (display is not null) display.SetProfile(display.Profile(style) with { Sort = sort });
        if (IsShared) await Shared!.SetSortAsync(sort); else if (IsSearch) await Search!.SetSortAsync(sort); else if (IsCatalog) await Catalog.SetSortAsync(sort); else await work.SetSortAsync(sort);
        Publish();
    }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Selects one source-specific tree node, canceling the previous shared document surface immediately.</summary>
    public async Task SelectAsync(object node)
    {
        if (closed || Catalog.IsWriting || Search?.IsWriting == true) return;
        if (node is not FolderNode and not SharedFolderNode { IsPlaceholder: false } and not SearchNavigationNode { IsPlaceholder: false }
            and not CatalogNavigationNode { IsPlaceholder: false } and not CatalogDocumentNode { IsPlaceholder: false }) return;
        if (!await PrepareNavigationAsync()) return;
        switch (node)
        {
            case SharedFolderNode shared when Shared is not null && !shared.IsPlaceholder:
                Switch(false, shared: true); Catalog.Cancel(); work.DeactivateReadContext();
                if (display is not null) Shared.ConfigureSort(display.Profile(shared.Folder?.Access == SharedFolderAccess.FullAccess ? DocumentListStyle.FullAccessWork : DocumentListStyle.SharedWork).Sort);
                await Shared.SelectAsync(shared); break;
            case SearchNavigationNode found when Search is not null && !found.IsPlaceholder:
                Switch(false, true); Catalog.Cancel(); work.DeactivateReadContext();
                if (display is not null) Search.ConfigureSort(display.Profile(found.QueryId is null ? DocumentListStyle.Found : DocumentListStyle.SavedQuery).Sort);
                await Search.SelectAsync(found, Catalog.Preferences?.CurrentOrganizationId); break;
            case FolderNode folder:
                Switch(false); Catalog.Cancel(); if (display is not null) work.ConfigureSort(display.Profile(folder.CanManageWork ? DocumentListStyle.Work : DocumentListStyle.SharedWork).Sort);
                await work.SelectFolderAsync(folder); break;
            case CatalogNavigationNode catalog when !catalog.IsPlaceholder:
                Switch(true); work.DeactivateReadContext();
                if (display is not null) Catalog.ConfigureSort(display.Profile(DocumentListStyle.Catalog).Sort);
                if (Catalog.Preferences is null) await Catalog.RefreshAsync();
                if (!closed && Catalog.CanNavigate) await Catalog.NavigateAsync(catalog.Item.Path); break;
            case CatalogDocumentNode pinned when !pinned.IsPlaceholder:
                Switch(true); work.DeactivateReadContext(); if (display is not null) Catalog.ConfigureSort(display.Profile(DocumentListStyle.Document).Sort);
                await Catalog.SelectPinnedAsync(pinned); break;
        }
        Publish();
    }
    /// <summary>Loads only one expanded catalog branch; placeholder nodes are never treated as archive roots.</summary>
    public async Task ExpandAsync(CatalogNavigationNode node)
    {
        if (closed || node.IsPlaceholder || node.Loaded || !expansions.Add(node.Item.Path)) return;
        var path = node.Item.Path;
        try
        {
            if (Catalog.Preferences is null) { await Catalog.RefreshAsync(); node = Catalog.Roots.FirstOrDefault() ?? node; }
            if (!closed && Catalog.CanNavigate) { await Catalog.ChildrenAsync(node); node.IsExpanded = true; }
        }
        finally { expansions.Remove(path); }
    }
    /// <summary>Routes a captured current-page selection; recycled rows cannot redirect reads or mutations.</summary>
    public async Task SelectDocumentsAsync(IReadOnlyList<ArchiveDocumentRow> rows)
    {
        if (closed || rows.Any(row => !Documents.Any(current => ReferenceEquals(current, row)))) return;
        if (!await PrepareNavigationAsync()) return;
        if (rows.Any(row => !Documents.Any(current => ReferenceEquals(current, row)))) return;
        try { selection.ReplaceVisible(Documents, rows); selectionError = ""; }
        catch (ArgumentException) { selectionError = "Можно выбрать не более 1000 документов одного списка. Снимите прежнее выделение или очистите его."; Publish(); return; }
        long revision = ++selectionRevision;
        linkCapability.Cancel(); HasDocumentLinks = false; Publish();
        if (IsWork) { await work.SelectDocumentsAsync(rows.Where(x => x.Work is not null).Select(x => x.Work!).ToArray(), selection.Count == 1); await LoadLinkCapabilityAsync(revision); return; }
        ClearSurface();
        if (rows.Count != 1 || selection.Count != 1) { if (IsShared) Shared!.ClearDocumentSelection(); else if (IsSearch) Search!.ClearDocumentSelection(); else Catalog.ClearDocumentSelection(); Publish(); return; }
        if (IsShared) await Shared!.SelectDocumentAsync(rows[0].DocumentId); else if (IsSearch) await Search!.SelectDocumentAsync(rows[0].DocumentId); else await Catalog.SelectDocumentAsync(rows[0].DocumentId);
        if (closed || revision != selectionRevision || IsWork || Details is not { } details || ReadContext is not { } context) return;
        await LoadSurfaceAsync(revision);
    }
    /// <summary>Refreshes only the active context; catalog initialization remains explicit through settings.</summary>
    public async Task RefreshAsync()
    {
        if (IsExternalFile) { Publish(); return; }
        if (closed || Catalog.IsWriting || Search?.IsWriting == true) return;
        if (!await PrepareNavigationAsync()) return;
        var chosen = VisibleSelection; var oldRows = Documents;
        var previousContext = ReadContext;
        long revision = ++selectionRevision; ClearSurface();
        if (IsShared) { await Shared!.RefreshAsync(); await LoadSurfaceAsync(revision); }
        else if (IsSearch) { await Search!.RefreshAsync(); await LoadSurfaceAsync(revision); }
        else if (IsCatalog) { await Catalog.RefreshCurrentAsync(); await LoadSurfaceAsync(revision); }
        else await work.RefreshCurrentAsync();
        if (!IsShared && Shared?.Loaded == true) await Shared.RefreshAsync();
        if (revision == selectionRevision)
        {
            ReconcileSelection();
            if (selection.Count == 0 && chosen.Count == 1 && Equals(previousContext, ReadContext) && !IsBusy && Error.Length == 0)
                SelectSurvivingNeighbour(oldRows, chosen[0]);
            await RestoreSingleSelectionAsync();
        }
    }
    /// <summary>Returns through the catalog history in the shared workspace, canceling any former Work read context.</summary>
    public async Task BackAsync()
    {
        if (closed || Search?.IsWriting == true || !Catalog.CanGoBack) return;
        if (!await PrepareNavigationAsync()) return;
        Switch(true); work.DeactivateReadContext();
        if (display is not null) Catalog.ConfigureSort(display.Profile(Catalog.BackContext is DocumentNodeContext ? DocumentListStyle.Document : DocumentListStyle.Catalog).Sort);
        await Catalog.BackAsync(); Publish();
    }
    /// <summary>Completes MenuList's Show in catalog: confirm the existing-field pin write, then select its authorized root.</summary>
    public async Task PinAndSelectAsync(int documentId)
    {
        if (closed || Search?.IsWriting == true || Catalog.IsBusy || Catalog.RequiresReconciliation) return;
        if (!await PrepareNavigationAsync()) return;
        await Catalog.PinAsync(documentId, true);
        if (!closed && !Catalog.RequiresReconciliation && Catalog.PinnedNodes.FirstOrDefault(x => x.DocumentId == documentId) is { } node) await SelectAsync(node);
    }
    /// <summary>Displays the controller's confirmed settings/write outcome without issuing a navigation read that would overwrite its error.</summary>
    private void ShowCatalogState() { if (closed || Catalog.IsWriting || Search?.IsWriting == true) return; Switch(true); work.DeactivateReadContext(); }
    /// <summary>Reconciles notifications through the current owner; unchanged catalog media keep their page/zoom and message viewport.</summary>
    /// <remarks>Main's notification consumer owns this Task and phase cancellation. The catalog's queue serializes
    /// authoritative reads; changed/revoked metadata clears media, while unchanged metadata refreshes only messages.
    /// No UDP hint is treated as a document snapshot or permission.</remarks>
    public async Task ReconcileExternalAsync(NotificationBatch batch, CancellationToken token)
    {
        if (IsExternalFile) return;
        if (closed || IsBusy || IsCardBusy || token.IsCancellationRequested) return;
        long revision = selectionRevision;
        if (IsWork) { await work.ReconcileExternalAsync(batch, token); if (Shared?.Loaded == true) await Shared.RefreshAsync(token); if (!token.IsCancellationRequested && revision == selectionRevision) ReconcileSelection(); await LoadLinkCapabilityAsync(revision, token); return; }
        var previous = Details; var context = ReadContext;
        if (IsShared) await Shared!.RefreshAsync(token); else if (IsSearch) await Search!.RefreshAsync(token); else await Catalog.RefreshCurrentAsync(token);
        if (closed || revision != selectionRevision || token.IsCancellationRequested || IsWork) return;
        ReconcileSelection();
        if (previous?.DocumentId != Details?.DocumentId || context != ReadContext) { ClearSurface(); await LoadSurfaceAsync(revision, token); }
        else if (Details is { } current && ReadContext is { } currentContext)
        {
            bool refreshImage = previous?.MainImageId != current.MainImageId || previous?.ModifiedAt != current.ModifiedAt || previous?.SavedAt != current.SavedAt ||
                batch.Notifications.Any(x => x.Kind == DatabaseNotificationKind.Document && x.DocumentId == current.DocumentId);
            await Task.WhenAll(work.Messages?.RefreshCurrentAsync(token) ?? Task.CompletedTask, LoadLinkCapabilityAsync(revision, token),
                refreshImage ? work.Preview?.RefreshContextAsync(currentContext, current, token) ?? Task.CompletedTask : Task.CompletedTask);
        }
    }
    /// <summary>Pages the common DocGrid without carrying the previous card or assuming work membership.</summary>
    public async Task PageAsync(int direction)
    { if (closed || !await PrepareNavigationAsync()) return; long version = ++selectionRevision; ClearSurface(); if (IsShared) await Shared!.PageAsync(direction); else if (IsSearch) await Search!.PageAsync(direction); else if (IsCatalog) await Catalog.PageAsync(direction); else await work.ChangePageAsync(direction); if (!closed && version == selectionRevision && !IsBusy) await RestoreSingleSelectionAsync(); }
    /// <summary>Extends the visible list without leaving the current document or clearing its editor.</summary>
    public Task LoadMoreAsync() => closed || IsExternalFile || IsBusy || !HasMore ? Task.CompletedTask :
        IsShared ? Shared!.LoadMoreAsync() : IsSearch ? Search!.LoadMoreAsync() : IsCatalog ? Catalog.LoadMoreAsync() : work.LoadMoreAsync();
    private Task RestoreSingleSelectionAsync() => selection.Count == 1 && VisibleSelection.Count == 1 ? SelectDocumentsAsync(VisibleSelection) : Task.CompletedTask;
    /// <summary>Keeps the next visible row after a removed single selection; never fetches a hidden successor's card.</summary>
    private void SelectSurvivingNeighbour(IReadOnlyList<ArchiveDocumentRow> previous, ArchiveDocumentRow removed)
    {
        int index = previous.ToList().FindIndex(x => x.AutomationId == removed.AutomationId);
        var candidates = previous.Skip(index + 1).Concat(previous.Take(Math.Max(0, index)).Reverse());
        var row = candidates.Select(old => Documents.FirstOrDefault(current => current.AutomationId == old.AutomationId)).FirstOrDefault(current => current is not null)
            ?? Documents.FirstOrDefault();
        if (row is not null) { selection.ReplaceVisible(Documents, [row]); Publish(); }
    }
    /// <summary>Cancels current owned reads; an uncertain catalog write remains quarantined.</summary>
    public void Cancel() { if (IsShared) Shared!.Cancel(); else if (IsSearch) Search!.Cancel(); else if (IsCatalog) Catalog.Cancel(); else work.Cancel(); }
    /// <summary>Switches to catalog with the original root hint outside catalog, or the captured current catalog path.</summary>
    public async Task GoToCatalogAsync(int? documentId = null, int? personId = null)
    {
        if (closed || Catalog.IsWriting || Search?.IsWriting == true || !await PrepareNavigationAsync()) return;
        var sourceHint = IsCatalog && !Catalog.IsDocumentNode ? Catalog.Path : CatalogPath.Root;
        Switch(true); long revision = selectionRevision; work.DeactivateReadContext();
        if (display is not null) Catalog.ConfigureSort(display.Profile(DocumentListStyle.Catalog).Sort);
        if (Catalog.Preferences is null) await Catalog.RefreshAsync();
        if (closed || revision != selectionRevision || !Catalog.CanNavigate) return;
        if (documentId is { } id) await Catalog.GoToDocumentAsync(id, personId, sourceHint);
        else await Catalog.NavigateAsync(CatalogPath.Root);
        Publish();
        if (revision == selectionRevision) AdoptCurrentDocument();
        await LoadSurfaceAsync(revision);
    }
    /// <summary>Navigates an explicit legacy path through the existing guard and catalog authority, without a Work fallback.</summary>
    public async Task<bool> GoToCatalogPathAsync(CatalogPath path, CancellationToken token)
    {
        if (closed || Catalog.IsWriting || Search?.IsWriting == true || !await PrepareNavigationAsync(token)) return false;
        Switch(true); long revision = selectionRevision; work.DeactivateReadContext();
        if (display is not null) Catalog.ConfigureSort(display.Profile(DocumentListStyle.Catalog).Sort);
        if (Catalog.Preferences is null) await Catalog.RefreshAsync();
        token.ThrowIfCancellationRequested();
        if (closed || revision != selectionRevision || !Catalog.CanNavigate) return false;
        await Catalog.NavigateAsync(path); Publish();
        token.ThrowIfCancellationRequested();
        if (closed || revision != selectionRevision || Catalog.Path != path || !Catalog.CanNavigate) return false;
        AdoptCurrentDocument(); await LoadSurfaceAsync(revision, token); return true;
    }

    /// <summary>Starts media only for the current confirmed typed metadata context; each provider rechecks access.</summary>
    private async Task LoadSurfaceAsync(long revision, CancellationToken cancellationToken = default)
    {
        if (!closed && !cancellationToken.IsCancellationRequested && revision == selectionRevision && !IsWork && Details is { } details && ReadContext is { } context)
        {
            Task Image() => work.Preview?.SelectContextAsync(context, details, cancellationToken) ?? Task.CompletedTask;
            Task Messages() => work.Messages?.SelectContextAsync(context, details.DocumentId, cancellationToken) ?? Task.CompletedTask;
            bool Current() => !closed && !cancellationToken.IsCancellationRequested && revision == selectionRevision && !IsWork && ReadContext == context && Details?.DocumentId == details.DocumentId;
            Task Content() => work.Preview is { } viewport ? viewport.RunContentSelectionAsync(Image, Messages, Current) : Messages();
            await Task.WhenAll(Content(), LoadLinkCapabilityAsync(revision, cancellationToken));
        }
    }
    private void Switch(bool catalog, bool search = false, bool shared = false) { IsExternalFile = false; ClearExternalFileSelection(); selectionRevision++; selection.Clear(); selectionError = ""; ClearSurface(); if (!search) Search?.Cancel(); if (!shared) Shared?.Cancel(); IsCatalog = catalog; IsSearch = search; IsShared = shared; workPage = null; catalogPage = null; searchPage = null; sharedPage = null; Publish(); }
    private void ClearSurface() { linkCapability.Cancel(); HasDocumentLinks = false; work.ReadMarks?.CancelAutomatic(); work.Preview?.Clear(); work.Messages?.Clear(); }
    /// <summary>A small presence read runs independently of media; cancellation and revision checks reject recycled-card results.</summary>
    private Task LoadLinkCapabilityAsync(long revision, CancellationToken cancellationToken = default)
    {
        if (closed || revision != selectionRevision || Details is not { } details || ReadContext is not { } context) return Task.CompletedTask;
        return linkCapability.RunAsync(token => Catalog.HasDirectLinksAsync(context, details.DocumentId, token),
            value => { if (revision == selectionRevision) { HasDocumentLinks = value; Publish(); } },
            _ => { HasDocumentLinks = false; Publish(); }, _ => { }, cancellationToken);
    }
    private void Changed(object? sender, PropertyChangedEventArgs args) => Publish();
    private void ReadMarksChanged(object? sender, PropertyChangedEventArgs args) { if (!closed && work.ReadMarks?.IsBusy == false) ReconcileSelection(); }
    /// <summary>Completes an explicitly confirmed saved-query review and refreshes the selected document surface.</summary>
    public async Task ConfirmSearchAsync() { if (closed || !IsSearch || Search is null || !await PrepareNavigationAsync()) return; long version = ++selectionRevision; ClearSurface(); await Search.ConfirmAsync(); await LoadSurfaceAsync(version); }
    /// <summary>Successful search navigates to the operator's persisted Found root in the common grid.</summary>
    public Task ShowFoundAsync(int employeeId) => Search?.Roots.FirstOrDefault(x => x.EmployeeId == employeeId) is { } root ? SelectAsync(root) : Task.CompletedTask;
    /// <summary>Clears the captured document surface before removing one own Found membership; a saved query is never mutated.</summary>
    public async Task RemoveFoundAsync(int documentId)
    {
        if (closed || !IsSearch || Search?.CanRemove != true || Documents.All(x => x.DocumentId != documentId)) return;
        if (!await PrepareNavigationAsync()) return;
        selectionRevision++; ClearSurface(); await Search.RemoveAsync(documentId); ReconcileSelection();
    }
    /// <summary>Reconciles a completed authoritative refresh; never issues bypass reads for retained off-page IDs.</summary>
    public void ReconcileSelection() { selection.Reconcile(Documents); selectionError = ""; Publish(); }
    /// <summary>Adopts a controller-selected visible card after explicit navigation/send-next, without probing off-page IDs.</summary>
    /// <remarks>Main calls this after observing the owning action; an unavailable card clears the selection.
    /// It changes selection state only. Metadata/media were already loaded through their authorized source.</remarks>
    public void AdoptCurrentDocument()
    {
        if (closed) return;
        var row = Details is { } card ? Documents.FirstOrDefault(x => x.DocumentId == card.DocumentId) : null;
        selection.Clear(); if (row is not null) selection.ReplaceVisible(Documents, [row]); selectionError = ""; Publish();
    }
    /// <summary>Publishes neutral state; page reference checks avoid resetting selection on unrelated busy/progress notifications.</summary>
    private void Publish()
    {
        if (IsApplyingState) return;
        IsApplyingState = true;
        try
        {
            Search?.SetOwners(work.Folders);
            if (!ReferenceEquals(sharedRoots, Shared?.Roots) || !ReferenceEquals(searchRoots, Search?.Roots) || !ReferenceEquals(workRoots, work.Folders) || !ReferenceEquals(catalogRoots, Catalog.Roots) || !ReferenceEquals(pinnedRoots, Catalog.PinnedNodes))
            {
                sharedRoots = Shared?.Roots; searchRoots = Search?.Roots; workRoots = work.Folders; catalogRoots = Catalog.Roots; pinnedRoots = Catalog.PinnedNodes; Folders.Clear();
                foreach (var node in work.Folders) Folders.Add(node); if (Search is not null) foreach (var node in Search.Roots) Folders.Add(node); foreach (var node in Catalog.PinnedNodes) Folders.Add(node); foreach (var node in Catalog.Roots) Folders.Add(node);
                foreach (var node in externalRoots) Folders.Add(node);
                foreach (var node in fileRoots) Folders.Add(node);
            }
            if (IsShared && !ReferenceEquals(sharedPage, Shared!.Documents)) { Documents = ProjectRows(sharedPage, Shared.Documents, ArchiveDocumentRow.FromShared); sharedPage = Shared.Documents; }
            else if (IsSearch && !ReferenceEquals(searchPage, Search!.Documents)) { Documents = ProjectRows(searchPage, Search.Documents, ArchiveDocumentRow.From); searchPage = Search.Documents; }
            else if (IsCatalog && !ReferenceEquals(catalogPage, Catalog.Documents)) { Documents = ProjectRows(catalogPage, Catalog.Documents, ArchiveDocumentRow.From); catalogPage = Catalog.Documents; }
            else if (IsWork && !ReferenceEquals(workPage, work.Documents)) { Documents = ProjectRows(workPage, work.Documents, ArchiveDocumentRow.From); workPage = work.Documents; }
            selection.SetContext(ReadContext, Sort); selection.ObservePage(Documents);
            PropertyChanged?.Invoke(this, new(null));
        }
        finally { IsApplyingState = false; }
    }
    private IReadOnlyList<ArchiveDocumentRow> ProjectRows<T>(IReadOnlyList<T>? previous, IReadOnlyList<T> next, Func<T, ArchiveDocumentRow> project) where T : class
    {
        bool append = previous is not null && previous.Count == Documents.Count && next.Count >= previous.Count;
        for (int i = 0; append && i < previous!.Count; i++) append = ReferenceEquals(previous[i],next[i]);
        return append ? Documents.Concat(next.Skip(previous!.Count).Select(project)).ToArray() : next.Select(project).ToArray();
    }
    /// <summary>Drains the catalog queue before its stand store is disposed; work/media lifetime remains with ArchiveViewModel.</summary>
    public async ValueTask DisposeAsync() { if (closed) return; closed = true; await CloseNavigationAsync(); selectionRevision++; selection.Clear(); work.PropertyChanged -= Changed; Catalog.PropertyChanged -= Changed; if (work.ReadMarks is { } marks) marks.PropertyChanged -= ReadMarksChanged; if (Shared is not null) { Shared.PropertyChanged -= Changed; await Shared.DisposeAsync(); } if (Search is not null) { Search.PropertyChanged -= Changed; await Search.DisposeAsync(); } await linkCapability.DisposeAsync(); await Catalog.DisposeAsync(); }
}
