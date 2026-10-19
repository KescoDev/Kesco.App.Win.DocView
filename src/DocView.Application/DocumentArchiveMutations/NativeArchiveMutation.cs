using DocView.Domain;

namespace DocView.Application;

/// <summary>Исходные отдельные операции с документом, электронными данными и передачей через master.</summary>
public enum NativeArchiveMutationKind
{
    /// <summary>Исходное удаление документа целиком через master с заменой -1.</summary>
    DocumentDelete,
    /// <summary>Исходное удаление электронных данных либо явно подтверждённая ветвь удаления документа целиком.</summary>
    ElectronicFormDelete,
    /// <summary>Исходное объединение из окна свойств и передача через master.</summary>
    Merge
}

/// <summary>Полные неизменные подтверждённые реальные цели; не текущий выбор интерфейса и не разрешение очистки физических файлов.</summary>
public sealed record NativeArchiveMutationRequest(Guid OperationId, NativeArchiveMutationKind Kind, DocumentMergeFacts First,
    DocumentMergeFacts? Second = null, DocumentMergePlan? Merge = null, bool WholeDocumentConfirmed = false)
{
    /// <summary>Фактическая исходная ветвь работы с целым документом; смешанные обычные и печатные изображения не превращаются в клиентское удаление.</summary>
    public bool DeletesWholeDocument => Kind == NativeArchiveMutationKind.DocumentDelete || Kind == NativeArchiveMutationKind.ElectronicFormDelete && First.Images.All(image => image.IsPrinted);
    /// <summary>Проверяет идентификаторы и точный исходный выбор объединения до чтения и изменений.</summary>
    public void Validate()
    {
        if (OperationId == Guid.Empty || !Enum.IsDefined(Kind) || First is null || First.Origin is SimulatorDocumentContext)
            throw new ArgumentException("Invalid native archive mutation capture.");
        First.Validate();
        if ((Kind == NativeArchiveMutationKind.Merge) != (Second is not null && Merge is not null) ||
            Kind != NativeArchiveMutationKind.Merge && (Second is not null || Merge is not null))
            throw new ArgumentException("Contradictory mutation targets.");
        if (Second is { } second)
        {
            second.Validate(); var review = DocumentMergeRules.Review(First, second, Merge!.RemovedDocumentId, Merge.Description);
            if (second.Origin is SimulatorDocumentContext || review.Issue != DocumentArchiveMutationIssue.None ||
                review.SurvivingDocumentId != Merge.SurvivingDocumentId || review.RemovedDocumentId != Merge.RemovedDocumentId ||
                review.Description != Merge.Description || !review.Warnings.SequenceEqual(Merge.Warnings))
                throw new ArgumentException("Uncaptured merge choice.");
        }
    }
    /// <summary>Закрытые описания документов и метаданные не должны случайно попадать в журнал.</summary>
    public override string ToString() => nameof(NativeArchiveMutationRequest);
}

/// <summary>Исходный ответ поставщика и независимо прочитанные итоговые условия; не подтверждает физическую очистку и полный перечень внешних передач.</summary>
public sealed record NativeArchiveMutationReceipt(NativeArchiveMutationRequest Request, DocumentMergeFacts? Remaining)
{
    /// <summary>Проверяет исходную ветвь, точный оставшийся идентификатор и наблюдаемое содержимое, не выдумывая серверные строки передачи.</summary>
    public void Validate()
    {
        Request.Validate(); Remaining?.Validate();
        if (Request.Kind == NativeArchiveMutationKind.Merge)
        {
            if (Remaining is null || Remaining.Properties.DocumentId != Request.Merge!.SurvivingDocumentId ||
                Remaining.Properties.ActorId != Request.First.Properties.ActorId)
                throw new InvalidDataException("Missing merge survivor receipt.");
            var survivor = Request.First.Properties.DocumentId == Request.Merge.SurvivingDocumentId ? Request.First : Request.Second!;
            if (Remaining.Origin != survivor.Origin || survivor.Images.Any(image => !Remaining.Images.Any(current => current.ImageId == image.ImageId)))
                throw new InvalidDataException("Merge survivor content mismatch.");
            if (Request.First.Images.Concat(Request.Second!.Images).Any(image => !Remaining.Images.Any(current => current.ImageId == image.ImageId)))
                throw new InvalidDataException("Captured merge image inventory is incomplete.");
        }
        else if (Request.DeletesWholeDocument)
        { if (Remaining is not null) throw new InvalidDataException("Document remains after deletion reply."); }
        else if (Remaining is null || Remaining.Origin != Request.First.Origin || Remaining.Properties.DocumentId != Request.First.Properties.DocumentId ||
            Remaining.Properties.ActorId != Request.First.Properties.ActorId || Remaining.Properties.HasElectronicData ||
            !Remaining.Images.SequenceEqual(Request.First.Images) || Remaining.MainImageId != Request.First.MainImageId)
            throw new InvalidDataException("Electronic-data deletion postcondition mismatch.");
    }
    /// <inheritdoc />
    public override string ToString() => nameof(NativeArchiveMutationReceipt);
}

