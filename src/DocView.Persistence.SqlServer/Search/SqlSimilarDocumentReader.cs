using System.Xml.Linq;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Исходный RPC Similar редактора сохранённых свойств после проверки точного источника и текущего лица только чтением.</summary>
/// <remarks>Original wire types/current exclusion ID/omissions and server normalization are shared with B13 creation.
/// CSV100/result4096 overflow is explicit; hidden rows never leave the provider. Visual pages slice a deterministic
/// bounded visible result, without replacing the original server matcher. DataAccess owns all database resources.</remarks>
public sealed class SqlSimilarDocumentReader(IBoundedProcedureQueryExecutor database) : ISimilarDocumentReader
{
    /// <inheritdoc />
    public async Task<SimilarDocumentPage?> ReadAsync(SimilarDocumentQuery query, PageRequest page, CancellationToken token)
    {
        if (query.TypeId <= 0 || query.Number is null || query.Number.Length > 50 || query.PersonIds.IsDefault ||
            query.PersonIds.Length is < 1 or > 1024 || query.PersonIds.Any(x => x <= 0) || query.PersonIds.Distinct().Count() != query.PersonIds.Length ||
            !Enum.IsDefined(query.Mode) || page.Size > 100) throw new ArgumentException("Invalid similarity query.");
        try
        {
            string people = OriginalSimilarProcedure.PersonList(query.PersonIds);
            var values = SqlDocumentPropertyStore.Parameters(query.Origin, query.CurrentDocumentId, out var prelude, out var filter);
            values["SimilarType"] = query.TypeId;
            values["SelectedPersons"] = new XElement("Persons", query.PersonIds.Select(id => new XElement("P", new XAttribute("Id", id)))).ToString(SaveOptions.DisableFormatting);
            var actors = await database.QueryAsync<ActorRow>("Properties.SimilarPreflight", DocumentPropertySql.Actor + prelude + $$"""
                IF NOT EXISTS (
                    SELECT 1
                    FROM dbo.vwДокументы d
                    WHERE d.КодДокумента = @DocumentId
                    AND ({{filter}}))
                RETURN;
                IF NOT EXISTS (
                    SELECT 1
                    FROM dbo.ТипыДокументов
                    WHERE КодТипаДокумента = @SimilarType)
                RETURN;
                DECLARE @SelectedXml xml = CONVERT (xml, @SelectedPersons);
                IF EXISTS (
                    SELECT p.value ('@Id', 'int')
                    FROM @SelectedXml.nodes ('/Persons/P') n (p)
                    WHERE NOT EXISTS (
                        SELECT 1
                        FROM Справочники.dbo.vwЛица visible
                        WHERE visible.КодЛица = p.value ('@Id', 'int'))
                    AND NOT EXISTS (
                        SELECT 1
                        FROM dbo.ЛицаДокументов original
                        WHERE original.КодДокумента = @DocumentId
                        AND original.КодЛица = p.value ('@Id', 'int')))
                RETURN;
                SELECT TOP (2) Язык AS Language
                FROM Инвентаризация.dbo.Сотрудники
                WHERE КодСотрудника = @PropertyActor;
                """, values, token).ConfigureAwait(false);
            if (actors.Count != 1) return null;
            var rows = await OriginalSimilarProcedure.ReadAsync(database, "Properties.Similar", query.TypeId, query.Number, query.Date,
                people, query.CurrentDocumentId, query.Mode, actors[0].Language == "ru", token).ConfigureAwait(false);
            var selected = rows.Skip(page.Offset).Take(page.Size + 1).ToArray();
            return new([.. selected.Take(page.Size)], selected.Length > page.Size);
        }
        catch (OriginalSimilarCapacityException) { throw new SimilarDocumentCapacityException(); }
    }

    /// <summary>Только язык исполнителя; полномочия проверены в той же предварительной проверке чтением.</summary>
    private sealed record ActorRow(string? Language);
}
