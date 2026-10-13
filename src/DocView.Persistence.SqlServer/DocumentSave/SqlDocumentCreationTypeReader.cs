using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>One bounded current type-property read replacing the original process-wide full type-table cache.</summary>
/// <remarks>Original NameExist, НаличиеФормы and СоздаватьЗащищеным fields retain their meanings. Used by B13
/// DocumentCreationTypeService on any context, without SQL writes/settings initialization/new columns. DataAccess
/// owns connection/reader/deadline/cancellation; current observation is not an atomic dispatch permission.</remarks>
public sealed class SqlDocumentCreationTypeReader(IDatabaseExecutor database) : IDocumentCreationTypeReader
{
    /// <inheritdoc />
    public async Task<DocumentCreationTypeOptions?> ReadAsync(int actorId, int typeId, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(actorId); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(typeId);
        try
        {
            var rows = await database.QueryAsync<Row>("Save.Creation.TypeOptions", """
                IF (
                    SELECT COUNT (*)
                    FROM Инвентаризация.dbo.Сотрудники
                    WHERE SID = SUSER_SID ()) <> 1
                RETURN;
                SELECT t.КодТипаДокумента AS TypeId,
                CONVERT (bit, CASE WHEN t.NameExist > 0 THEN 1
                    ELSE 0
                    END) AS HasCustomName,
                t.СоздаватьЗащищеным AS DefaultProtection,
                t.НаличиеФормы AS FormPresent
                FROM ТипыДокументов t
                WHERE t.КодТипаДокумента = @TypeId
                AND EXISTS (
                    SELECT 1
                    FROM Инвентаризация.dbo.Сотрудники
                    WHERE SID = SUSER_SID ()
                    AND КодСотрудника = @ActorId);
                """, new { TypeId = typeId, ActorId = actorId }, token).ConfigureAwait(false);
            if (rows.Count == 0) return null;
            if (rows.Count != 1 || rows[0].TypeId != typeId) throw new InvalidDataException("Invalid creation type observation.");
            var row = rows[0];
            return new(row.TypeId, row.HasCustomName, row.DefaultProtection, row.FormPresent == 2);
        }
        catch (DatabaseFailureException) { throw new DocumentSaveOperationException(DocumentSaveIssue.DependencyFailed); }
    }

    /// <summary>Original SQL bit protection and tinyint form fields; DIV-124 fixes the original byte/bool mismatch.</summary>
    private sealed record Row(int TypeId, bool HasCustomName, bool? DefaultProtection, byte? FormPresent);
}
