using System.Data;
using System.Collections.Immutable;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Точный вызов хранимой процедуры FaxDALC.SendFax; отключён до разрешения настроенной телефонии и тестового назначения.</summary>
/// <remarks>Legacy returns only a status integer, not a fax job ID or original-intent correlation. A zero return cannot
/// satisfy DeliveryReceipt's required external identity: this adapter honestly leaves Unknown. No status/cancel SQL
/// or correlation column is invented. Extend with a source-backed server receipt contract before native UI activation.</remarks>
public sealed class SqlLegacyFaxSender(INonQueryDatabaseExecutor database, int actorId, bool enabled = false) : IFaxSender
{
    /// <inheritdoc />
    public async ValueTask<DeliveryReceipt> SubmitAsync(IPreparedFax preparation, CancellationToken token)
    {
        var request = preparation.Request;
        if (!enabled || preparation is not IPreparedLegacyFax source)
            return new(request.IntentId, DeliveryState.NotStarted, DeliveryIssue.Unavailable);
        if (!request.IsValid() || request.ActorId != actorId || source.ImageArchiveId <= 0 || source.DocumentImageId < 0 ||
            source.ServerFileName is not { Length: > 0 and <= 1024 } || source.ServerFileName.Any(char.IsControl))
            return new(request.IntentId, DeliveryState.NotStarted, DeliveryIssue.Invalid);
        var parameters = ImmutableArray.CreateBuilder<DatabaseProcedureParameter>();
        parameters.Add(new("@КодАрхиваИзображений", SqlDbType.Int, source.ImageArchiveId));
        parameters.Add(new("@RecipientName", SqlDbType.NVarChar, request.Recipient));
        parameters.Add(new("@FAXnumber", SqlDbType.VarChar, request.Number));
        parameters.Add(new("@Subject", SqlDbType.NVarChar, request.Subject));
        parameters.Add(new("@FileName", SqlDbType.VarChar, source.ServerFileName));
        if (source.DocumentImageId > 0) parameters.Add(new("@Code", SqlDbType.Int, source.DocumentImageId));
        parameters.Add(new("@Status", SqlDbType.Int, null, ParameterDirection.ReturnValue));
        token.ThrowIfCancellationRequested();
        try
        {
            _ = await database.ExecuteProcedureAsync("Fax.Native.Submit", "master.dbo.sp_SendFax", parameters.ToImmutable(), token).ConfigureAwait(false);
            // Ни успешное наблюдение состояния, ни ошибка не доказывают наличие связанного текущего факсового задания.
        }
        catch (Exception error) when (error is not OutOfMemoryException) { }
        return new(request.IntentId, DeliveryState.Unknown, DeliveryIssue.Unconfirmed);
    }

    /// <summary>Прежний запрос исходного намерения не установлен; позднейший похожий файл и номер не подтверждают успех.</summary>
    public ValueTask<DeliveryReceipt> ReconcileAsync(Guid id, int actor, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return ValueTask.FromResult(actor == actorId && id != Guid.Empty
            ? new DeliveryReceipt(id, DeliveryState.Unknown, DeliveryIssue.Unconfirmed)
            : new DeliveryReceipt(id, DeliveryState.NotStarted, DeliveryIssue.Denied));
    }

    /// <summary>В FaxDALC.SendFax нет установленной процедуры отмены; false не означает отсутствие последствий звонка.</summary>
    public ValueTask<bool> CancelAsync(string remoteId, CancellationToken token)
    { token.ThrowIfCancellationRequested(); return ValueTask.FromResult(false); }
}
