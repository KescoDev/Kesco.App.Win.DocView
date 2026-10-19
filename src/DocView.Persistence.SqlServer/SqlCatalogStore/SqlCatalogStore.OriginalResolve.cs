using System.Collections.Immutable;
using System.Data;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

public sealed partial class SqlCatalogStore : ICatalogOriginalPathResolver
{
    /// <inheritdoc />
    public Task<CatalogResolution> ResolveOriginalAsync(int documentId, CatalogResolutionHint hint, CatalogPreferences preferences, CancellationToken token) => Translate(async () =>
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(documentId);
        var result = await OriginalFullPathAsync(documentId, hint, preferences, token).ConfigureAwait(false);
        var session = result.Session.Preferences == preferences ? null : result.Session;
        if (result.Valid != 1 || result.Route.Count == 0)
            return new CatalogResolution(null, "Исходная процедура не подтвердила путь документа. Обновите каталог.") { ReconciledSession = session };
        return new CatalogResolution(result.Route[^1], null, result.Route) { ReconciledSession = session };
    });

    /// <summary>Выполняет исходный RPC пути и независимо наблюдает исходные настройки с центральным сроком SQL после нормального завершения.</summary>
    /// <remarks>Kod0 is source saved-path restoration, not an invented document identity. Original matching,
    /// unordered person choice and date reset remain server-owned. No client transaction/settings write/retry.
    /// Caller owns the task; receipt token survives late caller cancellation. A failed receipt cannot undo the RPC.</remarks>
    private async Task<OriginalPathReceipt> OriginalFullPathAsync(int documentId, CatalogResolutionHint hint,
        CatalogPreferences preferences, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(hint);
        if (documentId < 0) throw new ArgumentException("Invalid original resolution context.");
        if (database is not INonQueryDatabaseExecutor commands) throw new NotSupportedException("Original full-path capability unavailable.");
        int actor = await CheckOriginalReadContextAsync(hint.CatalogPath ?? CatalogPath.Root, preferences, token).ConfigureAwait(false);
        var response = await commands.ExecuteProcedureAsync("Catalog.Resolve", "sp_DocFullPath", ImmutableArray.Create(
            new DatabaseProcedureParameter("@Path", SqlDbType.VarChar, hint.Value),
            new DatabaseProcedureParameter("@Kod", SqlDbType.Int, documentId),
            new DatabaseProcedureParameter("@FullPath", SqlDbType.VarChar, null, ParameterDirection.InputOutput, size: 2000),
            new DatabaseProcedureParameter("@ValidKod", SqlDbType.TinyInt, null, ParameterDirection.InputOutput)), token).ConfigureAwait(false);
        try
        {
            if (response.Outputs.IsDefault || response.Outputs.Length != 2 || response.Outputs.Select(x => x.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != 2)
                throw new InvalidDataException("Invalid original path observations.");
            var full = response.Outputs.Single(x => x.Name == "@FullPath").Value;
            var valid = response.Outputs.Single(x => x.Name == "@ValidKod").Value;
            if (full is not string text || valid is not byte flag || flag > 1) throw new InvalidDataException("Invalid original path output types.");
            var route = DecodeOriginalRoute(text, preferences);
            // Независимое подтверждение SQL использует срок исполнителя и сохраняется при поздней отмене вызывающего.
            var session = await ReadCurrentSessionAsync(CancellationToken.None).ConfigureAwait(false);
            if (session?.EmployeeId != actor || session.Preferences is not { } current) throw new InvalidDataException("Original path session unavailable.");
            var reset = new CatalogPreferences(preferences.CurrentOrganizationId, preferences.Grouping, preferences.IncludeSublevels, 0, preferences.ArchiveDateFilter);
            if (current != preferences && !(hint.CatalogPath is null && documentId > 0 && preferences.DocumentDateFilter > 0 && current == reset))
                throw new InvalidDataException("Original path context changed.");
            return new(flag, route, session);
        }
        catch (DatabaseFailureException error) { throw new CatalogAccessException(error.OperationId, true); }
        catch (Exception) { throw new CatalogAccessException(response.OperationId, true); }
    }

    /// <summary>Декодирует исходный ограниченный маршрут раскрытия через пробелы без повторного вычисления иерархии и выбора другого лица.</summary>
    private static IReadOnlyList<CatalogPath> DecodeOriginalRoute(string text, CatalogPreferences preferences)
    {
        if (text.Length > 2000 || text.Any(char.IsControl)) throw new InvalidDataException("Invalid original full path.");
        if (text.Length == 0) return Array.Empty<CatalogPath>();
        var steps = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (steps.Length is < 1 or > 131) throw new InvalidDataException("Invalid original route capacity.");
        var route = steps.Select(CatalogPath.Parse).ToArray();
        if (route[0] != CatalogPath.Root || route.Distinct().Count() != route.Length || route.Any(x => !preferences.Accepts(x)))
            throw new InvalidDataException("Invalid original route.");
        return Array.AsReadOnly(route);
    }

    /// <summary>Закрытый исходный результат и фактическая квитанция настроек только для чтения; не диагностические данные.</summary>
    private sealed record OriginalPathReceipt(byte Valid, IReadOnlyList<CatalogPath> Route, CatalogSession Session);
}
