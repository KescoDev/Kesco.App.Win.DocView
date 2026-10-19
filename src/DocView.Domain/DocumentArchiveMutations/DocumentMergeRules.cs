using System.Collections.Immutable;

namespace DocView.Domain;

/// <summary>Зафиксированные разрешённые метаданные для выбора объединения источника и непосредственных проверок удаления изображения.</summary>
/// <remarks>Neither this metadata nor its read origin is permission or a complete server transfer inventory.
/// Application must recheck full baselines/current history and proven provider capability before mutation.</remarks>
public sealed record DocumentMergeFacts(DocumentReadContext Origin, DocumentPropertySnapshot Properties,
    ImmutableArray<DocumentImageMetadata> Images, int? MainImageId)
{
    /// <summary>Проверяет ограниченные согласованные идентификаторы без поиска файлов, сообщений и смысла финансовой передачи.</summary>
    public void Validate()
    {
        if (Origin is null || Properties is not { Values: not null } properties || properties.DocumentId <= 0 || properties.ActorId <= 0 ||
            properties.Values.TypeId <= 0 || properties.Values.Name is null || properties.Values.Name.Length > 100 ||
            properties.Values.Number is null || properties.Values.Number.Length > 50 ||
            properties.Values.Description is null || properties.Values.Description.Length > 500 ||
            properties.Signatures.IsDefault || properties.Signatures.Length > 4096 || properties.Signatures.Any(x => x is null || x.Id <= 0) ||
            properties.Persons.IsDefault || properties.Persons.Length > 1024 || properties.Persons.Any(x => x is null || x.Id <= 0 || x.PersonId <= 0) ||
            Origin is SimulatorDocumentContext stand && stand.ActorId != properties.ActorId || Images.IsDefault || Images.Length > 1024 ||
            MainImageId is <= 0 || Images.Any(x => x is null || x.ImageId <= 0 || x.DocumentId != properties.DocumentId) ||
            Images.Select(x => x.ImageId).Distinct().Count() != Images.Length ||
            MainImageId is { } main && !Images.Any(x => x.ImageId == main))
            throw new ArgumentException("Invalid captured archive mutation facts.");
    }

    /// <summary>Исключает реквизиты и подписи документа из случайной диагностики.</summary>
    public override string ToString() => nameof(DocumentMergeFacts);

    /// <summary>Сравнивает все зафиксированные свойства и возможности, упорядоченные версии изображений и основной указатель без ссылочного сравнения массивов.</summary>
    public bool HasSameRevision(DocumentMergeFacts other) => other is not null && Origin == other.Origin &&
        Properties.HasSameRevision(other.Properties) && MainImageId == other.MainImageId && Images.SequenceEqual(other.Images);
}

/// <summary>Замкнутый набор результатов клиентской проверки; Ready означает допустимое намерение выбора, но не серверные полномочия изменения.</summary>
public enum DocumentArchiveMutationIssue
{
    /// <summary>Отделённый выбор источников удовлетворяет непосредственным правилам.</summary>
    None,
    /// <summary>Хотя бы один документ не имеет требуемой текущей возможности записи.</summary>
    Denied,
    /// <summary>Оба документа имеют подписи не для внутреннего использования, и исходный Similar запрещает объединение.</summary>
    BothSigned,
    /// <summary>Явный выбор противоречит автоматически сохраняемому документу источника.</summary>
    InvalidChoice,
    /// <summary>Оба описания непусты, и явное описание всё ещё требуется.</summary>
    DescriptionRequired,
    /// <summary>Выбранное описание превышает существующий предел поля.</summary>
    DescriptionTooLong,
    /// <summary>Точное зафиксированное изображение отсутствует.</summary>
    ImageMissing,
    /// <summary>Обычное основное изображение нельзя удалить исходной процедурой.</summary>
    MainImage,
    /// <summary>Точному изображению принадлежит подпись любого вида, включая внутреннее использование 101.</summary>
    ImageSigned,
    /// <summary>После удаления изображения не останется ни электронных данных, ни изображения.</summary>
    LastContent
}

/// <summary>Исходные явные предупреждения объединения для выбранного удаляемого документа.</summary>
public enum DocumentMergeWarning
{
    /// <summary>Удаляемый и сохраняемый документы содержат электронные данные.</summary>
    BothElectronicForms,
    /// <summary>Удаляемые электронные данные относятся к другому типу документа.</summary>
    DifferentTypes
}

/// <summary>Закрытый отделённый выбор объединения и исходные предупреждения; не подразумевает схему передачи и фактический серверный результат.</summary>
public sealed record DocumentMergePlan(int SurvivingDocumentId, int RemovedDocumentId, string? Description,
    bool RequiresRemovedChoice, bool RequiresDescriptionChoice, ImmutableArray<DocumentMergeWarning> Warnings,
    DocumentArchiveMutationIssue Issue)
{
    /// <summary>Исключает закрытые описание и идентификаторы из случайной подстановки в строки.</summary>
    public override string ToString() => nameof(DocumentMergePlan);
}

