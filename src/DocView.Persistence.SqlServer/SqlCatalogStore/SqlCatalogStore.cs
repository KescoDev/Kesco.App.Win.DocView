using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>SQL Server B09 adapter over original authorized views, settings and catalogs; SQL2008R2 compatible.</summary>
/// <remarks>DataAccess exclusively owns connections, errors and write transactions. Initial settings Load
/// preserves original sp_Настройки default/fallback/activity effects; later reloads only project current rows.
/// No DDL, client audit/default assignments or automatic retries. DIV-034's initial read-only recommendation
/// was superseded to restore the original server-visible pattern.</remarks>
public sealed partial class SqlCatalogStore(ITransactionalDatabaseExecutor database, IDatabaseExecutor? accountingDatabase = null) : ICatalogReader, ILookupReader, ICatalogSettingsStore, ICatalogShareStore
{
    // Protects ownership of one initial Load task; no provider/IO callbacks execute while held.
    private readonly object settingsLoadSync = new();
    private TaskCompletionSource<bool>? settingsLoad;

    /// <summary>Preserves UserSettings.Load once per store lifetime, while later reads correspond to ReloadSettings.</summary>
    /// <remarks>The first caller owns accepted cancellation; other callers may cancel only their wait.
    /// A failed/uncertain initial operation remains observed and is not implicitly repeated. Composition
    /// starts a new store for an explicit new session. Original procedure effects remain outside a new client transaction.</remarks>
    private async Task EnsureSettingsLoadedAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); TaskCompletionSource<bool> completion; bool owner;
        lock (settingsLoadSync)
        {
            owner = settingsLoad is null;
            completion = settingsLoad ??= new(TaskCreationOptions.RunContinuationsAsynchronously);
        }
        if (owner)
        {
            try
            {
                if (database is not INonTransactionalDatabaseExecutor commands)
                    throw new NotSupportedException("Initial settings require the original nontransactional procedure boundary.");
                _ = await commands.ExecuteNonAtomicAsync<object>("Catalog.Settings.Load", "sp_Настройки", null, token,
                    System.Data.CommandType.StoredProcedure).ConfigureAwait(false);
                completion.TrySetResult(true);
            }
            catch (Exception error) { completion.TrySetException(error); }
        }
        // Awaiting the owner's completed task also observes failed initialization; never detach a faulted producer.
        if (owner) await completion.Task.ConfigureAwait(false);
        else await completion.Task.WaitAsync(token).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task<CatalogSession?> ReadSessionAsync(CancellationToken token) => Translate(async () =>
    {
        await EnsureSettingsLoadedAsync(token).ConfigureAwait(false);
        var rows = await database.QueryAsync<SessionRow>("Catalog.Session", """
            SELECT TOP(2) employee.КодСотрудника AS EmployeeId,settings.КодЛица AS Organization,
              settings.ПорядокГруппировки AS Grouping,settings.ДокументыПодуровней AS Sublevels,
              CONVERT(int,settings.ФильтрДатыДокумента) AS DocumentFilter,CONVERT(int,settings.ФильтрДатыАрхивирования) AS ArchiveFilter,person.Кличка AS OrganizationCaption
            FROM Инвентаризация.dbo.Сотрудники employee LEFT JOIN dbo.Настройки settings ON settings.SID=employee.SID
              LEFT JOIN Справочники.dbo.vwЛица person ON person.КодЛица=settings.КодЛица WHERE employee.SID=SUSER_SID();
            """, null, token).ConfigureAwait(false);
        var row = rows.SingleOrDefault(); return row is null ? null : new CatalogSession(row.EmployeeId, row.Grouping is null ? null : new(row.Organization, CatalogPreferences.ParseGrouping(row.Grouping), row.Sublevels ?? false, row.DocumentFilter ?? 0, row.ArchiveFilter ?? 0)) { CurrentOrganizationCaption = row.OrganizationCaption };
    });
    /// <inheritdoc />
    public Task<int?> LocateChildAsync(CatalogPath parent, CatalogPath child, CatalogPreferences preferences, CancellationToken token) => Translate(async () =>
    {
        var parameters = CatalogSql.Parameters(parent, preferences); parameters["TargetPath"] = child.Value;
        var positions = await database.QueryAsync<long>("Catalog.Locate", CatalogSql.Children(parent, preferences, parameters, true), parameters, token).ConfigureAwait(false);
        return positions.Count == 0 ? (int?)null : checked((int)(positions.Single() / 100) * 100);
    });
    /// <inheritdoc />
    public Task<IReadOnlyList<CatalogPath>> ReadRouteAsync(CatalogPath path, CatalogPreferences preferences, CancellationToken token) => Translate(async () =>
    {
        var parameters = CatalogSql.Parameters(path, preferences);
        var ancestors = await database.QueryAsync<int>("Catalog.Route", CatalogSql.ReadGuard + """
            SELECT TOP(129) parent.КодТипаДокумента FROM dbo.ТипыДокументов child
              JOIN dbo.ТипыДокументов parent ON child.L>=parent.L AND child.R<=parent.R
              WHERE child.КодТипаДокумента=@Type ORDER BY parent.L;
            """, parameters, token).ConfigureAwait(false);
        if (path.TypeId is not null && ancestors.Count == 0) throw new CatalogPathUnavailableException();
        return CatalogRoute.Create(path, preferences, ancestors);
    });
    /// <inheritdoc />
    public Task<CatalogNodePage> ReadChildrenAsync(CatalogPath path, CatalogPreferences preferences, PageRequest page, CancellationToken token) => Translate(async () =>
    {
        var parameters = CatalogSql.Parameters(path, preferences, page);
        var rows = await database.QueryAsync<NodeRow>("Catalog.Children", CatalogSql.Children(path, preferences, parameters), parameters, token).ConfigureAwait(false);
        return new CatalogNodePage(rows.Take(page.Size).Select(x => new CatalogNode(CatalogPath.Parse(x.Path), x.Caption, (CatalogNodeKind)x.Kind, x.HasChildren)).ToArray(), rows.Count > page.Size);
    });
    /// <inheritdoc />
    public Task<CatalogDocumentPage> ReadDocumentsAsync(CatalogPath path, CatalogPreferences preferences, PageRequest page, CancellationToken token) => Translate(async () =>
    {
        if (!preferences.ShowsDocuments(path)) return new CatalogDocumentPage([], false);
        string sql = CatalogSql.ReadGuard + CatalogSql.Dates + CatalogSql.DocumentPrelude + $"""
            ;WITH Visible AS (SELECT {CatalogSql.DocumentColumns}
              FROM dbo.vwДокументы d LEFT JOIN dbo.ТипыДокументов type ON type.КодТипаДокумента=d.КодТипаДокумента WHERE {CatalogSql.DocumentFilter}),
            Ordered AS (SELECT *,ROW_NUMBER() OVER(ORDER BY {DocumentOrderSql.For(page.Sort, "DocumentId ASC")}) AS RowNumber FROM Visible)
            SELECT DocumentId,TypeId,TypeName,Title,Number,DocumentDate,Description,IsRead,MainImageId,AccountingMarks FROM Ordered
            WHERE RowNumber>@Offset AND RowNumber<=@EndRow ORDER BY RowNumber;
            """;
        var rows = await database.QueryAsync<CatalogDocument>("Catalog.Documents", sql, CatalogSql.Parameters(path, preferences, page), token).ConfigureAwait(false);
        return new CatalogDocumentPage(rows.Take(page.Size).ToArray(), rows.Count > page.Size);
    });
    /// <inheritdoc />
    public Task<DocumentDetails?> ReadDetailsAsync(int documentId, CatalogPath path, CatalogPreferences preferences, CancellationToken token) => Translate(async () =>
    {
        var parameters = CatalogSql.Parameters(path, preferences); parameters["Id"] = documentId;
        var rows = await database.QueryAsync<DocumentDetails>("Catalog.Details", CatalogSql.ReadGuard + CatalogSql.Dates + $"""
            SELECT d.КодДокумента AS DocumentId,COALESCE(NULLIF(d.НазваниеДокумента,N''),type.ТипДокумента,N'') AS Title,
            COALESCE(type.ТипДокумента,N'') AS TypeName,COALESCE(d.НомерДокумента,N'') AS Number,d.ДатаДокумента AS DocumentDate,
            COALESCE(d.Описание,N'') AS Description,d.Защищен AS Protection,d.КодИзображенияДокументаОсновного AS MainImageId,d.Сохранено AS SavedAt,d.Изменено AS ModifiedAt
            FROM dbo.vwДокументы d LEFT JOIN dbo.ТипыДокументов type ON type.КодТипаДокумента=d.КодТипаДокумента WHERE d.КодДокумента=@Id AND {CatalogSql.DocumentFilter};
            """, parameters, token).ConfigureAwait(false); return rows.SingleOrDefault();
    });
    /// <inheritdoc />
    public Task<CatalogResolution> ResolveAsync(int documentId, CatalogPath preferred, CatalogPreferences preferences, CancellationToken token) => Translate(async () =>
    {
        var parameters = CatalogSql.Parameters(CatalogPath.Root, preferences); parameters["Id"] = documentId; parameters["PreferredPerson"] = preferred.PersonId;
        var rows = await database.QueryAsync<ResolveRow>("Catalog.Resolve", CatalogSql.ReadGuard + CatalogSql.Dates + $"""
            SELECT d.КодТипаДокумента AS TypeId,COALESCE((SELECT TOP(1) person.КодЛица FROM dbo.vwЛицаДокументов person
              WHERE person.КодДокумента=d.КодДокумента AND (@Organization IS NULL OR person.КодЛица<>@Organization)
              ORDER BY CASE WHEN person.КодЛица=@PreferredPerson THEN 0 ELSE 1 END,person.КодЛица),0) AS PersonId
            FROM dbo.vwДокументы d WHERE d.КодДокумента=@Id AND {CatalogSql.BaseFilter};
            """, parameters, token).ConfigureAwait(false);
        var row = rows.SingleOrDefault(); if (row is null) return new CatalogResolution(null, "Документ недоступен или исключён текущей организацией/датами. Настройки не изменены.");
        var path = CatalogPath.Root; foreach (char axis in preferences.Order) path = path.With(axis == 'L' ? CatalogAxis.Person : CatalogAxis.Type, axis == 'L' ? row.PersonId : row.TypeId);
        var ancestors = path.TypeId is null ? [] : await database.QueryAsync<int>("Catalog.TypeRoute", """
            SELECT TOP(129) parent.КодТипаДокумента FROM dbo.ТипыДокументов child
              JOIN dbo.ТипыДокументов parent ON child.L>=parent.L AND child.R<=parent.R
              WHERE child.КодТипаДокумента=@TypeId ORDER BY parent.L;
            """, new { row.TypeId }, token).ConfigureAwait(false);
        return new CatalogResolution(path, null, CatalogRoute.Create(path, preferences, ancestors));
    });
    /// <inheritdoc />
    public Task<CatalogDocumentPage> ReadLinkedAsync(int documentId, CatalogLinkDirection direction, PageRequest page, CancellationToken token) => Translate(async () =>
    {
        var parameters = CatalogSql.Parameters(CatalogPath.Root, new(null, CatalogGrouping.None, true), page); parameters["Id"] = documentId;
        parameters["Direction"] = (int)direction;
        var rows = await database.QueryAsync<CatalogDocument>("Catalog.Linked", CatalogSql.DocumentPrelude + $"""
            ;WITH Visible AS (SELECT {CatalogSql.DocumentColumns}
              FROM dbo.vwДокументы d LEFT JOIN dbo.ТипыДокументов type ON type.КодТипаДокумента=d.КодТипаДокумента
              WHERE EXISTS(SELECT 1 FROM dbo.vwДокументы owner WHERE owner.КодДокумента=@Id)
                AND EXISTS(SELECT 1 FROM dbo.vwСвязиДокументов link WHERE
                  ((@Direction=0 OR @Direction=2) AND link.КодДокументаВытекающего=@Id AND link.КодДокументаОснования=d.КодДокумента)
                  OR ((@Direction=1 OR @Direction=2) AND link.КодДокументаОснования=@Id AND link.КодДокументаВытекающего=d.КодДокумента))),
            Ordered AS (SELECT *,ROW_NUMBER() OVER(ORDER BY {DocumentOrderSql.For(page.Sort, "DocumentId ASC")}) AS RowNumber FROM Visible)
            SELECT DocumentId,TypeId,TypeName,Title,Number,DocumentDate,Description,IsRead,MainImageId,AccountingMarks FROM Ordered
              WHERE RowNumber>@Offset AND RowNumber<=@EndRow ORDER BY RowNumber;
            """, parameters, token).ConfigureAwait(false); return new CatalogDocumentPage(rows.Take(page.Size).ToArray(), rows.Count > page.Size);
    });
    /// <summary>Translates centralized failures without exposing provider SQL or connection details.</summary>
    private static async Task<T> Translate<T>(Func<Task<T>> action)
    {
        try { return await action().ConfigureAwait(false); }
        catch (DatabaseFailureException error) { throw new CatalogAccessException(error.OperationId, error.CommitOutcomeUnknown); }
        catch (DatabaseNonQueryException error) { throw new CatalogAccessException(error.Failure.OperationId, error.Failure.CommitOutcomeUnknown); }
        catch (DatabaseNonQueryCanceledException error) when (error.DispatchAttempted) { throw new CatalogAccessException(error.OperationId, true); }
    }
    private sealed record SessionRow(int EmployeeId, int? Organization, string? Grouping, bool? Sublevels, int? DocumentFilter, int? ArchiveFilter, string? OrganizationCaption);
    private sealed record NodeRow(string Path, string Caption, int Kind, bool HasChildren);
    private sealed record ResolveRow(int TypeId, int PersonId);
}
