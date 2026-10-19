namespace DocView.Domain;

/// <summary>Зафиксированное подтверждённое намерение удаления изображения, отдельное от удаления документа, формы и сохранения файла.</summary>
/// <remarks>Operation identity is retained after submission. Source main/signature/last-content guards are
/// immediate review only; provider rechecks current authority/history and owns durable outcome evidence.</remarks>
public sealed record DocumentImageDeletionRequest(Guid OperationId, DocumentMergeFacts Original, int ImageId)
{
    /// <summary>Проверяет ограниченную идентичность одного документа; не разрешает удаление и не проверяет архивные файлы.</summary>
    public void Validate()
    {
        if (OperationId == Guid.Empty || Original is null) throw new ArgumentException("Invalid image-deletion capture.");
        Original.Validate(); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(ImageId);
        if (!Original.Images.Any(x => x.ImageId == ImageId)) throw new ArgumentException("Deleted image is outside the capture.");
    }
    /// <summary>Исключает реквизиты документа и названия изображений из случайного диагностического форматирования.</summary>
    public override string ToString() => nameof(DocumentImageDeletionRequest);
}

/// <summary>Историческое точное подтверждение удаления; After не является текущим исходным состоянием документа и доказательством удаления файла.</summary>
/// <remarks>Provider retains this evidence after later document changes. The canonical file remains owned
/// by its original save operation; this receipt grants neither cleanup nor undo/reinsertion permission.</remarks>
public sealed record DocumentImageDeletionReceipt(Guid OperationId, DocumentMergeFacts Before, int ImageId,
    DocumentMergeFacts After, DateTime DeletedAt)
{
    /// <summary>Проверяет точный удалённый идентификатор и неизменность остальных изображений; обновления основного указателя и аудита принадлежат серверу или поставщику.</summary>
    public void Validate()
    {
        if (OperationId == Guid.Empty || Before is null || After is null || DeletedAt.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Invalid image-deletion receipt.");
        Before.Validate(); After.Validate();
        if (Before.Origin != After.Origin || Before.Properties.DocumentId != After.Properties.DocumentId ||
            Before.Properties.ActorId != After.Properties.ActorId || !Before.Images.Any(x => x.ImageId == ImageId) ||
            After.Images.Any(x => x.ImageId == ImageId) ||
            !Before.Images.Where(x => x.ImageId != ImageId).SequenceEqual(After.Images))
            throw new ArgumentException("Deletion proof differs from the captured image set.");
        if (DocumentMergeRules.ReviewImageDeletion(Before, ImageId) != DocumentArchiveMutationIssue.None ||
            !After.Properties.HasElectronicData && After.Images.IsEmpty ||
            After.Properties.ModifiedBy != Before.Properties.ActorId || After.Properties.ModifiedAt != DeletedAt ||
            !Before.Properties.HasSameRevision(After.Properties with
            { ModifiedBy = Before.Properties.ModifiedBy, ModifiedAt = Before.Properties.ModifiedAt }))
            throw new ArgumentException("Deletion changed fields outside the provider main/audit contract.");
        if (Before.MainImageId != ImageId && After.MainImageId != Before.MainImageId ||
            Before.MainImageId == ImageId && (After.Images.IsEmpty ? After.MainImageId is not null :
                After.MainImageId is null || After.Images.Single(x => x.ImageId == After.MainImageId).SavedAt != After.Images.Min(x => x.SavedAt)))
            throw new ArgumentException("Deletion main pointer differs from the source earliest-saved rule.");
    }
    /// <summary>Не допускает полные закрытые метаданные до и после операции в случайный журнал.</summary>
    public override string ToString() => nameof(DocumentImageDeletionReceipt);
}

/// <summary>Замкнутый набор результатов удаления; только Completed включает независимо сохранённое точное подтверждение.</summary>
public enum DocumentImageDeletionOutcome
{
    /// <summary>Текущий вызов отклонён; это не доказывает отсутствие исторической операции.</summary>
    Rejected,
    /// <summary>Точное историческое подтверждение удаления из текущих метаданных без физического удаления файла.</summary>
    Completed,
    /// <summary>Ответ или подтверждение неполны; разрешено только восстановление точного идентификатора чтением.</summary>
    OutcomeUnknown
}

/// <summary>Одно наблюдение удаления; ни один результат не разрешает автоматическое повторение отправленного запроса.</summary>
public sealed record DocumentImageDeletionResult(Guid OperationId, DocumentSaveBackend Backend,
    DocumentImageDeletionOutcome Outcome, DocumentSaveIssue Issue, DocumentImageDeletionReceipt? Receipt = null)
{
    /// <summary>True только для внутренне согласованного положительного точного подтверждения, а не отображённого согласия.</summary>
    public bool IsComplete => Outcome == DocumentImageDeletionOutcome.Completed && Issue == DocumentSaveIssue.None && Receipt is not null;
    /// <summary>Безопасное диагностическое представление; полные закрытые квитанции не раскрываются.</summary>
    public override string ToString() => nameof(DocumentImageDeletionResult);
}
