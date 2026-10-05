using System.Collections.Immutable;
using System.Data;
using System.Globalization;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Shared original Similar RPC/result mapping for the persisted property editor and new-document review.</summary>
/// <remarks>No XML matcher, client normalization, writes or retry. The existing procedure owns every matching rule.
/// Original input-only wire descriptors/omissions are preserved. Hidden metadata remains private; bounded output
/// is materialized by DataAccess and sorted by visible actual identity before visual pagination.</remarks>
internal static class OriginalSimilarProcedure
{
    /// <summary>Rejects oversized original CSV before any RPC; raw number and person IDs are neither truncated nor normalized here.</summary>
    internal static string PersonList(ImmutableArray<int> ids)
    {
        string csv = string.Join(',', ids.Select(id => id.ToString(CultureInfo.InvariantCulture)));
        if (csv.Length > 100) throw new OriginalSimilarCapacityException();
        return csv;
    }

    /// <summary>Runs one finite original read and projects only allowed rows, never a partial success or save permission.</summary>
    internal static async Task<ImmutableArray<SimilarDocument>> ReadAsync(IBoundedProcedureQueryExecutor database, string operation,
        int typeId, string number, DateOnly? date, string people, int excludedDocumentId, SimilarDocumentMode mode, bool russian, CancellationToken token)
    {
        var parameters = ImmutableArray.CreateBuilder<DatabaseProcedureParameter>();
        parameters.Add(new("@КодТипаДокумента", SqlDbType.Int, typeId));
        parameters.Add(new("@НомерДокумента", SqlDbType.NVarChar, number));
        parameters.Add(new("@КодыЛиц", SqlDbType.NVarChar, people));
        if (mode != SimilarDocumentMode.TypeDefault)
            parameters.Add(new("@УсловиеПохожести", SqlDbType.TinyInt, mode == SimilarDocumentMode.PersonsAndDate ? (byte)0 : (byte)1));
        parameters.Add(new("@ДатаДокумента", SqlDbType.DateTime, date?.ToDateTime(TimeOnly.MinValue)));
        parameters.Add(new("@КодДокумента", SqlDbType.Int, excludedDocumentId));
        IReadOnlyList<OriginalRow> rows;
        try { rows = await database.ReadProcedureAsync<OriginalRow>(operation, "sp_ПохожиеДокументы", parameters.ToImmutable(), 4096, token).ConfigureAwait(false); }
        catch (DatabaseResultCapacityException) { throw new OriginalSimilarCapacityException(); }
        if (rows.Count > 4096) throw new OriginalSimilarCapacityException();
        if (rows.Any(x => x.КодДокумента <= 0 || x.КодДокумента == excludedDocumentId || x.КодТипаДокумента <= 0 ||
            x.Права is not (0 or 1) || x.ЕстьДанные is not (0 or 1) || x.НазваниеДокумента?.Length > 100 ||
            x.ТипДокумента?.Length > 100 || x.TypeDoc?.Length > 100 || x.НомерДокумента?.Length > 50 || x.Описание?.Length > 500) ||
            rows.Select(x => x.КодДокумента).Distinct().Count() != rows.Count)
            throw new InvalidDataException("Invalid original similarity contract.");
        return rows.Where(x => x.Права == 1).OrderBy(x => x.КодДокумента).Select(x => new SimilarDocument(x.КодДокумента, x.КодТипаДокумента,
            x.НазваниеДокумента ?? "", (russian ? x.ТипДокумента : x.TypeDoc) ?? "", x.НомерДокумента ?? "",
            x.ДатаДокумента is { } at ? DateOnly.FromDateTime(at) : null, x.Описание ?? "", x.ЕстьДанные == 1)).ToImmutableArray();
    }

    /// <summary>Exact original result columns, kept private even for denied candidates; never diagnostic data.</summary>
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

/// <summary>Provider-private all-or-error capacity refusal; carries no criterion/result values or hidden counts.</summary>
internal sealed class OriginalSimilarCapacityException : Exception;
