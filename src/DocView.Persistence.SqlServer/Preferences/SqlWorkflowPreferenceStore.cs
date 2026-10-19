using System.Collections.Immutable;
using System.Data;
using DocView.Application;
using DocView.DataAccess;

namespace DocView.Persistence.SqlServer;

/// <summary>Остальные исходные поля представления SettingsDALC; без лишнего аудита, записи значений по умолчанию, процедуры и транзакции.</summary>
public sealed class SqlWorkflowPreferenceStore(ITextNonQueryDatabaseExecutor database) : IWorkflowPreferenceStore
{
    private sealed class Row
    {
        public bool? BarcodeMultipleDocuments { get; set; }
        public bool? PersonalMailingListsFirst { get; set; }
        public bool? ShowNews { get; set; }
        public byte? FolderRefreshMinutes { get; set; }
        public string? PersonPrinter { get; set; }
    }
    /// <inheritdoc />
    public async Task<WorkflowPreferences> ReadAsync(CancellationToken token)
    {
        var row = (await database.QueryAsync<Row>("WorkflowPreferences.Read",
            """
                SELECT TOP 1 ИскатьНесколькоДокументовПоШтрихкоду AS BarcodeMultipleDocuments,
                ЛичныеСпискиРассылкиПоказыватьПервыми AS PersonalMailingListsFirst,
                ПоказыватьНовости AS ShowNews,
                ВремяОбновленияПапокЗапросов AS FolderRefreshMinutes,
                Принтер AS PersonPrinter
                FROM vwНастройки
                """,
            null, token).ConfigureAwait(false)).SingleOrDefault() ?? throw new InvalidOperationException("Operator settings mapping unavailable.");
        var value = new WorkflowPreferences(row.BarcodeMultipleDocuments ?? true, row.PersonalMailingListsFirst ?? true,
            row.ShowNews ?? false, row.FolderRefreshMinutes, row.PersonPrinter ?? ""); value.Validate(); return value;
    }
    /// <inheritdoc />
    public async Task<bool> SaveAsync(WorkflowPreferences original, WorkflowPreferences next, CancellationToken token)
    {
        original.Validate(); next.Validate(); token.ThrowIfCancellationRequested();
        var fields = new List<string>(); var parameters = ImmutableArray.CreateBuilder<DatabaseProcedureParameter>();
        void Add(string field, string name, SqlDbType type, object? before, object after)
        { if (!Equals(before, after)) { fields.Add(field + " = " + name); parameters.Add(new(name, type, after)); } }
        Add("ИскатьНесколькоДокументовПоШтрихкоду", "@BarcodeMultipleDocuments", SqlDbType.Bit, original.BarcodeMultipleDocuments, next.BarcodeMultipleDocuments);
        Add("ЛичныеСпискиРассылкиПоказыватьПервыми", "@PersonalMailingListsFirst", SqlDbType.Bit, original.PersonalMailingListsFirst, next.PersonalMailingListsFirst);
        Add("ПоказыватьНовости", "@ShowNews", SqlDbType.Bit, original.ShowNews, next.ShowNews);
        if (next.FolderRefreshMinutes is byte minutes) Add("ВремяОбновленияПапокЗапросов", "@FolderRefreshMinutes", SqlDbType.TinyInt, original.FolderRefreshMinutes, minutes);
        Add("Принтер", "@PersonPrinter", SqlDbType.VarChar, original.PersonPrinter, next.PersonPrinter);
        if (fields.Count == 0) return true;
        var result = await database.ExecuteTextAsync("WorkflowPreferences.Change", "UPDATE vwНастройки SET " + string.Join(", ", fields), parameters.ToImmutable(), token).ConfigureAwait(false);
        if (result.AffectedRows < 0) throw new InvalidOperationException("Settings update cardinality unconfirmed.");
        return result.AffectedRows > 0;
    }
}
