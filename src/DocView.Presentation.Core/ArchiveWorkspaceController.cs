using System.Collections.ObjectModel;
using System.ComponentModel;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>One row in the legacy shared DocGrid, retaining its source identity without inventing work placements.</summary>
/// <remarks>Only Work is eligible for existing work/read-mark actions. Catalog rows have their own selectors;
/// mapping is bounded by the current server page and creates no visual containers.</remarks>
public sealed record ArchiveDocumentRow(int DocumentId,string Title,string TypeName,string Number,DateTime? DocumentDate,
    string Description,bool IsRead,string AccountingMarks,DateTime? MessageAt,string AutomationId,WorkDocument? Work)
{
    /// <summary>Projects an authorized work row, preserving the historical automation selector.</summary>
    public static ArchiveDocumentRow From(WorkDocument row)=>new(row.DocumentId,row.Title,row.TypeName,row.Number,row.DocumentDate,
        row.Description,row.IsRead,row.AccountingMarks,row.MessageAt,$"Document.{row.WorkItemId}",row);
    /// <summary>Projects an archive row; a document code does not become a WorkItemId.</summary>
    public static ArchiveDocumentRow From(CatalogDocument row)=>new(row.DocumentId,row.Title,row.TypeName,row.Number,row.DocumentDate,
        row.Description,row.IsRead,row.AccountingMarks,null,$"Catalog.Document.{row.DocumentId}",null);
}

