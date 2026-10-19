namespace DocView.Application;

/// <summary>Точное некэшируемое наблюдение прав отправки, независимое от списков прав сотрудников и доступа к редактированию.</summary>
/// <remarks>Future release composition calls through DocumentReleaseAdmission for a finite read deadline.
/// Implementations own async dependency work; null explicitly means the original unsaved function route.
/// A positive ID is required for archive reads. No source availability, cache or release capability is returned.</remarks>
public interface IDocumentReleaseRightsReader
{
    /// <summary>Читает одну текущую независимую маску; отмена вызывающей стороны передаётся, ошибочное чтение не подставляет запасное значение.</summary>
    Task<DocumentReleaseReadResult<DocumentReleaseRightsObservation>> ReadAsync(int? documentId, CancellationToken token);
}

/// <summary>Существующая нормализация зафиксированной причины выгрузки поставщиком, отдельная от проверки и отправки аудита.</summary>
/// <remarks>Used by DocumentReleaseAdmission before the single archive audit. Implementations preserve raw input
/// separately, own cancellable async reads and never substitute raw text for a failed SQL projection.</remarks>
public interface IDocumentReleaseReasonProjector
{
    /// <summary>Преобразует допустимый ввод с удалёнными краевыми пробелами существующими SQL-функциями; аудит не выполняется.</summary>
    Task<DocumentReleaseReadResult<DocumentReleaseProjectedReason>> ProjectAsync(string rawReason, CancellationToken token);
}

/// <summary>Единственный архивный аудит выгрузки по исходному образцу, без локального вывода, отметки, транзакции и компенсации.</summary>
/// <remarks>Called only after reason projection. Implementations validate before dispatch, observe started work,
/// distinguish known pre-dispatch refusal from possible effect, preserve confirmed identity after late cancellation
/// and never retry/read back/delete. Native connections/results belong to the existing DataAccess executor.</remarks>
public interface IArchiveDownloadAuditWriter
{
    /// <summary>Возвращает только допуск аудита; Unknown запрещает автоматический повтор и не даёт полномочий вывода.</summary>
    Task<DocumentReleaseAuditResult> WriteAsync(DocumentReleaseAuditRequest request, CancellationToken token);
}
