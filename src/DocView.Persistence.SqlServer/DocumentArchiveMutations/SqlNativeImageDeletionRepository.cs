using System.Collections.Immutable;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Исходная процедура удаления изображения и проверки с сохранением серверных истории удаления, основного указателя и аудита.</summary>
/// <remarks>No direct image/table/audit writes, new parameters, outer transaction, physical cleanup or retry.
/// Fresh reads are preflights; the original procedure remains authority and keeps its original commit boundaries.</remarks>
public sealed class SqlNativeImageDeletionRepository(INonTransactionalDatabaseExecutor database,
    INonQueryDatabaseExecutor procedures, string machineName) : INativeImageDeletionRepository
{
    private readonly SqlDocumentPropertyStore properties = new(database);
    private readonly SqlDocumentContentReader content = new(database, machineName);
    /// <inheritdoc />
    public async Task<DocumentMergeFacts?> ReadAsync(DocumentReadContext origin, int documentId, CancellationToken token)
    {
        if (origin is SimulatorDocumentContext) throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        var before = await properties.ReadAsync(origin, documentId, token).ConfigureAwait(false);
        var images = await content.ReadAsync(origin, documentId, token).ConfigureAwait(false);
        var after = await properties.ReadAsync(origin, documentId, token).ConfigureAwait(false);
        if (before is null || images is null || after is null) return null;
        if (!before.HasSameRevision(after) || after.HasElectronicData != images.HasElectronicData)
            throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
        var facts = new DocumentMergeFacts(origin, after, [.. images.Images], images.MainImageId); facts.Validate(); return facts;
    }
    /// <inheritdoc />
    public async Task<DocumentSaveIssue> CheckAsync(DocumentImageDeletionRequest request, CancellationToken token)
    {
        request.Validate(); var current = await ReadAsync(request.Original.Origin, request.Original.Properties.DocumentId, token).ConfigureAwait(false);
        if (current is null || current.Properties.ActorId != request.Original.Properties.ActorId || current.Properties.AllowedFields != DocumentPropertyFields.All)
            return DocumentSaveIssue.Denied;
        if (!request.Original.HasSameRevision(current)) return DocumentSaveIssue.Conflict;
        if (DocumentMergeRules.ReviewImageDeletion(current, request.ImageId) != DocumentArchiveMutationIssue.None) return DocumentSaveIssue.Denied;
        // Точно сохраняем исходное соединение истории факсов, включая исторические столбцы. Не «исправляем» серверную семантику.
        var history = await database.QueryAsync<int>("Save.DeleteImage.History", """
            SELECT CASE WHEN EXISTS (
                SELECT 1
                FROM logEmail
                WHERE КодИзображенияДокумента = @ImageID)
            OR EXISTS (
                SELECT 1
                FROM [log] X
                INNER
                JOIN Факсы_ИзображенияДокументов f ON X.КодФакса = f.КодИзображенияДокумента
                WHERE f.КодИзображенияДокумента = @ImageID)
            OR EXISTS (
                SELECT 1
                FROM logSaveDisk
                WHERE КодИзображенияДокумента = @ImageID)
            OR EXISTS (
                SELECT 1
                FROM logPrint
                WHERE КодИзображенияДокумента = @ImageID) THEN 1
            ELSE 0
            END;
            """, new { ImageID = request.ImageId }, token).ConfigureAwait(false);
        if (history.Count != 1 || history[0] is not (0 or 1)) throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
        return history[0] == 0 ? DocumentSaveIssue.None : DocumentSaveIssue.Denied;
    }
    /// <inheritdoc />
    public async Task DeleteAsync(int imageId, CancellationToken token) =>
        _ = await procedures.ExecuteProcedureAsync("Save.DeleteImage.Dispatch", SqlArchiveImageDeleteProcedure.Name,
            SqlArchiveImageDeleteProcedure.Build(imageId), token).ConfigureAwait(false);
}
