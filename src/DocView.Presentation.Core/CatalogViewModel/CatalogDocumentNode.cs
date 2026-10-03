using System.Collections.ObjectModel;
using System.ComponentModel;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Legacy pinned DocumentNode root or a direct Bases/Results group; never recursively expands the document graph.</summary>
/// <remarks>Roots retain stable document identity. Expansion loads at most two groups; their DocGrid pages are
/// independently lazy. Cyclic links therefore cannot create unbounded recursive tree nodes.</remarks>
public sealed class CatalogDocumentNode(int documentId,string caption,CatalogLinkDirection direction=CatalogLinkDirection.Both,bool root=true,bool placeholder=false) : INotifyPropertyChanged
{
    private bool expanded,selected;
    /// <summary>Authorized stored document identity, independent of the executing operator and archive person.</summary>
    public int DocumentId {get;}=documentId;
    /// <summary>One direct link direction, or the root union.</summary>
    public CatalogLinkDirection Direction {get;}=direction;
    /// <summary>Only roots can expand and be removed from the pinned setting.</summary>
    public bool IsRoot {get;}=root;
    /// <summary>Expansion hint, never a document or authorization context.</summary>
    public bool IsPlaceholder {get;}=placeholder;
    /// <summary>Original source display caption or group label.</summary>
    public string Caption {get;}=caption;
    /// <summary>DocumentNode headers do not represent work unread counters.</summary>
    public bool HasUnread=>false;
    /// <summary>Shared-tree selector, scoped by root/group rather than an arbitrary work ID.</summary>
    public string AutomationId=>IsPlaceholder?"Pinned.Placeholder":$"Pinned.{DocumentId}.{Direction}";
    /// <summary>At most two direct relation groups; placeholders create no eager graph reads.</summary>
    public ObservableCollection<CatalogDocumentNode> Children {get;}=root&&!placeholder?[new(documentId,"Раскрыть связи…",root:false,placeholder:true)]:[];
    /// <summary>The root's group presence has been loaded.</summary>
    public bool Loaded {get;private set;}
    /// <summary>Portable expansion state.</summary>
    public bool IsExpanded {get=>expanded;set{if(expanded==value)return;expanded=value;PropertyChanged?.Invoke(this,new(nameof(IsExpanded)));}}
    /// <summary>Restored model selection.</summary>
    public bool IsSelected {get=>selected;internal set{if(selected==value)return;selected=value;PropertyChanged?.Invoke(this,new(nameof(IsSelected)));}}
    /// <summary>Publishes only existing authorized direct groups; their expansion is deliberately disabled.</summary>
    internal void Apply(bool bases,bool results)
    {Children.Clear();if(bases)Children.Add(new(DocumentId,"Основания",CatalogLinkDirection.Bases,false));if(results)Children.Add(new(DocumentId,"Вытекающие",CatalogLinkDirection.Results,false));Loaded=true;PropertyChanged?.Invoke(this,new(null));}
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
}
