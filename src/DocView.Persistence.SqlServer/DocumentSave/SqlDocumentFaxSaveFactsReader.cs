using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Исходное чтение полученного факса и лиц по умолчанию без регистрации и изменения факса.</summary>
/// <remarks>Used by DocumentFaxSaveCaptureService before the common save review. Preserves the original
/// fax/association LEFT JOIN and separate sender-contact/folder-person queries, including unordered TOP1,
/// NOLOCK and raw-address suffix matching. Current-employee/direction checks are supplemental read-only
/// guards, not a claim, file authority or atomic snapshot. SQL syntax targets 2008 R2; DataAccess owns
/// connections/readers and finite command deadlines. No retry, transaction, source path or DML.</remarks>
public sealed class SqlDocumentFaxSaveFactsReader(IDatabaseExecutor database) : IDocumentFaxSaveFactsReader
{
    private readonly IDatabaseExecutor executor = database ?? throw new ArgumentNullException(nameof(database));

    /// <inheritdoc />
    public async Task<DocumentFaxSaveFacts?> ReadAsync(DocumentReadContext origin, int actorId,
        DocumentSaveFax fax, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(origin); ArgumentNullException.ThrowIfNull(fax);
        if (actorId <= 0 || fax.FaxId <= 0 || origin is not FaxAcquisitionContext context ||
            context.ActorId != actorId || context.FaxId != fax.FaxId || context.Incoming != fax.Incoming)
            throw new ArgumentException("An exact native fax acquisition context is required.");
        token.ThrowIfCancellationRequested();
        try
        {
            var rows = await executor.QueryAsync<FaxRow>("Save.Fax.Facts", """
                IF (
                    SELECT COUNT (*)
                    FROM Инвентаризация.dbo.Сотрудники
                    WHERE SID = SUSER_SID ()) <> 1
                RETURN;
                IF NOT EXISTS (
                    SELECT 1
                    FROM Инвентаризация.dbo.Сотрудники
                    WHERE SID = SUSER_SID ()
                    AND КодСотрудника = @ActorId)
                RETURN;
                SELECT TOP (2) f.КодФакса AS FaxId,
                f.КодПапкиФаксов AS FolderId,
                f.Direction,
                f.ВремяКонцаПередачи AS TransferEndedAt,
                f.АдресОтправителя AS SenderAddress,
                i.КодИзображенияДокумента AS AssociatedImageId,
                f.FileName AS SourceFileName
                FROM vwФаксы f
                LEFT
                JOIN Факсы_ИзображенияДокументов i ON i.КодФакса = f.КодФакса
                WHERE f.КодФакса = @ID;
                """, new { ID = fax.FaxId, ActorId = actorId }, token).ConfigureAwait(false);
            if (rows.Count == 0) return null;
            if (rows.Count != 1) throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            var row = rows[0];
            if (row.FaxId != fax.FaxId || row.FolderId <= 0 || row.Direction != (fax.Incoming ? 1 : 2))
                throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
            string address = row.SenderAddress ?? string.Empty;
            if (address.Length > 4096 || address.Contains('\0'))
                throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
            // Прежнее приложение останавливается до запросов значений по умолчанию, если LEFT JOIN уже содержит изображение.
            if (row.AssociatedImageId is not null)
                return Create(origin, actorId, fax, row, address, null, null);
            PersonRow? sender = null;
            if (!string.IsNullOrEmpty(address) && address.Trim().Replace("+", string.Empty).Length >= 7)
            {
                var senders = await executor.QueryAsync<PersonRow>("Save.Fax.Sender", """
                    SELECT TOP 1 L.КодЛица AS PersonId,
                    L.Кличка AS Name
                    FROM Справочники.dbo.vwКонтакты K (nolock)
                    INNER
                    JOIN Справочники.dbo.vwЛица L (nolock) ON K.КодЛица = L.КодЛица
                    INNER
                    JOIN Справочники.dbo.ТипыКонтактов T ON K.КодТипаКонтакта = T.КодТипаКонтакта
                    WHERE T.Категория = 3
                    AND K.КонтактRL LIKE '%' + REVERSE (SUBSTRING (REVERSE (RTRIM (@FromAdres)), 1, 7));
                    """, new { FromAdres = address }, token).ConfigureAwait(false);
                sender = senders.SingleOrDefault();
            }
            var recipients = await executor.QueryAsync<PersonRow>("Save.Fax.Recipient", """
                SELECT TOP (2) F.КодЛица AS PersonId,
                P.Кличка AS Name
                FROM vwПапкиФаксов F (nolock)
                INNER
                JOIN Справочники.dbo.vwЛица P (nolock) ON F.КодЛица = P.КодЛица
                WHERE F.КодПапкиФаксов = @ID;
                """, new { ID = row.FolderId }, token).ConfigureAwait(false);
            if (recipients.Count > 1) throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
            var facts = Create(origin, actorId, fax, row, address, sender, recipients.SingleOrDefault());
            facts.Validate();
            return facts;
        }
        catch (DatabaseFailureException) { throw new DocumentSaveOperationException(DocumentSaveIssue.DependencyFailed); }
    }

    /// <summary>Сопоставляет исходные необязательные значения; неизвестные лица остаются нулём и не превращаются в угаданные идентификаторы.</summary>
    private static DocumentFaxSaveFacts Create(DocumentReadContext origin, int actorId, DocumentSaveFax fax,
        FaxRow row, string address, PersonRow? sender, PersonRow? recipient) =>
        new(origin, actorId, fax, row.FolderId, row.TransferEndedAt, row.AssociatedImageId, address,
            sender?.PersonId ?? 0, sender?.Name ?? string.Empty, recipient?.PersonId ?? 0, recipient?.Name ?? string.Empty)
        { SourceFileName = row.SourceFileName ?? "" };

    /// <summary>Минимальная исходная строка; имена файлов и метаданные передачи не дают полномочий содержимого.</summary>
    private sealed record FaxRow(int FaxId, int FolderId, int Direction, DateTime? TransferEndedAt,
        string? SenderAddress, int? AssociatedImageId, string? SourceFileName);

    /// <summary>Закрытые исходные лица редактируемого черновика реквизитов, а не диагностика и данные журнала восстановления.</summary>
    private sealed record PersonRow(int PersonId, string? Name);
}
