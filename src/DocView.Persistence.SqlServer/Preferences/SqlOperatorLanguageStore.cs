using System.Data;
using DocView.Application;
using DocView.DataAccess;

namespace DocView.Persistence.SqlServer;

/// <summary>Исходные каталог, чтение и обновление LanguageDALC исключительно в области Windows SID соединения.</summary>
/// <remarks>SQL2008R2-compatible; no language default, audit field, client transaction or retry is introduced.
/// SQL captions remain owned by their existing providers. Connections and dispatch uncertainty belong to DataAccess.</remarks>
public sealed class SqlOperatorLanguageStore(ITextNonQueryDatabaseExecutor database, ITextNonQueryDatabaseExecutor? documentPreferences = null) : IOperatorLanguageStore, IOperatorMessagePreferences, IOperatorFaxPreferences, IOperatorWorkflowPreferences
{
    /// <inheritdoc />
    public IWorkflowPreferenceStore WorkflowPreferences { get; } = new SqlWorkflowPreferenceStore(documentPreferences ?? database);
    /// <inheritdoc />
    public IFaxPreferenceStore FaxPreferences { get; } = new SqlFaxPreferenceStore(documentPreferences ?? database);
    /// <inheritdoc />
    public IMessagePreferenceStore MessagePreferences { get; } = new SqlMessagePreferenceStore(documentPreferences ?? database);
    /// <inheritdoc />
    public Task<IReadOnlyList<OperatorLanguageOption>> ReadOptionsAsync(CancellationToken token) =>
        database.QueryAsync<OperatorLanguageOption>("OperatorLanguage.Catalog",
            """
                SELECT Язык AS Code,
                Описание AS Caption
                FROM Инвентаризация.dbo.Языки
                ORDER BY Описание
                """, null, token);

    /// <inheritdoc />
    public async Task<string?> ReadAsync(CancellationToken token) =>
        (await database.QueryAsync<string?>("OperatorLanguage.Read",
            """
                SELECT Язык
                FROM Инвентаризация.dbo.Сотрудники (NOLOCK)
                WHERE SID = SUSER_SID ()
                """, null, token)
            .ConfigureAwait(false)).SingleOrDefault();

    /// <inheritdoc />
    public async Task<bool> SaveAsync(string code, CancellationToken token)
    {
        if (!OperatorLanguage.IsSupported(code)) throw new ArgumentOutOfRangeException(nameof(code));
        var result = await database.ExecuteTextAsync("OperatorLanguage.Change",
            """
                UPDATE Инвентаризация.dbo.Сотрудники SET Язык = @Lang
                WHERE SID = SUSER_SID ()
                """,
            [new("@Lang", SqlDbType.Char, code)], token).ConfigureAwait(false);
        if (result.AffectedRows < 0) throw new InvalidOperationException("Language update cardinality unconfirmed.");
        return result.AffectedRows > 0;
    }
}
