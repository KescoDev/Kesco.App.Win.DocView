using System.Collections.Immutable;
using System.Data;
using DocView.Application;
using DocView.DataAccess;

namespace DocView.Persistence.SqlServer;

/// <summary>Исходные представление и поля SettingsDALC с параметризованными обновлениями изменённых полей, без инициализатора и повторов.</summary>
public sealed class SqlMessagePreferenceStore(ITextNonQueryDatabaseExecutor database) : IMessagePreferenceStore
{
    private sealed class Row
    {
        public bool? NotifyMessage { get; set; }
        public int? ReadTimeout { get; set; }
        public bool? DeleteConfirm { get; set; }
        public bool? GotoNext { get; set; }
        public bool? MessageOnEndSign { get; set; }
        public byte? ReadOnEndWork { get; set; }
    }
    /// <inheritdoc />
    public async Task<MessagePreferences> ReadAsync(CancellationToken token)
    {
        const string sql = """
            SELECT TOP 1 УведомлениеСообщения AS NotifyMessage,
            ВремяОтметкиПрочтения AS ReadTimeout,
            ПодтвУдаления AS DeleteConfirm,
            ПереходНаСледующийПриОтправкеСообщения AS GotoNext,
            ПодписьВыполненоСообщение AS MessageOnEndSign,
            ПрочитыватьСообщениеПриЗавершенииРаботы AS ReadOnEndWork
            FROM vwНастройки
            """;
        var row = (await database.QueryAsync<Row>("MessagePreferences.Read", sql, null, token).ConfigureAwait(false)).SingleOrDefault()
            ?? throw new InvalidOperationException("Operator settings mapping unavailable.");
        var value = new MessagePreferences(row.NotifyMessage ?? true, row.ReadTimeout ?? 5000, row.DeleteConfirm ?? true,
            row.GotoNext ?? true, row.MessageOnEndSign ?? true, row.ReadOnEndWork is <= 2 ? row.ReadOnEndWork.Value : (byte)2);
        value.Validate(); return value;
    }
    /// <inheritdoc />
    public async Task<bool> SaveAsync(MessagePreferences original, MessagePreferences next, CancellationToken token)
    {
        original.Validate(); next.Validate(); token.ThrowIfCancellationRequested();
        var fields = new List<string>(); var parameters = ImmutableArray.CreateBuilder<DatabaseProcedureParameter>();
        void Add(string field, string name, SqlDbType type, object before, object after)
        { if (!Equals(before, after)) { fields.Add(field + " = " + name); parameters.Add(new(name, type, after)); } }
        Add("УведомлениеСообщения", "@NotifyMessage", SqlDbType.Bit, original.NotifyMessage, next.NotifyMessage);
        Add("ВремяОтметкиПрочтения", "@ReadTimeout", SqlDbType.Int, original.ReadTimeout, next.ReadTimeout);
        Add("ПодтвУдаления", "@DeleteConfirm", SqlDbType.Bit, original.DeleteConfirm, next.DeleteConfirm);
        Add("ПереходНаСледующийПриОтправкеСообщения", "@GotoNext", SqlDbType.Bit, original.GotoNext, next.GotoNext);
        Add("ПодписьВыполненоСообщение", "@MessageOnEndSign", SqlDbType.Bit, original.MessageOnEndSign, next.MessageOnEndSign);
        Add("ПрочитыватьСообщениеПриЗавершенииРаботы", "@ReadOnEndWork", SqlDbType.TinyInt, original.ReadOnEndWork, next.ReadOnEndWork);
        if (fields.Count == 0) return true;
        var result = await database.ExecuteTextAsync("MessagePreferences.Change", "UPDATE vwНастройки SET " + string.Join(", ", fields),
            parameters.ToImmutable(), token).ConfigureAwait(false);
        if (result.AffectedRows < 0) throw new InvalidOperationException("Settings update cardinality unconfirmed.");
        return result.AffectedRows > 0;
    }
}
