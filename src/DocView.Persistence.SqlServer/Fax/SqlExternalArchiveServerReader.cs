using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Исходный поиск локального сервера выполняется один раз для собственного каталога, включая ошибки и отмену.</summary>
/// <remarks>Preserves the source's five positional columns. Never substitutes archive table reads for original replication effects.</remarks>
public sealed class SqlExternalArchiveServerReader(IDatabaseExecutor database, IOriginalArchiveDiscoveryExecutor discovery) : IExternalArchiveServerReader
{
    private readonly object gate = new();
    private Task<IReadOnlyList<ExternalArchiveServer>>? read;
    private int owner;
    /// <inheritdoc />
    public Task<IReadOnlyList<ExternalArchiveServer>> ReadAsync(int actor, CancellationToken token)
    {
        if (actor <= 0) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        token.ThrowIfCancellationRequested();
        lock (gate)
        {
            if (read is not null && owner != actor) throw new DeliveryRefusalException(DeliveryIssue.Denied);
            if (read is null) { owner = actor; return read = ReadCoreAsync(actor, token); }
            // Инициирующий владелец ожидает согласованной отмены SQL и освобождения ресурсов, а не отсоединённого WaitAsync.
            return read.IsCompleted ? read : read.WaitAsync(token);
        }
    }
    private async Task<IReadOnlyList<ExternalArchiveServer>> ReadCoreAsync(int actor, CancellationToken token)
    {
        var identities = await database.QueryAsync<int>("External.ServerActor", """
            SELECT TOP (2) КодСотрудника
            FROM Инвентаризация.dbo.Сотрудники
            WHERE SID = SUSER_SID ();
            """, null, token).ConfigureAwait(false);
        if (identities.Count != 1 || identities[0] != actor) throw new DeliveryRefusalException(DeliveryIssue.Denied);
        var rows = await discovery.DiscoverLocalArchivesAsync<object>(32, token).ConfigureAwait(false);
        var result = new List<ExternalArchiveServer>();
        foreach (var row in rows)
        {
            if (row is not IDictionary<string, object> fields || fields.Count != 5) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
            // DapperRow сохраняет порядок полей чтения, соответствующий пяти позициям IDataRecord прежнего приложения.
            var values = fields.Values.ToArray();
            if (values[0] is not int id || id <= 0 || values.Skip(1).Any(value => value is not string))
                throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
            result.Add(new(id, (string)values[1], (string)values[2], (string)values[3], (string)values[4]));
        }
        if (result.Count > 32 || result.Select(server => server.Id).Distinct().Count() != result.Count) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        return result.AsReadOnly();
    }
}
