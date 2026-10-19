using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Bounded selection across pages of one captured source; row snapshots never confer permissions.</summary>
/// <remarks>Workspace owns this state on its presentation context. Context/order changes invalidate all
/// selections; page changes preserve explicitly selected identities. Provider commands recheck authorization.
/// Only the current page may propose new rows, preventing recycled or old-generation containers from selecting.
/// Refresh retains only the authoritative visible intersection, see DIV-055. No reads, WPF or background tasks.</remarks>
public sealed class WorkspaceSelection
{
    private readonly Dictionary<string,ArchiveDocumentRow> selected=new(StringComparer.Ordinal);
    private DocumentReadContext? context;
    private DocumentSort sort=DocumentSort.Default;
    /// <summary>Existing Application batch bound, applied across pages instead of silently dropping excess rows.</summary>
    public const int MaximumCount=1000;
    /// <summary>Explicitly selected source rows, including off-page rows; callers receive a detached snapshot.</summary>
    public IReadOnlyList<ArchiveDocumentRow> Rows=>Array.AsReadOnly(selected.Values.ToArray());
    /// <summary>Selection count without allocating a command snapshot during UI progress publication.</summary>
    public int Count=>selected.Count;
    /// <summary>Changes the source/order epoch; a null source cannot retain a selection.</summary>
    public void SetContext(DocumentReadContext? value,DocumentSort order)
    {if(value is null||!Equals(context,value)||!sort.Equals(order))selected.Clear();context=value;sort=order;}
    /// <summary>Atomically replaces only the current page's choices, preserving off-page IDs in the same source.</summary>
    public void ReplaceVisible(IReadOnlyList<ArchiveDocumentRow> page,IReadOnlyList<ArchiveDocumentRow> choices)
    {
        if(context is null&&choices.Count>0)throw new InvalidOperationException("No current selection source.");
        if(choices.Any(row=>!page.Any(current=>ReferenceEquals(current,row)))||choices.Select(x=>x.AutomationId).Distinct().Count()!=choices.Count)
            throw new ArgumentException("Selection belongs to another page generation.");
        var pageIds=page.Select(x=>x.AutomationId).ToHashSet(StringComparer.Ordinal);
        int count=selected.Keys.Count(id=>!pageIds.Contains(id))+choices.Count;
        if(count>MaximumCount)throw new ArgumentException("Selection exceeds the application batch bound.");
        foreach(var id in pageIds)selected.Remove(id);foreach(var row in choices)selected[row.AutomationId]=row;
    }
    /// <summary>Maps retained identities to new current-page row instances without carrying old visual containers.</summary>
    public IReadOnlyList<ArchiveDocumentRow> Visible(IReadOnlyList<ArchiveDocumentRow> page)=>page.Where(row=>selected.ContainsKey(row.AutomationId)).ToArray();
    /// <summary>Refreshes retained current-page metadata; late/foreign pages are excluded by the owning controller.</summary>
    public void ObservePage(IReadOnlyList<ArchiveDocumentRow> page)
    {foreach(var row in page)if(selected.ContainsKey(row.AutomationId))selected[row.AutomationId]=row;}
    /// <summary>After authoritative refresh/write, removes off-page or absent rows without probing hidden metadata.</summary>
    public void Reconcile(IReadOnlyList<ArchiveDocumentRow> page)
    {var ids=page.Select(x=>x.AutomationId).ToHashSet(StringComparer.Ordinal);foreach(var id in selected.Keys.Where(x=>!ids.Contains(x)).ToArray())selected.Remove(id);ObservePage(page);}
    /// <summary>Explicit user clear or owner shutdown releases all retained row snapshots.</summary>
    public void Clear()=>selected.Clear();
}