/// <summary>Portable MVC coordinator for the legacy shared navigation tree, DocGrid and document surface.</summary>
/// <remarks>The View calls and awaits methods on its context. Catalog owns a bounded queue; work owns its existing
/// request slots. Context switches cancel old reads and invalidate selection continuations. Preview/messages
/// remain owned by ArchiveViewModel; this coordinator owns/drains only Catalog and its subscriptions.
/// It performs no SQL, decoding, read marks or work mutations.</remarks>
public sealed class ArchiveWorkspaceController : INotifyPropertyChanged,IAsyncDisposable
{
    private readonly ArchiveViewModel work;
    private long selectionRevision;
    private IReadOnlyList<WorkDocument>? workPage;
    private IReadOnlyList<CatalogDocument>? catalogPage;
    private IReadOnlyList<FolderNode>? workRoots;
    private IReadOnlyList<CatalogNavigationNode>? catalogRoots;
    private IReadOnlyList<CatalogDocumentNode>? pinnedRoots;
    private bool closed;
    private readonly HashSet<CatalogPath> expansions=[];
    /// <summary>Creates one coordinator for one main window; does not eagerly read the catalog.</summary>
    public ArchiveWorkspaceController(ArchiveViewModel work,CatalogController catalog)
    {this.work=work;Catalog=catalog;work.PropertyChanged+=Changed;catalog.PropertyChanged+=Changed;Publish();}
    /// <summary>Independent archive navigation/settings/grant controller; never controls work-folder rights.</summary>
    public CatalogController Catalog {get;}
    /// <summary>Catalog and work roots share the same legacy TreeView; collections are replaced only when identities change.</summary>
    public ObservableCollection<object> Folders {get;}=[];
    /// <summary>Current bounded shared-list projection, with explicit row capabilities.</summary>
    public IReadOnlyList<ArchiveDocumentRow> Documents {get;private set;}=[];
    /// <summary>The shared View currently displays catalog data instead of work data.</summary>
    public bool IsCatalog {get;private set;}
    /// <summary>True only while publishing a confirmed projection; View binding updates must not become new navigation commands.</summary>
    public bool IsApplyingState {get;private set;}
    /// <summary>Current authorized metadata for the common document surface.</summary>
    public DocumentDetails? Details=>IsCatalog?Catalog.Details:work.Details;
    /// <summary>Actual source context for an authorized shared-grid card, with no fabricated work membership.</summary>
    public DocumentReadContext? ReadContext=>IsCatalog?Catalog.ReadContext:work.SelectedFolder is {} folder?new WorkDocumentContext(folder.Key):null;
    /// <summary>Current navigation progress.</summary>
    public string Status=>IsCatalog?Catalog.Status:work.Status;
    /// <summary>Sanitized work errors; catalog reports safe errors in Status.</summary>
    public string Error=>IsCatalog?"":work.Error;
    /// <summary>Current list operation owns its corresponding request slot.</summary>
    public bool IsBusy=>IsCatalog?Catalog.IsBusy:work.IsBusy;
    /// <summary>Current metadata loading state.</summary>
    public bool IsCardBusy=>IsCatalog?Catalog.IsBusy:work.IsCardBusy;
    /// <summary>Current bounded list offset.</summary>
    public int Offset=>IsCatalog?Catalog.Offset:work.Offset;
    /// <summary>Current list look-ahead capability.</summary>
    public bool HasMore=>IsCatalog?Catalog.HasMore:work.HasMore;
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Selects one source-specific tree node, canceling the previous shared document surface immediately.</summary>
    public async Task SelectAsync(object node)
    {
        if(closed||Catalog.IsWriting)return;
        switch(node)
        {
            case FolderNode folder:
                Switch(false);Catalog.Cancel();await work.SelectFolderAsync(folder);break;
            case CatalogNavigationNode catalog when !catalog.IsPlaceholder:
                Switch(true);work.DeactivateReadContext();
                if(Catalog.Preferences is null)await Catalog.RefreshAsync();
                if(!closed&&Catalog.CanNavigate)await Catalog.NavigateAsync(catalog.Item.Path);break;
            case CatalogDocumentNode pinned when !pinned.IsPlaceholder:
                Switch(true);work.DeactivateReadContext();await Catalog.SelectPinnedAsync(pinned);break;
        }
        Publish();
    }
    /// <summary>Loads only one expanded catalog branch; placeholder nodes are never treated as archive roots.</summary>
    public async Task ExpandAsync(CatalogNavigationNode node)
    {
        if(closed||node.IsPlaceholder||node.Loaded||!expansions.Add(node.Item.Path))return;
        var path=node.Item.Path;
        try
        {
            if(Catalog.Preferences is null){await Catalog.RefreshAsync();node=Catalog.Roots.FirstOrDefault()??node;}
            if(!closed&&Catalog.CanNavigate){await Catalog.ChildrenAsync(node);node.IsExpanded=true;}
        }
        finally{expansions.Remove(path);}
    }
    /// <summary>Routes a captured current-page selection; recycled rows cannot redirect reads or mutations.</summary>
    public async Task SelectDocumentsAsync(IReadOnlyList<ArchiveDocumentRow> rows)
    {
        if(closed||rows.Any(row=>!Documents.Contains(row)))return;
        long revision=++selectionRevision;
        if(!IsCatalog){await work.SelectDocumentsAsync(rows.Where(x=>x.Work is not null).Select(x=>x.Work!).ToArray());return;}
        ClearSurface();
        if(rows.Count!=1){Catalog.ClearDocumentSelection();return;}
        await Catalog.SelectDocumentAsync(rows[0].DocumentId);
        if(closed||revision!=selectionRevision||!IsCatalog||Catalog.Details is not {} details||Catalog.ReadContext is not {} context)return;
        await Task.WhenAll(work.Messages?.SelectContextAsync(context,details.DocumentId)??Task.CompletedTask,
            work.Preview?.SelectContextAsync(context,details)??Task.CompletedTask);
    }
    /// <summary>Refreshes only the active context; catalog initialization remains explicit through settings.</summary>
    public async Task RefreshAsync()
    {
        if(closed||Catalog.IsWriting)return;
        long revision=++selectionRevision;ClearSurface();
        if(IsCatalog){await Catalog.RefreshCurrentAsync();await LoadSurfaceAsync(revision);}
        else await work.RefreshAsync();
    }
    /// <summary>Returns through the catalog history in the shared workspace, canceling any former Work read context.</summary>
    public async Task BackAsync()
    {if(closed||!Catalog.CanGoBack)return;Switch(true);work.DeactivateReadContext();await Catalog.BackAsync();}
    /// <summary>Pages the common DocGrid without carrying the previous card or assuming work membership.</summary>
    public async Task PageAsync(int direction)
    {if(closed)return;selectionRevision++;ClearSurface();if(IsCatalog)await Catalog.PageAsync(direction);else await work.ChangePageAsync(direction);}
    /// <summary>Cancels current owned reads; an uncertain catalog write remains quarantined.</summary>
    public void Cancel(){if(IsCatalog)Catalog.Cancel();else work.Cancel();}
    /// <summary>Switches to the catalog and resolves an authorized document under unchanged preferences.</summary>
    public async Task GoToCatalogAsync(int? documentId=null,int? personId=null)
    {
        if(closed||Catalog.IsWriting)return;Switch(true);long revision=selectionRevision;work.DeactivateReadContext();
        if(Catalog.Preferences is null)await Catalog.RefreshAsync();
        if(closed||revision!=selectionRevision||!Catalog.CanNavigate)return;
        if(documentId is {} id)await Catalog.GoToDocumentAsync(id,personId);
        else await Catalog.NavigateAsync(CatalogPath.Root);
        Publish();
        await LoadSurfaceAsync(revision);
    }
    /// <summary>Starts media only for the current confirmed typed metadata context; each provider rechecks access.</summary>
    private async Task LoadSurfaceAsync(long revision)
    {
        if(!closed&&revision==selectionRevision&&IsCatalog&&Catalog.Details is {} details&&Catalog.ReadContext is {} context)
        {
            await Task.WhenAll(work.Messages?.SelectContextAsync(context,details.DocumentId)??Task.CompletedTask,
                work.Preview?.SelectContextAsync(context,details)??Task.CompletedTask);
        }
    }
    private void Switch(bool catalog){selectionRevision++;ClearSurface();IsCatalog=catalog;workPage=null;catalogPage=null;Publish();}
    private void ClearSurface(){work.ReadMarks?.CancelAutomatic();work.Preview?.Clear();work.Messages?.Clear();}
    private void Changed(object? sender,PropertyChangedEventArgs args)=>Publish();
    /// <summary>Publishes neutral state; page reference checks avoid resetting selection on unrelated busy/progress notifications.</summary>
    private void Publish()
    {
        IsApplyingState=true;
        try
        {
        if(!ReferenceEquals(workRoots,work.Folders)||!ReferenceEquals(catalogRoots,Catalog.Roots)||!ReferenceEquals(pinnedRoots,Catalog.PinnedNodes))
        {workRoots=work.Folders;catalogRoots=Catalog.Roots;pinnedRoots=Catalog.PinnedNodes;Folders.Clear();
         foreach(var node in work.Folders)Folders.Add(node);foreach(var node in Catalog.PinnedNodes)Folders.Add(node);foreach(var node in Catalog.Roots)Folders.Add(node);}
        if(IsCatalog&&!ReferenceEquals(catalogPage,Catalog.Documents)){catalogPage=Catalog.Documents;Documents=Catalog.Documents.Select(ArchiveDocumentRow.From).ToArray();}
        else if(!IsCatalog&&!ReferenceEquals(workPage,work.Documents)){workPage=work.Documents;Documents=work.Documents.Select(ArchiveDocumentRow.From).ToArray();}
        PropertyChanged?.Invoke(this,new(null));
        }
        finally{IsApplyingState=false;}
    }
    /// <summary>Drains the catalog queue before its stand store is disposed; work/media lifetime remains with ArchiveViewModel.</summary>
    public async ValueTask DisposeAsync(){if(closed)return;closed=true;selectionRevision++;work.PropertyChanged-=Changed;Catalog.PropertyChanged-=Changed;await Catalog.DisposeAsync();}
}
