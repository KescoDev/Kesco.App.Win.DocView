using System.Collections.Immutable;
using System.Data;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Исходные объединение и удаление master и удаление электронных данных с полными исходными сведениями и каскадными действиями сервера.</summary>
/// <remarks>No mode-zero 'test' dispatch, client cascades, audit writes, outer transaction, new procedure or retry.</remarks>
public sealed class SqlNativeArchiveMutationRepository(INonTransactionalDatabaseExecutor database, INonQueryDatabaseExecutor procedures,
    string machineName) : INativeArchiveMutationRepository
{
    private readonly SqlNativeImageDeletionRepository facts = new(database, procedures, machineName);
    /// <inheritdoc />
    public Task<DocumentMergeFacts?> ReadAsync(DocumentReadContext origin, int documentId, CancellationToken token) => facts.ReadAsync(origin, documentId, token);
    /// <inheritdoc />
    public async Task<DocumentSaveIssue> CheckAsync(NativeArchiveMutationRequest request, CancellationToken token)
    {
        request.Validate();
        foreach (var before in request.Second is null ? new[] { request.First } : new[] { request.First, request.Second })
        {
            var current = await ReadAsync(before.Origin, before.Properties.DocumentId, token).ConfigureAwait(false);
            if (current is null || current.Properties.ActorId != before.Properties.ActorId || current.Properties.AllowedFields != DocumentPropertyFields.All)
                return DocumentSaveIssue.Denied;
            if (!before.HasSameRevision(current)) return DocumentSaveIssue.Conflict;
        }
        var removed = request.Kind == NativeArchiveMutationKind.Merge && request.Merge!.RemovedDocumentId != request.First.Properties.DocumentId ? request.Second! : request.First;
        if (request.Kind == NativeArchiveMutationKind.ElectronicFormDelete)
        {
            if (!removed.Properties.HasElectronicData || removed.Properties.Signatures.Any(signature => signature.ImageId is null)) return DocumentSaveIssue.Denied;
            if (request.DeletesWholeDocument && !request.WholeDocumentConfirmed) return DocumentSaveIssue.ReviewRequired;
            if (!request.DeletesWholeDocument && removed.Images.Any(image => image.IsPrinted)) return DocumentSaveIssue.Denied;
        }
        if (request.Kind == NativeArchiveMutationKind.Merge || request.DeletesWholeDocument)
        { if (!removed.Properties.Signatures.IsEmpty) return DocumentSaveIssue.Denied; }
        if (request.DeletesWholeDocument)
        {
            var denied = await database.QueryAsync<int>("Save.Mutation.DocumentHistory", """
                SELECT CASE WHEN (EXISTS (
                        SELECT 1
                        FROM vwИзображенияДокументов
                        WHERE КодДокумента = @DocumentId
                        AND КодПечатнойФормы IS NULL)
                    AND NOT EXISTS (
                        SELECT 1
                        FROM Инвентаризация.dbo.fn_ТекущиеРоли ()
                        WHERE КодРоли = 20))
                OR EXISTS (
                    SELECT 1
                    FROM vwИзображенияДокументовlog
                    WHERE КодДокумента = @DocumentId
                    AND Direction = 2) THEN 1
                ELSE 0
                END;
                """, new { DocumentId = removed.Properties.DocumentId }, token).ConfigureAwait(false);
            if (denied.Count != 1 || denied[0] is not (0 or 1)) throw new InvalidDataException("Invalid deletion history admission.");
            if (denied[0] == 1) return DocumentSaveIssue.Denied;
        }
        return DocumentSaveIssue.None;
    }
    /// <inheritdoc />
    public async Task ExecuteAsync(NativeArchiveMutationRequest request, CancellationToken token)
    {
        request.Validate();
        if (request.Kind == NativeArchiveMutationKind.ElectronicFormDelete && !request.DeletesWholeDocument)
        {
            // Общий исходный DocDataData.Delete(docID): удаление одной строки представления. Триггеры отвечают за все последствия для связей, лиц и уведомлений.
            var rows = await database.ExecuteNonAtomicAsync<Responded>("Save.Mutation.ElectronicData", """
                DELETE
                FROM vwДокументыДанные
                WHERE КодДокумента = @ID;
                SELECT 1 AS Value;
                """, new { ID = request.First.Properties.DocumentId }, token).ConfigureAwait(false);
            if (rows.Count != 1 || rows[0].Value != 1) throw new InvalidDataException("Missing original electronic-data deletion response.");
            return;
        }
        if (request.Kind == NativeArchiveMutationKind.Merge && request.Merge!.SurvivingDocumentId == request.First.Properties.DocumentId)
        {
            // PropertiesDBDocDialog.SaveDoc применяет реквизиты первого окна перед передачей главного документа, только если тот сохраняется.
            // Это исходные столбцы свойств. Полей аудита, поддерживаемых клиентом, и фиктивного обновления для снятия запрета прав нет.
            var values = request.First.Properties.Values;
            var rows = await database.ExecuteNonAtomicAsync<Responded>("Save.Mutation.MergeProperties", """
                UPDATE vwДокументы SET КодТипаДокумента = @TypeID,
                НазваниеДокумента = @Name,
                НомерДокумента = @Number,
                ДатаДокумента = @Date,
                Защищен = @Protected,
                Описание = @Descr
                WHERE КодДокумента = @DocID;
                SELECT 1 AS Value;
                """, new { DocID = request.First.Properties.DocumentId, TypeID = values.TypeId, Name = values.Name, Number = values.Number,
                    Date = request.First.Properties.PersistedDate, Protected = values.Protected, Descr = request.Merge.Description }, token).ConfigureAwait(false);
            if (rows.Count != 1 || rows[0].Value != 1) throw new InvalidDataException("Missing original merge property response.");
            var selected = request.First.Properties.Persons.Where(person => person.Position == 0).Select(person => person.PersonId).ToImmutableArray();
            if (!selected.IsEmpty)
            {
                var command = DocumentPersonSql.Build(request.First.Properties.DocumentId, selected);
                var personResponse = await database.ExecuteNonAtomicAsync<PersonsResponded>("Save.Mutation.MergePersons", command.Sql, command.Values, token).ConfigureAwait(false);
                if (personResponse.Count != 1 || personResponse[0].Responded != 1) throw new InvalidDataException("Missing original merge person response.");
            }
        }
        int removed = request.Merge?.RemovedDocumentId ?? request.First.Properties.DocumentId;
        int replacement = request.Merge?.SurvivingDocumentId ?? -1;
        await procedures.ExecuteProcedureAsync("Save.Mutation.Master", "master.dbo.sp_Delete_Документ",
            [new("@КодДокументаУдаляемого", SqlDbType.Int, removed), new("@КодДокументаЗамещающего", SqlDbType.Int, replacement),
                new("@Выполнить", SqlDbType.Bit, 1)], token).ConfigureAwait(false);
    }
    private sealed record Responded(int Value);
    private sealed record PersonsResponded(int Responded);
}