/// <summary>Замкнутый набор наблюдений исходной границы; Unknown никогда не разрешает автоматическое повторение изменений.</summary>
public enum NativeArchiveMutationOutcome
{
    /// <summary>Отказ до отправки любого изменения.</summary>
    Rejected,
    /// <summary>Нормальный исходный ответ сервера и сохранённые наблюдаемые итоговые условия; перечень внешних передач принадлежит серверу.</summary>
    ServerConfirmed,
    /// <summary>Хотя бы одно исходное действие могло зафиксироваться; разрешено только точное историческое восстановление.</summary>
    Unknown
}

/// <summary>Одно наблюдение зафиксированной операции, отдельное от навигации электронной формы и квитанций Save.</summary>
public sealed record NativeArchiveMutationResult(Guid OperationId, NativeArchiveMutationOutcome Outcome,
    DocumentSaveIssue Issue, NativeArchiveMutationReceipt? Receipt = null);

/// <summary>Ограниченный SQL-адаптер, совместимый с источником; не владеет физическими файлами и повторными попытками.</summary>
public interface INativeArchiveMutationRepository
{
    /// <summary>Полные разрешённые сведения зафиксированной области; null при исчезновении или отзыве доступа.</summary>
    Task<DocumentMergeFacts?> ReadAsync(DocumentReadContext origin, int documentId, CancellationToken token);
    /// <summary>Чтение полного исходного состояния и исходные проверки зависимостей и истории; не атомарное сравнение с заменой в SQL.</summary>
    Task<DocumentSaveIssue> CheckAsync(NativeArchiveMutationRequest request, CancellationToken token);
    /// <summary>Однократно выполняет исходную выбранную ветвь; ошибки возможны после частичной фиксации.</summary>
    Task ExecuteAsync(NativeArchiveMutationRequest request, CancellationToken token);
}

/// <summary>Непрозрачное намерение или квитанция в существующем файловом журнале, защищённые для текущего пользователя.</summary>
public sealed record NativeArchiveMutationEntry(Guid OperationId, long Revision, int ActorId, int DocumentId,
    NativeArchiveMutationKind Kind, string Fingerprint, string ProtectedState, string Phase, string RecordKind = "NativeArchiveMutation.v1")
{
    /// <summary>Проверяет ограниченную структуру закрытой записи; приложение отдельно проверяет зашифрованную идентичность.</summary>
    public void Validate()
    {
        if (OperationId == Guid.Empty || Revision < 0 || ActorId <= 0 || DocumentId <= 0 || !Enum.IsDefined(Kind) ||
            Fingerprint is not { Length: 64 } || !Fingerprint.All(char.IsAsciiHexDigit) ||
            ProtectedState is null || !DocumentSaveAcquisitionCorrelation.ValidEnvelope(ProtectedState) ||
            Phase is not ("Accepted" or "DispatchIntent" or "Confirmed" or "Aborted") || RecordKind != "NativeArchiveMutation.v1")
            throw new InvalidDataException("Invalid native mutation journal record.");
    }
    /// <inheritdoc />
    public override string ToString() => nameof(NativeArchiveMutationEntry);
}

/// <summary>Дополнительные типизированные записи существующего закрытого журнала рабочего процесса; без нового каталога, протокола и заимствования.</summary>
public interface INativeArchiveMutationJournal
{
    /// <summary>Читает точную исходную запись изменения.</summary>
    Task<NativeArchiveMutationEntry?> ReadMutationAsync(Guid operationId, CancellationToken token);
    /// <summary>Условно сохраняет одну поступательную фазу до отправки или после независимо наблюдаемого ответа.</summary>
    Task WriteMutationAsync(NativeArchiveMutationEntry entry, long? expectedRevision, CancellationToken token);
}

/// <summary>Контракт реального изменения с ограниченным сроком и точного исторического восстановления, независимый от общей сборки оболочки.</summary>
public interface INativeArchiveMutationWorkflow
{
    /// <summary>После перезапуска читает исходные зашифрованные данные, привязанные к исполнителю; разрешает только историческое восстановление, не новую запись.</summary>
    Task<NativeArchiveMutationRequest?> ReadRetainedRequestAsync(Guid operationId, CancellationToken token);
    /// <summary>Читает полные текущие полномочия через зафиксированную область документа.</summary>
    Task<DocumentMergeFacts?> ReadAsync(DocumentReadContext origin, int documentId, CancellationToken token);
    /// <summary>Однократно отправляет подтверждённую неизменную цель; неопределённая история не воспроизводится повторно.</summary>
    Task<NativeArchiveMutationResult> ExecuteAsync(NativeArchiveMutationRequest request, CancellationToken token);
    /// <summary>Читает точные сохранённые исторические запрос и результат без побочных эффектов.</summary>
    Task<NativeArchiveMutationResult?> RecoverAsync(Guid operationId, CancellationToken token);
}
