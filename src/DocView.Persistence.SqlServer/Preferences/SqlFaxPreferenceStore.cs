using System.Collections.Immutable;
using System.Data;
using DocView.Application;
using DocView.DataAccess;

namespace DocView.Persistence.SqlServer;

/// <summary>Исходные поля факсов SettingsDALC; остальные настройки и серверные столбцы не записывает.</summary>
public sealed class SqlFaxPreferenceStore(ITextNonQueryDatabaseExecutor database) : IFaxPreferenceStore
{
    private sealed class Row
    {
        public bool? IncomingUnsavedOnly { get; set; }
        public bool? OutgoingUnsavedOnly { get; set; }
    }
    /// <inheritdoc />
    public async Task<FaxPreferences> ReadAsync(CancellationToken token)
    {
        var row = (await database.QueryAsync<Row>("FaxPreferences.Read",
            """
                SELECT TOP 1 ФаксыВходящиеТолькоНеСохранённые AS IncomingUnsavedOnly,
                ФаксыОтправленныеТолькоНеСохранённые AS OutgoingUnsavedOnly
                FROM vwНастройки
                """,
            null, token).ConfigureAwait(false)).SingleOrDefault() ?? throw new InvalidOperationException("Operator settings mapping unavailable.");
        return new(row.IncomingUnsavedOnly ?? true, row.OutgoingUnsavedOnly ?? false);
    }
    /// <inheritdoc />
    public async Task<bool> SaveAsync(FaxPreferences original, FaxPreferences next, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); var fields = new List<string>(); var parameters = ImmutableArray.CreateBuilder<DatabaseProcedureParameter>();
        if (original.IncomingUnsavedOnly != next.IncomingUnsavedOnly)
        { fields.Add("ФаксыВходящиеТолькоНеСохранённые = @IncomingUnsavedOnly"); parameters.Add(new("@IncomingUnsavedOnly", SqlDbType.Bit, next.IncomingUnsavedOnly)); }
        if (original.OutgoingUnsavedOnly != next.OutgoingUnsavedOnly)
        { fields.Add("ФаксыОтправленныеТолькоНеСохранённые = @OutgoingUnsavedOnly"); parameters.Add(new("@OutgoingUnsavedOnly", SqlDbType.Bit, next.OutgoingUnsavedOnly)); }
        if (fields.Count == 0) return true;
        var result = await database.ExecuteTextAsync("FaxPreferences.Change", "UPDATE vwНастройки SET " + string.Join(", ", fields),
            parameters.ToImmutable(), token).ConfigureAwait(false);
        if (result.AffectedRows < 0) throw new InvalidOperationException("Settings update cardinality unconfirmed.");
        return result.AffectedRows > 0;
    }
}
