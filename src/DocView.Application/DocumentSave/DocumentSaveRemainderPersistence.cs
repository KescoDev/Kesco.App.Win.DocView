using System.Collections.Immutable;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Неизменные данные восстановления остатка; не позволяют воссоздать и повторить исходное пользовательское сохранение.</summary>
/// <remarks>First contains only the scalar expected coordinator shape and selected artifact; Source holds
/// the private original baseline needed for review. Technical adapters bind the actual native actor or
/// simulator catalog. No UI draft, link/fax mutation request, path, pixels or SQL contract.</remarks>
public sealed record DocumentSaveRemainderPersistenceCapture(Guid RetentionOperationId,
    DocumentSaveJournalEntry First, EditingDocumentSaveSource Source, DocumentSaveArtifact Remainder)
{
    /// <summary>Проверяет ограниченные структуры источника, первого сохранения и сопутствующего файла и совпадение механизма до создания устойчивого файла или сопоставления.</summary>
    public void Validate()
    {
        ArgumentNullException.ThrowIfNull(First); ArgumentNullException.ThrowIfNull(Source); ArgumentNullException.ThrowIfNull(Remainder);
        DocumentSaveJournalRules.Validate(First); Remainder.Validate();
        if (RetentionOperationId == Guid.Empty || RetentionOperationId == First.OperationId ||
            First.Backend is not (DocumentSaveBackend.SimulatorArchive or DocumentSaveBackend.NativeArchive) ||
            First.Phase != DocumentSavePhase.Prepared || First.Artifact is null || First.StageToken is not null || First.Identities is not null ||
            First.Completed != DocumentSaveRequiredSteps.None || First.Mode is not (DocumentSaveMode.NewDocument or DocumentSaveMode.NewImage or DocumentSaveMode.PrintedForm) ||
            First.Artifact.Token == Remainder.Token || Source.DraftId == Guid.Empty || Source.GraphRevision < 0 ||
            Source.Baseline is not { Image: not null, Properties: not null } baseline ||
            (First.Backend == DocumentSaveBackend.SimulatorArchive
                ? baseline.Origin is not SimulatorDocumentContext context || context.ActorId != First.ActorId
                : baseline.Origin is SimulatorDocumentContext) ||
            baseline.Origin is null || baseline.Properties.ActorId != First.ActorId || baseline.Image.ImageId <= 0 ||
            baseline.Image.DocumentId <= 0 || baseline.Image.DocumentId != baseline.Properties.DocumentId ||
            baseline.Image.Pages is <= 0 or > DocumentEditingState.MaximumPages || baseline.Image.Bytes <= 0 || baseline.Image.Format is not ("PDF" or "TIF") ||
            First.Artifact.Format != Remainder.Format || (long)First.Artifact.Pages + Remainder.Pages > DocumentEditingState.MaximumPages)
            throw new ArgumentException("Invalid durable remainder capture.");
    }
    /// <summary>Исключает метаданные источника и закрытые отпечатки файлов из случайной диагностики.</summary>
    public override string ToString() => nameof(DocumentSaveRemainderPersistenceCapture);
}

/// <summary>Срок жизни устойчивого сопутствующего файла, отдельный от завершения сохранённого документа и временного владения поставщика.</summary>
public enum DocumentSaveRemainderPersistenceState
{
    /// <summary>Точное сопоставление существует до копирования; неполный или потерянный ответ требует проверки только чтением.</summary>
    Intent,
    /// <summary>Независимо проверенный защищённый сопутствующий файл сохраняется после освобождения временного поставщика.</summary>
    Sealed,
    /// <summary>Приложение подтвердило явное решение об очистке до удаления точного принадлежащего ему файла.</summary>
    ReleaseRequested,
    /// <summary>Очистка сопутствующего файла завершена; историческое сопоставление остаётся без разрешения удалять исходные или окончательные файлы.</summary>
    Released
}

