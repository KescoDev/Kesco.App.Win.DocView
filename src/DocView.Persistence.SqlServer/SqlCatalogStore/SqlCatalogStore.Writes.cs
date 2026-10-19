using System.Data;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Изменения каталога сохраняют исходное серверное владение; настройки используют защищённые обновления, общий доступ — исходный RPC.</summary>
public sealed partial class SqlCatalogStore
{
    /// <summary>Наблюдает пользователя и настройки перед исходными обновлениями представления с автоматической фиксацией; не удерживает право записи.</summary>
    private const string WritePrelude = """
        IF (
            SELECT COUNT (*)
            FROM Инвентаризация.dbo.Сотрудники
            WHERE SID = SUSER_SID ()) <> 1
        BEGIN
            SELECT 2 AS Outcome,
            0 AS ChangedCount;
            RETURN;
        END;
        DECLARE @SettingsCount int = (
            SELECT COUNT (*)
            FROM dbo.vwНастройки);
        """;
    /// <inheritdoc />
    public Task<CatalogWriteReceipt> SavePreferencesAsync(CatalogPreferences value, CatalogPreferences? expected, CancellationToken token) => Translate(async () =>
    {
        // Исходная процедура владеет созданием SID и значений по умолчанию. Первый явный выбор настройки сравнивает
        // инициализированную каноническую строку; обычная правка интерфейса уже предоставляет зафиксированную непустую основу.
        var session = await ReadSessionAsync(token).ConfigureAwait(false);
        if (session?.Preferences is null) return new CatalogWriteReceipt(CatalogWriteOutcome.ContextChanged, 0);
        expected ??= session.Preferences;
        var parameters = CatalogSql.Parameters(CatalogPath.Root, value); parameters["Expected"] = expected is not null;
        parameters["ExpectedOrganization"] = expected?.CurrentOrganizationId; parameters["ExpectedGrouping"] = expected?.Order;
        parameters["ExpectedSublevels"] = expected?.IncludeSublevels; parameters["ExpectedDocumentFilter"] = expected?.DocumentDateFilter; parameters["ExpectedArchiveFilter"] = expected?.ArchiveDateFilter;
        return await ExecuteSettingsWriteAsync("Catalog.Preferences", WritePrelude + """
            IF (@Expected = 0
                AND @SettingsCount <> 0)
            OR (@Expected = 1
                AND NOT EXISTS (
                    SELECT 1
                    FROM dbo.Настройки
                    WHERE SID = SUSER_SID ()
                    AND ISNULL (КодЛица, 0) = ISNULL (@ExpectedOrganization, 0)
                    AND ПорядокГруппировки = @ExpectedGrouping
                    AND ДокументыПодуровней = @ExpectedSublevels
                    AND ФильтрДатыДокумента = @ExpectedDocumentFilter
                    AND ФильтрДатыАрхивирования = @ExpectedArchiveFilter))
            BEGIN
                SELECT 1 AS Outcome,
                0 AS ChangedCount;
                RETURN;
            END;
            IF NOT EXISTS (
                SELECT 1
                FROM Справочники.dbo.vwЛицаХолдингаСотрудника
                WHERE ISNULL (КодЛица, 0) = ISNULL (@Organization, 0))
            BEGIN
                SELECT 3 AS Outcome,
                0 AS ChangedCount;
                RETURN;
            END;
            UPDATE dbo.vwНастройки SET КодЛица = @Organization,
            ПорядокГруппировки = @Grouping,
            ДокументыПодуровней = @Sublevels,
            ФильтрДатыДокумента = @DocumentFilter,
            ФильтрДатыАрхивирования = @ArchiveFilter
            WHERE ISNULL (КодЛица, 0) = ISNULL (@ExpectedOrganization, 0)
            AND ПорядокГруппировки = @ExpectedGrouping
            AND ДокументыПодуровней = @ExpectedSublevels
            AND ФильтрДатыДокумента = @ExpectedDocumentFilter
            AND ФильтрДатыАрхивирования = @ExpectedArchiveFilter;
            SELECT CASE WHEN @@ROWCOUNT = 1 THEN 0
            ELSE 1
            END AS Outcome,
            @@ROWCOUNT AS ChangedCount;
            """, parameters, token).ConfigureAwait(false);
    });

