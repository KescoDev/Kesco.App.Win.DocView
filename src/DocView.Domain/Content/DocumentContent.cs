namespace DocView.Domain;

/// <summary>Различает сохранённое изображение и электронные данные документа без выдуманного изображения для веб-формы.</summary>
public enum ContentVariantKind
{
    /// <summary>Сохранённый идентификатор изображения TIFF/PDF, включая старые и печатные версии.</summary>
    Image,
    /// <summary>Существующие электронные данные документа; отрисовка относится к интеграции.</summary>
    ElectronicData
}

/// <summary>Постоянный идентификатор варианта для выбора и восстановления просмотра каждого окна.</summary>
/// <remarks>Image Value is an image ID; electronic Value is its document ID. Neither identity grants authorization.</remarks>
public readonly record struct DocumentContentKey(ContentVariantKind Kind,int Value);

/// <summary>Неизменные сохранённые сведения изображения для различения версий и отклонения устаревших запросов страниц.</summary>
/// <remarks>Original storage is a business location for the paper original, not an editable format flag.
/// Saved/modified times retain provider semantics. No paths, file resources or database handles belong here.</remarks>
public sealed record DocumentImageMetadata(int ImageId,int DocumentId,DateTime SavedAt,int SavedBy,
    DateTime ModifiedAt,int ModifiedBy,int OriginalStorageId,DateTime StorageModifiedAt,int StorageModifiedBy,
    string Format,int Pages,long Bytes,int? PrintedFormId,string PrintedFormName)
{
    /// <summary>Постоянный идентификатор изображения; версия определяется всей неизменной записью, а не только её идентификатором.</summary>
    public DocumentContentKey Key=>new(ContentVariantKind.Image,ImageId);
    /// <summary>Изображение является сохранённым представлением именованной печатной формы.</summary>
    public bool IsPrinted=>PrintedFormId is >0;
    /// <summary>У бумажного оригинала зарегистрировано место хранения; это не означает владение файлом и право записи.</summary>
    public bool HasOriginal=>OriginalStorageId!=0;
}

/// <summary>Один упорядоченный видимый пользователю вариант; каждое изображение сохраняет собственную версию, основной указатель независим.</summary>
public sealed record DocumentContentVariant(DocumentContentKey Key,DocumentImageMetadata? Image,bool IsMain);

/// <summary>Разрешённые метаданные содержимого, отдельные от доступности физических архивных копий.</summary>
/// <remarks>Used by content browsing, multiwindow selection and future edit/save workflows.
/// Missing main pointer does not mean the document has no images. Catalog reads never change that pointer.</remarks>
public sealed record DocumentContentSnapshot(int DocumentId,int? MainImageId,bool HasElectronicData,
    IReadOnlyList<DocumentImageMetadata> Images)
{
    /// <summary>Сохраняет прежнюю группировку обычных и печатных изображений и порядок даты сохранения и идентификатора, затем электронные данные.</summary>
    public IReadOnlyList<DocumentContentVariant> Variants()=>Images.OrderBy(x=>x.IsPrinted)
        .ThenByDescending(x=>x.SavedAt).ThenByDescending(x=>x.ImageId)
        .Select(x=>new DocumentContentVariant(x.Key,x,x.ImageId==MainImageId))
        .Concat(HasElectronicData?[new(new(ContentVariantKind.ElectronicData,DocumentId),null,false)]:[]).ToArray();

    /// <summary>Сохраняет доступный выбор; иначе использует прежний приоритет: основное изображение, электронные данные, первый вариант.</summary>
    /// <remarks>DIV-062 preserves intent during external refresh, without retaining a revoked variant or its pixels.</remarks>
    public DocumentContentKey? Select(DocumentContentKey? previous)
    {
        var variants=Variants();return variants.FirstOrDefault(x=>x.Key==previous)?.Key
            ??variants.FirstOrDefault(x=>x.IsMain)?.Key
            ??variants.FirstOrDefault(x=>x.Key.Kind==ContentVariantKind.ElectronicData)?.Key
            ??variants.FirstOrDefault()?.Key;
    }
}
