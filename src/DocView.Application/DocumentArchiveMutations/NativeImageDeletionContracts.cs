using DocView.Domain;

namespace DocView.Application;

/// <summary>Исходный реальный адаптер чтения, допуска и удаления точного изображения; предварительная проверка не обеспечивает атомарность между клиентами.</summary>
public interface INativeImageDeletionRepository
{
    /// <summary>Текущий исходный набор видимых свойств и изображений, без поиска и удаления файлов.</summary>
    Task<DocumentMergeFacts?> ReadAsync(DocumentReadContext origin, int documentId, CancellationToken token);
    /// <summary>Исходные ограничения основного изображения, подписей и истории выпуска и повторная проверка полного исходного состояния.</summary>
    Task<DocumentSaveIssue> CheckAsync(DocumentImageDeletionRequest request, CancellationToken token);
    /// <summary>Один исходный вызов процедуры без квалификатора с одним целочисленным аргументом; ошибка или отмена возможны после фиксации.</summary>
    Task DeleteAsync(int imageId, CancellationToken token);
}

/// <summary>Скалярная оболочка существующего закрытого журнала сохранения; без открытых метаданных документа и команды повторного выполнения.</summary>
public sealed record NativeImageDeletionEntry(Guid OperationId, long Revision, int ActorId, int DocumentId, int ImageId,
    string BeforeFingerprint, string ProtectedState, string Phase, string RecordKind = "NativeImageDeletion.v1")
{
    /// <summary>Отклоняет противоречивую или чрезмерную скалярную идентичность и неверную форму непрозрачных данных.</summary>
    public void Validate()
    {
        if (OperationId == Guid.Empty || Revision < 0 || ActorId <= 0 || DocumentId <= 0 || ImageId <= 0 ||
            BeforeFingerprint is null || BeforeFingerprint.Length != 64 || !BeforeFingerprint.All(char.IsAsciiHexDigit) ||
            !DocumentSaveAcquisitionCorrelation.ValidEnvelope(ProtectedState) || ProtectedState is null ||
            Phase is not ("Accepted" or "DispatchIntent" or "Confirmed" or "Aborted") || RecordKind != "NativeImageDeletion.v1")
            throw new InvalidDataException("Invalid native image deletion journal envelope.");
    }
    /// <summary>Не допускает защищённые метаданные и контрольные отпечатки в диагностику.</summary>
    public override string ToString() => nameof(NativeImageDeletionEntry);
}

/// <summary>Дополнительные записи удаления изображений через существующий обработчик журнала, область, блокировку и условное хранение.</summary>
public interface INativeImageDeletionJournal
{
    /// <summary>Только эта точная историческая операция, без повторного чтения и удаления текущего архивного содержимого.</summary>
    Task<NativeImageDeletionEntry?> ReadImageDeletionAsync(Guid operationId, CancellationToken token);
    /// <summary>Устойчивый барьер только для движения вперёд либо точная зашифрованная квитанция; не создаёт второй протокол журнала.</summary>
    Task WriteImageDeletionAsync(NativeImageDeletionEntry next, long? expectedRevision, CancellationToken token);
}
