namespace DocView.Domain;

/// <summary>Legacy link-popup child identity: document field, document type, or one exact link.</summary>
public enum DocumentLinkNodeKind
{
    /// <summary>Named document field; its linked documents load only when expanded.</summary>
    Field,
    /// <summary>Type grouping of unfield links when the configured threshold is reached.</summary>
    Type,
    /// <summary>One exact direct relation, not a recursively expandable document graph.</summary>
    Document
}
/// <summary>Provider-neutral stable identity within one captured root/direction; document nodes use link IDs.</summary>
public sealed record DocumentLinkNodeKey(DocumentLinkNodeKind Kind,int Id);
/// <summary>One authorized popup item; only Document nodes carry a target document identity.</summary>
public sealed record DocumentLinkTreeItem(DocumentLinkNodeKey Key,string Caption,int? DocumentId,bool HasChildren)
{
    /// <summary>Unformatted source metadata for a leaf; presentation owns localized caption formatting.</summary>
    public DocumentCaptionData? Document {get;init;}
}
/// <summary>Detached document naming fields used by tree/popups; no image bytes or live dependency ownership.</summary>
public sealed record DocumentCaptionData(int DocumentId,string Title,string TypeName,string Number,DateTime? DocumentDate,string Description);
/// <summary>Bounded direct child viewport; HasMore does not imply a snapshot across requests.</summary>
public sealed record DocumentLinkTreePage(IReadOnlyList<DocumentLinkTreeItem> Items,bool HasMore);
/// <summary>Immutable source MenuList display settings, separate from permissions and catalog filters.</summary>
public sealed record DocumentLinkViewPreferences
{
    /// <summary>Unfield link count at which type groups replace direct leaves; source default is 15.</summary>
    public int TypeGroupingThreshold {get;}
    /// <summary>Within a type group: 0 link order, 1 date ascending, 2 date descending.</summary>
    public int Sort {get;}
    /// <summary>Captures validated preferences; the owning presentation settings workflow supplies overrides.</summary>
    public DocumentLinkViewPreferences(int typeGroupingThreshold=15,int sort=2)
    {if(typeGroupingThreshold<0||sort is <0 or >2)throw new ArgumentOutOfRangeException(nameof(typeGroupingThreshold));TypeGroupingThreshold=typeGroupingThreshold;Sort=sort;}
}