/// <summary>Исходные предпочтения Similar/MergeDocs и непосредственные ограничения удаления изображения, независимые от SQL и интерфейса.</summary>
/// <remarks>Used by B13 portable choice state. Preserves noninternal signed preference, one-EForm preference,
/// default first-document removal and source EForm/type warnings. Actual master transfer/procedure/history
/// rules remain provider-owned; these rules never execute or authorize a server/file operation.</remarks>
public static class DocumentMergeRules
{
    /// <summary>Возвращает зафиксированный план выбора; автоматические предпочтения подписанного документа и электронной формы не отменяются запоздавшим выбором интерфейса.</summary>
    public static DocumentMergePlan Review(DocumentMergeFacts first, DocumentMergeFacts second,
        int? removedDocumentId = null, string? chosenDescription = null, string? firstDescriptionInput = null)
    {
        ArgumentNullException.ThrowIfNull(first); ArgumentNullException.ThrowIfNull(second); first.Validate(); second.Validate();
        if (first.Properties.DocumentId == second.Properties.DocumentId || first.Properties.ActorId != second.Properties.ActorId ||
            (first.Origin is SimulatorDocumentContext) != (second.Origin is SimulatorDocumentContext) ||
            first.Origin is SimulatorDocumentContext && first.Origin != second.Origin)
            throw new ArgumentException("Merge requires distinct same-namespace actor captures.");
        bool signedFirst = first.Properties.HasNonInternalSignature, signedSecond = second.Properties.HasNonInternalSignature;
        int? automaticSurvivor = signedFirst != signedSecond ? (signedFirst ? first.Properties.DocumentId : second.Properties.DocumentId) :
            first.Properties.HasElectronicData != second.Properties.HasElectronicData
                ? (first.Properties.HasElectronicData ? first.Properties.DocumentId : second.Properties.DocumentId) : null;
        int removed = automaticSurvivor is { } survivor
            ? (survivor == first.Properties.DocumentId ? second.Properties.DocumentId : first.Properties.DocumentId)
            : removedDocumentId ?? first.Properties.DocumentId;
        if (removed != first.Properties.DocumentId && removed != second.Properties.DocumentId ||
            automaticSurvivor is not null && removedDocumentId is { } selected && selected != removed)
            return new(0, 0, null, automaticSurvivor is null, false, [], DocumentArchiveMutationIssue.InvalidChoice);
        var deleted = removed == first.Properties.DocumentId ? first : second;
        var surviving = ReferenceEquals(deleted, first) ? second : first;
        var warnings = ImmutableArray.CreateBuilder<DocumentMergeWarning>();
        if (deleted.Properties.HasElectronicData)
        {
            if (surviving.Properties.HasElectronicData) warnings.Add(DocumentMergeWarning.BothElectronicForms);
            if (deleted.Properties.Values.TypeId != surviving.Properties.Values.TypeId) warnings.Add(DocumentMergeWarning.DifferentTypes);
        }
        string a = firstDescriptionInput ?? first.Properties.Values.Description, b = second.Properties.Values.Description;
        bool descriptionChoice = a.Length != 0 && b.Length != 0;
        string? description = chosenDescription ?? (descriptionChoice ? null : a.Length != 0 ? a : b);
        var issue = first.Properties.AllowedFields != DocumentPropertyFields.All || second.Properties.AllowedFields != DocumentPropertyFields.All
            ? DocumentArchiveMutationIssue.Denied : signedFirst && signedSecond ? DocumentArchiveMutationIssue.BothSigned :
            description is null ? DocumentArchiveMutationIssue.DescriptionRequired : description.Length > 500
                ? DocumentArchiveMutationIssue.DescriptionTooLong : DocumentArchiveMutationIssue.None;
        return new(surviving.Properties.DocumentId, deleted.Properties.DocumentId, description, automaticSurvivor is null,
            descriptionChoice, warnings.ToImmutable(), issue);
    }

    /// <summary>Отклоняет удаление обычного основного изображения, подписанного изображения и последнего содержимого до запроса серверных полномочий и истории.</summary>
    public static DocumentArchiveMutationIssue ReviewImageDeletion(DocumentMergeFacts facts, int imageId)
    {
        ArgumentNullException.ThrowIfNull(facts); facts.Validate(); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(imageId);
        if (facts.Properties.AllowedFields != DocumentPropertyFields.All) return DocumentArchiveMutationIssue.Denied;
        var image = facts.Images.SingleOrDefault(x => x.ImageId == imageId);
        if (image is null) return DocumentArchiveMutationIssue.ImageMissing;
        if (facts.MainImageId == imageId && !image.IsPrinted) return DocumentArchiveMutationIssue.MainImage;
        if (facts.Properties.Signatures.Any(x => x.ImageId == imageId)) return DocumentArchiveMutationIssue.ImageSigned;
        if (!facts.Properties.HasElectronicData && facts.Images.Length == 1) return DocumentArchiveMutationIssue.LastContent;
        return DocumentArchiveMutationIssue.None;
    }
}
