using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>Закрытый ограниченный снимок отдельных полномочий; реальные БД и рабочие журналы эти реквизиты не получают.</summary>
internal sealed record StandSaveCatalog(Guid CatalogId, int ActorId, int ArchiveId, string StandRoot, long Revision,
    int NextDocumentId, int NextImageId, int NextPersonRoleId, int NextSignatureId, ImmutableArray<StandSavedDocument> Documents,
    ImmutableArray<StandSavedImage> Images, ImmutableArray<StandCatalogOperation> Operations,
    ImmutableArray<StandCatalogLink> Links, ImmutableArray<StandCatalogFax> Faxes, int Version = 1)
{
    /// <summary>Неизменное историческое подтверждение удаления; текущие Images исключают эти идентификаторы, окончательные файлы сохраняются.</summary>
    public ImmutableArray<StandDeletedImage> DeletedImages { get; init; } = [];
    /// <summary>Ограниченные неизменные данные и решения сопутствующего файла; отсутствуют в старых записях версии 1 и не повторяются неявно.</summary>
    public ImmutableArray<StandSavedRemainder> Remainders { get; init; } = [];
    /// <summary>Явные неизменные исходные значения получения; записи не дают полномочий выбранного файла и сохранения.</summary>
    public ImmutableArray<StandFaxAcquisition> FaxAcquisitions { get; init; } = [];
    /// <summary>Фактические закрытые намерение и подтверждение источника получения, независимые от сведений и завершённых связей.</summary>
    public ImmutableArray<StandFaxSource> FaxSources { get; init; } = [];
    /// <summary>Неизменные полные замены форм; сохранённые файлы старого содержимого не являются обычными квитанциями удаления.</summary>
    public ImmutableArray<StandPrintedReplacement> PrintedReplacements { get; init; } = [];
    /// <summary>Неизменные явные одобрения недостающих групп; перезапуск эти исторические записи не выполняет.</summary>
    public ImmutableArray<StandCompletionAttempt> CompletionAttempts { get; init; } = [];
    public override string ToString() => nameof(StandSaveCatalog);
}

/// <summary>Закрытое подтверждение удаления метаданных в той же условной записи; источник берётся из проверенного внешнего каталога, а не полиморфизма JSON.</summary>
internal sealed record StandDeletedImage(Guid OperationId, int ImageId, Guid ContentOperationId,
    DocumentPropertySnapshot BeforeProperties, ImmutableArray<DocumentImageMetadata> BeforeImages, int? BeforeMainImageId,
    DocumentPropertySnapshot AfterProperties, ImmutableArray<DocumentImageMetadata> AfterImages, int? AfterMainImageId, DateTime DeletedAt)
{
    public override string ToString() => nameof(StandDeletedImage);
}

/// <summary>Фактическая версия отдельного документа; один идентификатор не даёт реальных и имитируемых разрешений.</summary>
internal sealed record StandSavedDocument(DocumentPropertySnapshot Metadata, int? MainImageId)
{
    public override string ToString() => nameof(StandSavedDocument);
}

/// <summary>Текущий указатель отдельного представления; операция связывает неизменные окончательные байты с точным защищённым промежуточным файлом.</summary>
internal sealed record StandSavedImage(DocumentImageMetadata Metadata, Guid OperationId)
{
    public override string ToString() => nameof(StandSavedImage);
}

/// <summary>Закрытое состояние имитируемой публикации файла, отдельное от фаз журнала координатора без персональных данных.</summary>
internal enum StandCatalogSavePhase
{
    /// <summary>Фактические закрытые идентификаторы и намерение сохранены устойчиво; сохранённое содержимое не подтверждено.</summary>
    Reserved,
    /// <summary>Публикация файла и окончательного указателя каталога завершены; независимое повторное открытие и проверка ещё обязательны.</summary>
    FileCommitted,
    /// <summary>Все обязательные группы имеют устойчивые точные наблюдения, отдельные от необязательных продолжений.</summary>
    Finalized
}

/// <summary>Устойчивые точные намерение и подтверждение операции, намеренно без повторно исполнимого источника подготовки и графа черновика.</summary>
/// <remarks>Reserved identities are real private allocations but not saved-document success. The owner must never
/// replay a file dispatch for an existing operation. Captured requisites remain in this private record only.</remarks>
internal sealed record StandCatalogOperation(Guid OperationId, DocumentSaveIdentities Identities, DocumentSaveStage Stage,
    DocumentSaveIntent Intent, StandCatalogSavePhase Phase, DocumentSaveRequiredSteps Required, DocumentSaveRequiredSteps Completed,
    DocumentPropertySnapshot? PriorDocument, DocumentImageMetadata? PriorImage, StandCatalogSource? Source,
    ImmutableArray<StandCatalogLinkIntent> Links, DocumentSaveFax? Fax, StandCatalogCompletion Proof)
{
    /// <summary>Устойчивый барьер однократного завершения; перезапуск может наблюдать группы, но не выполняет недостающие неявно.</summary>
    public bool FinalizationStarted { get; init; }
    /// <summary>Точный зарегистрированный источник получения этой операции, не выведенный из целочисленного идентификатора факса.</summary>
    public Guid? FaxSourceId { get; init; }
    /// <summary>Точные полные целевые изображения, основной указатель и владельцы старого содержимого, закреплённые до повторной отправки печатной формы.</summary>
    public StandPrintedReplacementCapture? PrintedReplacement { get; init; }
    public override string ToString() => nameof(StandCatalogOperation);
}

