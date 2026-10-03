namespace DocView.Domain;

/// <summary>Distinguishes stored image content from electronic document data without inventing an image for a web form.</summary>
public enum ContentVariantKind
{
    /// <summary>A persisted TIFF/PDF image identity, including old and printed versions.</summary>
    Image,
    /// <summary>Existing electronic data belonging to the document; rendering is an integration responsibility.</summary>
    ElectronicData
}

/// <summary>Stable variant identity used by selection and per-window view restoration.</summary>
/// <remarks>Image Value is an image ID; electronic Value is its document ID. Neither identity grants authorization.</remarks>
public readonly record struct DocumentContentKey(ContentVariantKind Kind,int Value);

/// <summary>Immutable stored image facts used to distinguish versions and reject stale page requests.</summary>
/// <remarks>Original storage is a business location for the paper original, not an editable format flag.
/// Saved/modified times retain provider semantics. No paths, file resources or database handles belong here.</remarks>
public sealed record DocumentImageMetadata(int ImageId,int DocumentId,DateTime SavedAt,int SavedBy,
    DateTime ModifiedAt,int ModifiedBy,int OriginalStorageId,DateTime StorageModifiedAt,int StorageModifiedBy,
    string Format,int Pages,long Bytes,int? PrintedFormId,string PrintedFormName)
{
    /// <summary>Stable image identity; revision is carried by the complete immutable record rather than just its ID.</summary>
    public DocumentContentKey Key=>new(ContentVariantKind.Image,ImageId);
    /// <summary>The image is a saved rendition of a named printed form.</summary>
    public bool IsPrinted=>PrintedFormId is >0;
    /// <summary>The paper original has a recorded storage location; it does not imply file ownership or write rights.</summary>
    public bool HasOriginal=>OriginalStorageId!=0;
}

/// <summary>One ordered user-visible variant; all images keep their own revision and the main pointer remains independent.</summary>
public sealed record DocumentContentVariant(DocumentContentKey Key,DocumentImageMetadata? Image,bool IsMain);

/// <summary>Authorized content metadata, separate from physical archive-copy availability.</summary>
/// <remarks>Used by content browsing, multiwindow selection and future edit/save workflows.
/// Missing main pointer does not mean the document has no images. Catalog reads never change that pointer.</remarks>
public sealed record DocumentContentSnapshot(int DocumentId,int? MainImageId,bool HasElectronicData,
    IReadOnlyList<DocumentImageMetadata> Images)
{
    /// <summary>Preserves legacy ordinary/printed grouping and saved-date/ID order, followed by electronic data.</summary>
    public IReadOnlyList<DocumentContentVariant> Variants()=>Images.OrderBy(x=>x.IsPrinted)
        .ThenByDescending(x=>x.SavedAt).ThenByDescending(x=>x.ImageId)
        .Select(x=>new DocumentContentVariant(x.Key,x,x.ImageId==MainImageId))
        .Concat(HasElectronicData?[new(new(ContentVariantKind.ElectronicData,DocumentId),null,false)]:[]).ToArray();

    /// <summary>Retains an accessible selection; otherwise uses legacy main, electronic-data, first priority.</summary>
    /// <remarks>DIV-062 preserves intent during external refresh, without retaining a revoked variant or its pixels.</remarks>
    public DocumentContentKey? Select(DocumentContentKey? previous)
    {
        var variants=Variants();return variants.FirstOrDefault(x=>x.Key==previous)?.Key
            ??variants.FirstOrDefault(x=>x.IsMain)?.Key
            ??variants.FirstOrDefault(x=>x.Key.Kind==ContentVariantKind.ElectronicData)?.Key
            ??variants.FirstOrDefault()?.Key;
    }
}
