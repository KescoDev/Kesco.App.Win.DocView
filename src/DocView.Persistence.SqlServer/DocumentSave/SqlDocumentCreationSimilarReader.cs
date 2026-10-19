using System.Collections.Immutable;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Исходный RPC sp_ПохожиеДокументы для создания с исходными передаваемыми параметрами и выводом только видимых строк.</summary>
/// <remarks>No substituted SQL matcher, XML wire extension, new writes, outer transaction or retry. Actor read
/// selects the original language; the existing procedure owns matching/rights observations. CSV100/result4096
/// bounds fail explicitly, never trim persons or return partial success. DataAccess owns sequential bounded
/// reader/command/connection/deadline. Selection requires a new exact target read before native save.</remarks>
public sealed class SqlDocumentCreationSimilarReader(IBoundedProcedureQueryExecutor database) : IDocumentCreationSimilarReader
{
    /// <inheritdoc />
    public async Task<ImmutableArray<SimilarDocument>?> ReadAsync(DocumentCreationSimilarQuery query, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(query); query.Validate();
        try
        {
            string people = OriginalSimilarProcedure.PersonList(query.PersonIds);
            var actors = await database.QueryAsync<ActorRow>("Save.Creation.SimilarActor", """
                SELECT TOP (2) КодСотрудника AS Id,
                Язык AS Language
                FROM Инвентаризация.dbo.Сотрудники
                WHERE SID = SUSER_SID ()
                AND EXISTS (
                    SELECT 1
                    FROM ТипыДокументов
                    WHERE КодТипаДокумента = @TypeId);
                """, new { query.TypeId }, token).ConfigureAwait(false);
            if (actors.Count != 1 || actors[0].Id != query.ActorId) return null;
            return await OriginalSimilarProcedure.ReadAsync(database, "Save.Creation.Similar", query.TypeId, query.Number, query.Date,
                people, 0, query.Mode, actors[0].Language == "ru", token).ConfigureAwait(false);
        }
        catch (OriginalSimilarCapacityException) { throw new DocumentSaveOperationException(DocumentSaveIssue.CriteriaCapacityExceeded); }
        catch (DatabaseFailureException) { throw new DocumentSaveOperationException(DocumentSaveIssue.DependencyFailed); }
    }

    /// <summary>Наблюдение текущего единственного исполнителя и языка без загрузки названий и настроек.</summary>
    private sealed record ActorRow(int Id, string? Language);
}
