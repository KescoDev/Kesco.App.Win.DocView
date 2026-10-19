using DocView.Domain;

namespace DocView.Application;

/// <summary>Единственная локальная позиция основного просмотра, применимая только к уже повторно разрешённой совпадающей версии изображения.</summary>
public sealed record LastImageViewport(int DocumentId, int ImageId, long ModifiedTicks, long Bytes,
    int Page, int Rotation, int Resolution, double Horizontal, double Vertical)
{
    /// <summary>Исходная отметка сохранённой версии дополнительно к изменяемой отметке изменения изображения.</summary>
    public long SavedTicks { get; init; }
    /// <summary>Отклоняет неверные идентичность и геометрию и превышение ограничений до изменения существующего представления профилем.</summary>
    public void Validate()
    {
        if (DocumentId <= 0 || ImageId <= 0 || ModifiedTicks < 0 || ModifiedTicks > DateTime.MaxValue.Ticks ||
            SavedTicks < 0 || SavedTicks > DateTime.MaxValue.Ticks || Bytes < 0 ||
            Page is < 0 or > 1000000 || Rotation is < 0 or > 3 || Resolution is < 800 or > 3200 ||
            !double.IsFinite(Horizontal) || Horizontal is < 0 or > 1 || !double.IsFinite(Vertical) || Vertical is < 0 or > 1)
            throw new InvalidDataException("Invalid saved image viewport.");
    }
    /// <summary>Идентификатор служит только подсказкой; вызывающая сторона уже получила исходные разрешённые метаданные изображения.</summary>
    public bool Matches(int documentId, DocumentImageMetadata image) => DocumentId == documentId &&
        image.DocumentId == documentId && ImageId == image.ImageId && ModifiedTicks == image.ModifiedAt.Ticks && SavedTicks == image.SavedAt.Ticks &&
        Bytes == image.Bytes && image.Pages > 0 && Page < image.Pages;
}
