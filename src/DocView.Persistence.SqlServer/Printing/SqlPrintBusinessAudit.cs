using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Предметный аудит LogPrintDALC.Log(image) по исходным правилам без клиентского присваивания сотрудника и времени.</summary>
/// <remarks>Native B14 Print preparation owns current rights/source/mark and invokes this original single-image
/// contract. Autocommit INSERT is not a submission receipt or a transport retry. The historical malformed
/// multi-image overload is not silently replaced here. All connections/errors/deadlines belong to DataAccess.</remarks>
public sealed class SqlPrintBusinessAudit(INonTransactionalDatabaseExecutor database) : IPrintBusinessAudit
{
    /// <inheritdoc />
    public async ValueTask<int> CreateAsync(int imageId, string computerName, string printer, string reason, CancellationToken token)
    {
        if (imageId <= 0 || computerName is not { Length: > 0 and <= 512 } || printer is not { Length: > 0 and <= 512 } || reason is not { Length: <= 4000 })
            throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        try
        {
            var rows = await database.ExecuteNonAtomicAsync<int>("Print.Audit.Create", """
                INSERT logPrint (КодИзображенияДокумента, СетевоеИмяКомпьютера, Принтер, ПричинаПечати) VALUES (@ImageId, @Computer,
                    @Printer, @Reason);
                SELECT CONVERT (int, SCOPE_IDENTITY ());
                """, new { ImageId = imageId, Computer = computerName, Printer = printer, Reason = reason }, token).ConfigureAwait(false);
            return rows.Count == 1 && rows[0] > 0 ? rows[0] : throw new DeliveryRefusalException(DeliveryIssue.AuditFailed);
        }
        catch (DatabaseFailureException) { throw new DeliveryRefusalException(DeliveryIssue.AuditFailed); }
    }
}