/// <summary>Устойчиво закреплённые вторые идентичность, источник и артефакт; перезапуск может сверить их, но не отправить повторно.</summary>
public sealed record DocumentSaveRemainderSecondCapture(Guid OperationId, DocumentSaveArtifact Artifact, DocumentEditingAccess Baseline)
{
    /// <summary>Фактический отказ координатора, наблюдённый до принятия; отсутствие журнала и догадка об отсутствии не подходят.</summary>
    public DocumentSaveResult? PreAdmissionRejection { get; init; }
    /// <summary>Проверяет отдельный барьер замены на стенде по неизменным сведениям первого источника и содержимого; обновлённые токены заимствования допустимы.</summary>
    /// <remarks>Document requisites may have changed after first completion and need fresh review. The original
    /// image revision, namespace and remainder content cannot change. This validation grants no submit authority.</remarks>
    public void Validate(DocumentSaveRemainderPersistenceCapture capture)
    {
        ArgumentNullException.ThrowIfNull(capture); capture.Validate();
        ArgumentNullException.ThrowIfNull(Artifact); ArgumentNullException.ThrowIfNull(Baseline);
        Artifact.Validate();
        if (OperationId == Guid.Empty || OperationId == capture.First.OperationId || OperationId == capture.RetentionOperationId ||
            Baseline.Origin != capture.Source.Baseline.Origin || Baseline.Image != capture.Source.Baseline.Image ||
            Baseline.Properties is null || Baseline.Properties.ActorId != capture.First.ActorId ||
            Baseline.Properties.DocumentId != Baseline.Image.DocumentId || Baseline.Properties.AllowedFields != DocumentPropertyFields.All ||
            Artifact.Format != capture.Remainder.Format || Artifact.Pages != capture.Remainder.Pages || Artifact.Bytes != capture.Remainder.Bytes ||
            !string.Equals(Artifact.Sha256, capture.Remainder.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Invalid durable stand second-save capture.");
        if (PreAdmissionRejection is { } rejection) ValidateRejection(rejection);
    }
    /// <summary>Требует точного ответа координатора из замкнутого набора об отсутствии отправки; одна структура не даёт новых полномочий отправки и очистки.</summary>
    public void ValidateRejection(DocumentSaveResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.OperationId != OperationId || result.Backend != DocumentSaveBackend.SimulatorArchive ||
            result.Outcome != DocumentSaveOutcome.Rejected || result.Phase != DocumentSavePhase.Accepted ||
            result.Identities is not null || result.Required != DocumentSaveRequiredSteps.PropertiesAndPersons ||
            result.Completed != DocumentSaveRequiredSteps.None || result.Issue == DocumentSaveIssue.None || !Enum.IsDefined(result.Issue) ||
            result.FollowUpIssues.IsDefault || !result.FollowUpIssues.IsEmpty)
            throw new ArgumentException("Invalid second pre-admission rejection observation.");
    }
    /// <summary>Исключает закрытые метаданные источника и артефакта из случайной диагностики.</summary>
    public override string ToString() => nameof(DocumentSaveRemainderSecondCapture);
}

/// <summary>Наблюдаемое закрытое состояние остатка, включая второй барьер даже при потере ответа журнала координатора.</summary>
public sealed record DocumentSaveRemainderPersistenceRecord(DocumentSaveRemainderPersistenceCapture Capture,
    DocumentSaveRemainderPersistenceState State, DocumentSaveRemainderSecondCapture? Second = null)
{
    /// <summary>Исключает закрытые метаданные восстановления и источника из случайной диагностики.</summary>
    public override string ToString() => nameof(DocumentSaveRemainderPersistenceRecord);
}

/// <summary>Закрытый адаптер сопоставления и файла остатка; без реальной или локальной перезаписи, очистки источника и изменения схемы SQL.</summary>
/// <remarks>The Application decision owner calls these asynchronous APIs under its bounded queue/deadline.
/// Implementation owns isolated worker tasks, namespace/actor/ACL checks and conditional durable mapping.
/// Retain records intent before copy, then independently verifies before Sealed. Failures retain evidence;
/// no automatic copy/dispatch retry. Returned recovery records are observations, never first/second replay.
/// Opening transfers a new temporary lease, registered by the caller before validation. Release touches only
/// the exact companion after Application confirms first/second disposition; canonical/source files stay intact.</remarks>
public interface IDocumentSaveRemainderPersistence
{
    /// <summary>Устойчиво удерживает точный новый сопутствующий файл; уже защищённую идентичность можно наблюдать, но не копировать повторно.</summary>
    Task RetainAsync(DocumentSaveRemainderPersistenceCapture capture, CancellationToken token);
    /// <summary>Читает ограниченный набор закрытых ожидающих сопоставлений без подготовки файлов и повторения сохранения.</summary>
    Task<ImmutableArray<DocumentSaveRemainderPersistenceRecord>> ReadPendingAsync(CancellationToken token);
    /// <summary>Проверяет одно точное принадлежащее ему сопоставление и файл, включая потерю подтверждения при закреплении.</summary>
    Task<DocumentSaveRemainderPersistenceRecord> VerifyAsync(DocumentSaveRemainderPersistenceCapture capture, CancellationToken token);
    /// <summary>Копирует проверенный сопутствующий файл в новый независимо принадлежащий рабочий источник; вызывающая сторона обязана удерживать и затем освободить его.</summary>
    Task<IEditingArtifactLease> OpenAsync(DocumentSaveRemainderPersistenceCapture capture, CancellationToken token);
    /// <summary>Закрепляет точный второй барьер до отправки; существующая или изменённая идентичность не даёт новых полномочий записи.</summary>
    Task PinSecondAsync(DocumentSaveRemainderPersistenceCapture capture, DocumentSaveRemainderSecondCapture second, CancellationToken token);
    /// <summary>Сохраняет фактический отказ координатора до допуска только после подтверждения отсутствия закрытой операции; не выводит отказ из отсутствия журнала.</summary>
    Task ObserveSecondRejectionAsync(DocumentSaveRemainderPersistenceCapture capture, DocumentSaveRemainderSecondCapture second,
        DocumentSaveResult rejection, CancellationToken token);
    /// <summary>Записывает явное решение очистки, затем удаляет только доказанно принадлежащий сопутствующий файл, сохраняя исторические подтверждения.</summary>
    Task ReleaseAsync(DocumentSaveRemainderPersistenceCapture capture, CancellationToken token);
}
