namespace DocView.Domain;

/// <summary>Чистая проверка замены существующей формы; не последовательность обычных удалений последнего содержимого.</summary>
/// <remarks>Application/provider must separately recheck actual output history, editor ownership and
/// original server/file capability. Native insertion itself owns removal of all matching renditions.</remarks>
public static class DocumentPrintedFormReplacementRules
{
    /// <summary>Проверяет текущие полные полномочия цели и все подписи изображений данной формы, включая ДСП.</summary>
    public static DocumentArchiveMutationIssue Review(DocumentMergeFacts before, int formId)
    {
        ArgumentNullException.ThrowIfNull(before); before.Validate(); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(formId);
        if (before.Properties.AllowedFields != DocumentPropertyFields.All) return DocumentArchiveMutationIssue.Denied;
        var removed = before.Images.Where(image => image.PrintedFormId == formId).Select(image => image.ImageId).ToHashSet();
        if (removed.Count == 0) return DocumentArchiveMutationIssue.ImageMissing;
        return before.Properties.Signatures.Any(signature => signature.ImageId is { } id && removed.Contains(id))
            ? DocumentArchiveMutationIssue.ImageSigned : DocumentArchiveMutationIssue.None;
    }
}

/// <summary>Точное историческое подтверждение замены: все прежние изображения той же формы удалены, новое представление сохранено.</summary>
/// <remarks>Distinct from a single-image deletion receipt because After contains new content. It grants
/// no cleanup, undo, current permission or native transaction/CAS guarantee. Provider retains original
/// content owners and files; current rights/source/output history need independent checks.</remarks>
public sealed record DocumentPrintedFormReplacementReceipt(Guid OperationId, int FormId, DocumentMergeFacts Before,
    DocumentMergeFacts After, int NewImageId, bool MakeMain, DateTime ReplacedAt)
{
    /// <summary>Проверяет точный набор изображений, неизменность метаданных и результаты основного указателя и аудита поставщика без открытия файлов.</summary>
    public void Validate()
    {
        if (OperationId == Guid.Empty || Before is null || After is null || NewImageId <= 0 || ReplacedAt.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Invalid printed-form replacement receipt.");
        Before.Validate(); After.Validate();
        var created = After.Images.SingleOrDefault(image => image.ImageId == NewImageId);
        var remaining = Before.Images.Where(image => image.PrintedFormId != FormId).ToArray();
        if (DocumentPrintedFormReplacementRules.Review(Before, FormId) != DocumentArchiveMutationIssue.None ||
            Before.Origin != After.Origin || Before.Properties.DocumentId != After.Properties.DocumentId ||
            Before.Properties.ActorId != After.Properties.ActorId || Before.Images.Any(image => image.ImageId == NewImageId) ||
            created is null || created.PrintedFormId != FormId || created.SavedAt != ReplacedAt || created.ModifiedAt != ReplacedAt ||
            created.SavedBy != Before.Properties.ActorId || created.ModifiedBy != Before.Properties.ActorId ||
            !remaining.SequenceEqual(After.Images.Where(image => image.ImageId != NewImageId)) ||
            After.Properties.ModifiedAt != ReplacedAt || After.Properties.ModifiedBy != Before.Properties.ActorId ||
            !Before.Properties.HasSameRevision(After.Properties with
            { ModifiedAt = Before.Properties.ModifiedAt, ModifiedBy = Before.Properties.ModifiedBy }))
            throw new ArgumentException("Printed replacement changed uncaptured content or metadata.");
        int? expectedMain = MakeMain || Before.MainImageId is null ? NewImageId :
            remaining.Any(image => image.ImageId == Before.MainImageId) ? Before.MainImageId :
            remaining.OrderBy(image => image.SavedAt).ThenBy(image => image.ImageId).Select(image => (int?)image.ImageId).FirstOrDefault() ?? NewImageId;
        if (After.MainImageId != expectedMain) throw new ArgumentException("Printed replacement main pointer differs from the captured choice.");
    }

    /// <summary>Исключает закрытые метаданные документа и изображения из случайной диагностики.</summary>
    public override string ToString() => nameof(DocumentPrintedFormReplacementReceipt);
}
