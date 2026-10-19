using System.Data;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Исходная процедура настроек каждого диалога сохранения и обновления выбора в ограниченном представлении без изменения документа.</summary>
/// <remarks>Used by DocumentSavePreferencesService. The existing procedure owns settings defaults/activity effects;
/// the original UPDATE owns exactly two or three save-choice columns. No SID/default/audit assignment, outer
/// transaction or retry is introduced. DataAccess owns connection/readers and finite deadlines. Actor preflight
/// and command are separate observations, not an atomic authorization snapshot.</remarks>
public sealed class SqlDocumentSavePreferencesStore(INonTransactionalDatabaseExecutor database) : IDocumentSavePreferencesStore
{
    /// <inheritdoc />
    public async Task<DocumentSavePreferences?> LoadAsync(int actorId, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(actorId);
        try
        {
            if (!await IsCurrentActorAsync(actorId, token).ConfigureAwait(false)) return null;
            var rows = await database.ExecuteNonAtomicAsync<SettingsRow>("Save.Preferences.Load", "sp_Настройки",
                null, token, CommandType.StoredProcedure).ConfigureAwait(false);
            if (rows.Count != 1 || rows[0].СохранениеДобавитьВРаботу is not { } add ||
                rows[0].СохранениеОткрытьСохранённый is not { } open || rows[0].СохранениеПослатьСообщение is not { } send)
                return null;
            return new(add, open, send);
        }
        catch (DatabaseFailureException) { throw new DocumentSaveOperationException(DocumentSaveIssue.DependencyFailed); }
    }

    /// <inheritdoc />
    public async Task<bool> SaveAsync(int actorId, DocumentSaveOptionChoices choices, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(actorId);
        ArgumentNullException.ThrowIfNull(choices); choices.Validate();
        try
        {
            if (!await IsCurrentActorAsync(actorId, token).ConfigureAwait(false)) return false;
            var parameters = new Dictionary<string, object>
            {
                ["SaveAddToWork"] = choices.AddToWork,
                ["SaveOpenSaved"] = choices.AddToWork && choices.OpenSaved
            };
            string sql = """
                UPDATE vwНастройки SET СохранениеДобавитьВРаботу = @SaveAddToWork,
                СохранениеОткрытьСохранённый = @SaveOpenSaved
                """;
            if (choices.CanChooseMessage)
            {
                sql += ",СохранениеПослатьСообщение=@SaveSendMessage";
                parameters.Add("SaveSendMessage", choices.SendMessage);
            }
            // Наблюдение подтверждения только чтением не расширяет цели записи исходного UPDATE.
            sql += """
                ;
                SELECT @@ROWCOUNT AS ChangedCount;
                """;
            var rows = await database.ExecuteNonAtomicAsync<Receipt>("Save.Preferences.Update", sql, parameters, token).ConfigureAwait(false);
            if (rows.Count != 1 || rows[0].ChangedCount < 0) throw new InvalidDataException("Invalid save preferences receipt.");
            return rows[0].ChangedCount == 1;
        }
        catch (DatabaseFailureException) { throw new DocumentSaveOperationException(DocumentSaveIssue.DependencyFailed); }
    }

    /// <summary>Проверяет зафиксированного оператора перед исходным вызовом в области SID; устойчивых прав записи не даёт.</summary>
    private async Task<bool> IsCurrentActorAsync(int actorId, CancellationToken token)
    {
        var rows = await database.QueryAsync<int>("Save.Preferences.Actor", """
            SELECT TOP (2) КодСотрудника
            FROM Инвентаризация.dbo.Сотрудники
            WHERE SID = SUSER_SID ();
            """, null, token).ConfigureAwait(false);
        return rows.Count == 1 && rows[0] == actorId;
    }

    /// <summary>Сопоставляются только исходные поля выбора сохранения из результата существующей процедуры.</summary>
    private sealed class SettingsRow
    {
        public bool? СохранениеДобавитьВРаботу { get; set; }
        public bool? СохранениеОткрытьСохранённый { get; set; }
        public bool? СохранениеПослатьСообщение { get; set; }
    }

    /// <summary>Число строк исходного обновления настроек, а не квитанция сохранения документа.</summary>
    private sealed record Receipt(int ChangedCount);
}
