using System.Collections.Immutable;
using System.Data;
using System.Globalization;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Original sp_ПохожиеДокументы RPC for creation, with source wire inputs and visible-only output projection.</summary>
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
        string people = string.Join(",", query.PersonIds.Select(x => x.ToString(CultureInfo.InvariantCulture)));
        if (people.Length > 100) throw new DocumentSaveOperationException(DocumentSaveIssue.CriteriaCapacityExceeded);
        try
        {
            var actors = await database.QueryAsync<ActorRow>("Save.Creation.SimilarActor", """
                SELECT TOP(2) КодСотрудника AS Id,Язык AS Language FROM Инвентаризация.dbo.Сотрудники
                WHERE SID=SUSER_SID() AND EXISTS(SELECT 1 FROM ТипыДокументов WHERE КодТипаДокумента=@TypeId);
                """, new { query.TypeId }, token).ConfigureAwait(false);
            if (actors.Count != 1 || actors[0].Id != query.ActorId) return null;
            var parameters = ImmutableArray.CreateBuilder<DatabaseProcedureParameter>();
            parameters.Add(new("@КодТипаДокумента", SqlDbType.Int, query.TypeId));
            parameters.Add(new("@НомерДокумента", SqlDbType.NVarChar, query.Number));
            parameters.Add(new("@КодыЛиц", SqlDbType.NVarChar, people));
            if (query.Mode != SimilarDocumentMode.TypeDefault)
                parameters.Add(new("@УсловиеПохожести", SqlDbType.TinyInt, query.Mode == SimilarDocumentMode.PersonsAndDate ? (byte)0 : (byte)1));
            parameters.Add(new("@ДатаДокумента", SqlDbType.DateTime, query.Date?.ToDateTime(TimeOnly.MinValue)));
            parameters.Add(new("@КодДокумента", SqlDbType.Int, 0));
            var rows = await database.ReadProcedureAsync<OriginalRow>("Save.Creation.Similar", "sp_ПохожиеДокументы",
                parameters.ToImmutable(), 4096, token).ConfigureAwait(false);
            if (rows.Any(x => x.КодДокумента <= 0 || x.КодТипаДокумента <= 0 || x.Права is not (0 or 1) || x.ЕстьДанные is not (0 or 1)) ||
                rows.Select(x => x.КодДокумента).Distinct().Count() != rows.Count)
                throw new InvalidDataException("Invalid original similarity flags/identities.");
            // Hidden row metadata never leaves this provider, including through errors or counts.
            bool russian = actors[0].Language == "ru";
            return rows.Where(x => x.Права == 1).Select(x => new SimilarDocument(x.КодДокумента, x.КодТипаДокумента,
                x.НазваниеДокумента ?? "", (russian ? x.ТипДокумента : x.TypeDoc) ?? "", x.НомерДокумента ?? "",
                x.ДатаДокумента is { } date ? DateOnly.FromDateTime(date) : null, x.Описание ?? "", x.ЕстьДанные == 1)).ToImmutableArray();
        }
        catch (DatabaseResultCapacityException) { throw new DocumentSaveOperationException(DocumentSaveIssue.CriteriaCapacityExceeded); }
        catch (DatabaseFailureException) { throw new DocumentSaveOperationException(DocumentSaveIssue.DependencyFailed); }
    }

    /// <summary>Current unique actor/language observation; captions and settings are not loaded.</summary>
    private sealed record ActorRow(int Id, string? Language);
    /// <summary>Exact original procedure columns, private to the provider and excluded from all diagnostics.</summary>
    private sealed class OriginalRow
    {
        public int КодДокумента { get; set; }
        public int КодТипаДокумента { get; set; }
        public string? НазваниеДокумента { get; set; }
        public string? ТипДокумента { get; set; }
        public string? TypeDoc { get; set; }
        public string? НомерДокумента { get; set; }
        public string? Описание { get; set; }
        public DateTime? ДатаДокумента { get; set; }
        public int Права { get; set; }
        public int ЕстьДанные { get; set; }
    }
}