    /// <summary>Владеет одной исходной командой настроек; неопределённый ответ требует явной сверки, а не повтора.</summary>
    /// <remarks>Used by preferences and pins after advisory read checks. No client/ambient transaction is created.
    /// Cancellation before admission has no effect; cancellation or malformed response after admission cannot prove rollback.</remarks>
    private async Task<CatalogWriteReceipt> ExecuteSettingsWriteAsync(string operation, string sql, object values, CancellationToken token)
    {
        var commands = database as INonTransactionalDatabaseExecutor
            ?? throw new NotSupportedException("Original settings autocommit capability unavailable.");
        token.ThrowIfCancellationRequested();
        try
        {
            var rows = await commands.ExecuteNonAtomicAsync<CatalogWriteReceipt>(operation, sql, values, token).ConfigureAwait(false);
            return rows.Count == 1 ? rows[0] : throw new CatalogAccessException(Guid.NewGuid(), true);
        }
        catch (CatalogAccessException) { throw; }
        catch (DatabaseFailureException error) { throw new CatalogAccessException(error.OperationId, true); }
        catch (Exception) { throw new CatalogAccessException(Guid.NewGuid(), true); }
    }
    /// <inheritdoc />
    public Task<CatalogWriteReceipt> ShareAsync(CatalogShareRequest request, CancellationToken token) => Translate(async () =>
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.RecipientId <= 0 || request.Path.TypeId is null || !request.Preferences.Accepts(request.Path) ||
            request.Path.PersonId is null && request.Preferences.CurrentOrganizationId is null)
            throw new ArgumentException("Invalid captured catalog share request.", nameof(request));
        await EnsureSettingsLoadedAsync(token).ConfigureAwait(false);
        var parameters = CatalogSql.Parameters(request.Path, request.Preferences); parameters["Recipient"] = request.RecipientId;
        // Предварительная проверка только чтением выявляет известные конфликты; не гарантирует сравнение с заменой на всём вызове исходной процедуры.
        string sql = $$"""
            IF (
                SELECT COUNT (*)
                FROM Инвентаризация.dbo.Сотрудники
                WHERE SID = SUSER_SID ()) <> 1
            BEGIN
                SELECT 2 AS Outcome,
                0 AS ChangedCount;
                RETURN;
            END;
            IF NOT ({{CatalogSql.MatchesPreferences}})
            BEGIN
                SELECT 1 AS Outcome,
                0 AS ChangedCount;
                RETURN;
            END;
            IF NOT EXISTS (
                SELECT 1
                FROM Инвентаризация.dbo.Сотрудники
                WHERE КодСотрудника = @Recipient)
            BEGIN
                SELECT 4 AS Outcome,
                0 AS ChangedCount;
                RETURN;
            END;
            IF NOT EXISTS (
                SELECT 1
                FROM dbo.ТипыДокументов
                WHERE КодТипаДокумента = @Type)
            OR (@Person > 0
                AND NOT EXISTS (
                    SELECT 1
                    FROM Справочники.dbo.vwЛица
                    WHERE КодЛица = @Person))
            BEGIN
                SELECT 5 AS Outcome,
                0 AS ChangedCount;
                RETURN;
            END;
            SELECT 0 AS Outcome,
            0 AS ChangedCount;
            """;
        var rows = await database.QueryAsync<CatalogWriteReceipt>("Catalog.Share.Preflight", sql, parameters, token).ConfigureAwait(false);
        var check = rows.Single(); if (check.Outcome != CatalogWriteOutcome.Completed) return check;
        if (database is not INonQueryDatabaseExecutor commands)
            throw new NotSupportedException("Catalog share requires the original nonquery procedure boundary.");
        var result = await commands.ExecuteProcedureAsync("Catalog.Share", "sp_ПередатьАрхивнуюПапку",
            [new("@Path",SqlDbType.VarChar,request.Path.Value),new("@КодСотрудника",SqlDbType.Int,request.RecipientId),
             new("@ReturnValue",SqlDbType.Int,null,ParameterDirection.ReturnValue)], token).ConfigureAwait(false);
        // RETURN исходной процедуры — число разрешений; результат числа затронутых строк NOCOUNT намеренно игнорируется.
        var counts = result.Outputs.Where(value => value.Name == "@ReturnValue").ToArray();
        if (counts.Length != 1 || counts[0].Value is not int count || count < 0)
            throw new DocView.Application.CatalogAccessException(result.OperationId, true);
        return new CatalogWriteReceipt(CatalogWriteOutcome.Completed, count);
    });
}
