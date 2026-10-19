using System.Collections.Immutable;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Текущая цель исходной ожидающей связи, доступная для явной проверки; новая идентичность связи не разрешается.</summary>
public sealed record DocumentSaveCompletionLink(DocumentPropertySnapshot Target, CatalogLinkDirection Direction,
    int? FieldId, bool AlreadyPresent)
{
    /// <summary>Исключает реквизиты лиц и документов из случайной диагностики.</summary>
    public override string ToString() => nameof(DocumentSaveCompletionLink);
}

/// <summary>Неисполняемая проверка одного сохранённого файла и его исходных ещё обязательных действий завершения.</summary>
/// <remarks>Used by recovery presentation. Revision is adapter-owned whole-state evidence, not a native SQL
/// version or idempotency key. No source lease, filename, page graph or dispatch request is included.</remarks>
public sealed record DocumentSaveCompletionReview(Guid OperationId, DocumentReadContext Origin, long Revision,
    DocumentSaveProbe Content, DocumentSaveRequiredSteps Required, DocumentSaveMode Mode, Guid StageToken, DocumentPropertyDraft OriginalProperties,
    ImmutableArray<DocumentSaveCompletionLink> Links, DocumentSaveFax? Fax)
{
    /// <summary>Текущие явные подтверждения перед недостающими изменениями лиц; не наследуются от потерянного запроса.</summary>
    public ImmutableArray<DocumentPropertyIssue> RequiredConfirmations { get; init; } = [];
    /// <summary>Только отсутствующие подтверждённые группы могут отправляться по явному одобрению.</summary>
    public DocumentSaveRequiredSteps Missing => Required & ~Content.Completed;
    /// <summary>Проверяет замкнутую структуру проверки; адаптер независимо проверяет фактические полномочия и все версии.</summary>
    public void Validate()
    {
        ArgumentNullException.ThrowIfNull(Origin); ArgumentNullException.ThrowIfNull(Content);
        ArgumentNullException.ThrowIfNull(OriginalProperties); Content.Identities.Validate(); Content.Artifact.Validate();
        const DocumentSaveRequiredSteps all = DocumentSaveRequiredSteps.PropertiesAndPersons | DocumentSaveRequiredSteps.Links |
            DocumentSaveRequiredSteps.FaxAssociation;
        if (OperationId == Guid.Empty || StageToken == Guid.Empty || !Enum.IsDefined(Mode) || Revision <= 0 || !Content.ContentConfirmed || Content.ArchiveId <= 0 ||
            Content.Properties is null || Content.Image is null || Content.Properties.DocumentId != Content.Identities.DocumentId ||
            Content.Image.ImageId != Content.Identities.ImageId || Content.Image.DocumentId != Content.Identities.DocumentId ||
            Required == DocumentSaveRequiredSteps.None || (Required & ~all) != 0 || (Content.Completed & ~Required) != 0 ||
            (Content.Backend == DocumentSaveBackend.SimulatorArchive) != (Origin is SimulatorDocumentContext) ||
            !Enum.IsDefined(Content.Backend) || OriginalProperties.Values is null || OriginalProperties.EditablePersonIds.IsDefault ||
            OriginalProperties.EditablePersonIds.Length > 1024 || Links.IsDefault || Links.Length > 1024 ||
            Links.Any(value => value is null || value.Target is null || value.Target.DocumentId <= 0 ||
                value.Target.DocumentId == Content.Identities.DocumentId || value.FieldId is <= 0 ||
                value.Direction is not (CatalogLinkDirection.Bases or CatalogLinkDirection.Results)) ||
            Links.Select(value => (value.Target.DocumentId, value.Direction, value.FieldId)).Distinct().Count() != Links.Length ||
            Links.IsEmpty != ((Required & DocumentSaveRequiredSteps.Links) == 0) ||
            (Fax is null) != ((Required & DocumentSaveRequiredSteps.FaxAssociation) == 0) || Fax is { FaxId: <= 0 })
            throw new ArgumentException("Invalid completion review.");
        if (RequiredConfirmations.IsDefault || RequiredConfirmations.Any(value => value != DocumentPropertyIssue.CountryMismatch) ||
            RequiredConfirmations.Distinct().Count() != RequiredConfirmations.Length)
            throw new ArgumentException("Invalid completion confirmations.");
    }
    /// <summary>Не раскрывает свойства документа и контрольные отпечатки в журнале.</summary>
    public override string ToString() => nameof(DocumentSaveCompletionReview);
}

/// <summary>Явное одобрение пользователем точной текущей проверки; новый идентификатор ограничивает единственную попытку недостающей группы.</summary>
public sealed record DocumentSaveCompletionApproval(Guid AttemptId, DocumentSaveCompletionReview Review,
    ImmutableArray<DocumentPropertyIssue> Confirmations)
{
    /// <summary>Проверяет только структуру; поставщик обязан сопоставить всё фактическое проверенное состояние непосредственно перед действиями.</summary>
    public void Validate()
    {
        ArgumentNullException.ThrowIfNull(Review); Review.Validate();
        if (AttemptId == Guid.Empty || AttemptId == Review.OperationId || Review.Missing == DocumentSaveRequiredSteps.None ||
            Confirmations.IsDefault || Confirmations.Length > 32 || Confirmations.Any(value => value != DocumentPropertyIssue.CountryMismatch) ||
            Confirmations.Distinct().Count() != Confirmations.Length || Review.RequiredConfirmations.Any(value => !Confirmations.Contains(value)))
            throw new ArgumentException("Invalid completion approval.");
    }
    /// <summary>Не допускает одобренные значения в случайную диагностику.</summary>
    public override string ToString() => nameof(DocumentSaveCompletionApproval);
}

/// <summary>Необязательная возможность завершения с явной проверкой; реальные серверные адаптеры не реализуют этот интерфейс.</summary>
/// <remarks>Caller owns awaited tasks/cancellation. Stand adapter serializes under its existing finite queue/gate.
/// Recovery never calls ContinueAsync. No content save, source cleanup or optional action belongs to this port.</remarks>
public interface IDocumentSaveCompletionContinuation
{
    /// <summary>Независимо проверяет точное содержимое журнала и текущие сведения завершения и цели, без записи.</summary>
    Task<DocumentSaveCompletionReview> ReadCompletionAsync(DocumentSaveJournalEntry entry, CancellationToken token);
    /// <summary>Ограничивает одну явную попытку до выполнения только недостающих групп; исключение после частичного выполнения сохраняет наблюдаемую маску.</summary>
    Task<DocumentSaveRequiredSteps> ContinueCompletionAsync(DocumentSaveCompletionApproval approval, CancellationToken token);
}