/// <summary>Зафиксированная версия источника того же каталога без пути файловой системы и исполняемой инструкции повтора.</summary>
internal sealed record StandCatalogSource(Guid CatalogId, DocumentImageMetadata Image, DocumentPropertySnapshot Properties)
{
    public override string ToString() => nameof(StandCatalogSource);
}

/// <summary>Закрытое сопоставление первого источника и сопутствующего файла с плоским происхождением; абстрактный источник и исполняемый первый запрос не сериализуются.</summary>
internal sealed record StandSavedRemainder(Guid RetentionOperationId, DocumentSaveJournalEntry First, Guid DraftId,
    long GraphRevision, StandCatalogSource Source, DocumentSaveArtifact Artifact, DocumentSaveRemainderPersistenceState State,
    StandSavedRemainderSecond? Second)
{
    public override string ToString() => nameof(StandSavedRemainder);
}

/// <summary>Исторический второй барьер; точный отправленный токен артефакта отличается от позднее восстановленной рабочей копии.</summary>
internal sealed record StandSavedRemainderSecond(Guid OperationId, DocumentSaveArtifact Artifact, StandCatalogSource Source)
{
    /// <summary>Монотонный фактический ответ об отсутствии отправки, запрещающий будущее выделение этого второго идентификатора.</summary>
    public DocumentSaveResult? PreAdmissionRejection { get; init; }
    public override string ToString() => nameof(StandSavedRemainderSecond);
}

/// <summary>Зафиксированная цель прямой связи того же каталога, повторно проверяемая владельцем завершения.</summary>
internal sealed record StandCatalogLinkIntent(int TargetId, DocumentPropertySnapshot Baseline, CatalogLinkDirection Direction, int? FieldId)
{
    public override string ToString() => nameof(StandCatalogLinkIntent);
}

/// <summary>Фактическая прямая связь отдельного каталога; существующие серверные процедуры не вызываются.</summary>
internal sealed record StandCatalogLink(int BasisId, int ResultId, int? FieldId);
/// <summary>Точная имитируемая связь факса и изображения без выдуманного инварианта одного изображения на факс.</summary>
internal sealed record StandCatalogFax(int FaxId, bool Incoming, int ImageId);

/// <summary>Закрытые зарегистрированные сведения факса; внешний каталог связывает исполнителя и пространство без JSON абстрактного источника.</summary>
/// <remarks>Addresses/names are fixture display data, not diagnostics. Association is read independently
/// from current Faxes; this record contains no source path, file token, save request or archived identity.</remarks>
internal sealed record StandFaxAcquisition(int FaxId, bool Incoming, int FolderId, DateTime TransferEndedAt,
    string SenderAddress, int SenderPersonId, string SenderName, int RecipientPersonId, string RecipientName)
{
    public override string ToString() => nameof(StandFaxAcquisition);
}

/// <summary>Намерение до копирования и независимо подтверждённый постоянный тестовый источник TIFF/PDF.</summary>
internal sealed record StandFaxSource(Guid SourceId, int FaxId, DocumentSaveArtifact Artifact, bool Sealed)
{
    public override string ToString() => nameof(StandFaxSource);
}

/// <summary>Неизменная полная версия изображения до отправки и прежние окончательные владельцы; свойства берутся из PriorDocument.</summary>
internal sealed record StandPrintedReplacementCapture(ImmutableArray<StandSavedImage> Images, int? MainImageId)
{
    public override string ToString() => nameof(StandPrintedReplacementCapture);
}

/// <summary>Историческая полная замена формы в плоском виде для закрытой сериализации без JSON абстрактного контекста чтения.</summary>
internal sealed record StandPrintedReplacement(Guid OperationId, int FormId, DocumentPropertySnapshot BeforeProperties,
    ImmutableArray<DocumentImageMetadata> BeforeImages, int? BeforeMainImageId, DocumentPropertySnapshot AfterProperties,
    ImmutableArray<DocumentImageMetadata> AfterImages, int? AfterMainImageId, int NewImageId, bool MakeMain, DateTime ReplacedAt)
{
    public override string ToString() => nameof(StandPrintedReplacement);
}

/// <summary>Фактические устойчивые наблюдения обязательных групп; признаки завершения не выводятся из посторонних текущих строк.</summary>
internal sealed record StandCatalogCompletion(DocumentPropertySnapshot? Properties, ImmutableArray<StandCatalogLink> Links, StandCatalogFax? Fax)
{
    public override string ToString() => nameof(StandCatalogCompletion);
}

/// <summary>Строго сопоставленные закрытые версия всей записи и подтверждение условной публикации.</summary>
internal sealed record StandCatalogRevision(StandSaveCatalog State, string Sha256)
{
    public override string ToString() => nameof(StandCatalogRevision);
}

/// <summary>Закрытое плоское одобрение текущего состояния, зафиксированное до действий недостающих групп без исполняемого ввода сохранения.</summary>
internal sealed record StandCompletionAttempt(Guid AttemptId, Guid OperationId, long ReviewedRevision,
    DocumentSaveRequiredSteps Completed, DocumentPropertySnapshot Properties, DocumentImageMetadata Image, int? MainImageId,
    ImmutableArray<DocumentSaveCompletionLink> Links, ImmutableArray<DocumentPropertyIssue> Confirmations)
{
    public override string ToString() => nameof(StandCompletionAttempt);
}
