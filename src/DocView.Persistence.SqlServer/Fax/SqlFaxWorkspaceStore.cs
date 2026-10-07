using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Original vwФаксы reads and incoming Description/Spam/Read writes through DataAccess only.</summary>
/// <remarks>Source: FaxDALC.GetFolderFaxes/MarkSpam and MainForm captured SetField commands. Preserves
/// original fax-image EXISTS association, NOLOCK list reads, DATEADD(hour,@Diff,transfer date) and single
/// autocommit column write to the existing view. No server audit/editor/default fields are assigned, no
/// new procedure, transaction, status mutation or schema query. Client hash is an invalidation marker, not
/// a DB rowversion/atomic compare-and-swap. Existing triggers/defaults and last-committed write semantics
/// remain server-owned. SID recheck and IFaxOperatorRights refuse unknown authority. SQL2008R2 paging
/// uses ROW_NUMBER; actual native/stand acceptance requires B's configured roots/rights and sequential stand.</remarks>
public sealed class SqlFaxWorkspaceStore(INonTransactionalDatabaseExecutor database, IFaxOperatorRights rights,
    int timeDifferenceHours = 0) : IFaxWorkspaceStore
{
    private readonly int difference = timeDifferenceHours is >= -14 and <= 14 ? timeDifferenceHours : throw new ArgumentOutOfRangeException(nameof(timeDifferenceHours));
    private const string Identity = """
        IF (SELECT COUNT(*) FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID())<>1 RETURN;
        IF NOT EXISTS(SELECT 1 FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID() AND КодСотрудника=@ActorId) RETURN;
        """;
    private const string Projection = """
        f.КодФакса AS Id,f.КодПапкиФаксов AS FolderId,f.Direction,f.Status,f.Прочитан AS [Read],f.Спам AS Spam,
        CONVERT(bit,CASE WHEN EXISTS(SELECT * FROM Факсы_ИзображенияДокументов i (nolock)
            WHERE i.КодФакса=f.КодФакса) THEN 1 ELSE 0 END) AS Saved,
        DATEADD(hour,@Diff,f.ВремяКонцаПередачи) AS TransferEnded,f.Описание AS Description,f.FileName,
        f.Отправитель AS Sender,f.Получатель AS Recipient
        """;
    /// <inheritdoc />
    public async ValueTask<FaxPage> ListAsync(FaxPageRequest request, CancellationToken token)
    {
        if (!request.IsValid()) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        try
        {
            var rows = await database.QueryAsync<Row>("Fax.List", Identity + """
                ;WITH Faxes AS(SELECT
                """ + Projection + """
                ,ROW_NUMBER() OVER(ORDER BY f.ВремяКонцаПередачи DESC,f.КодФакса DESC) AS RowNumber
                FROM vwФаксы f (nolock) WHERE f.КодПапкиФаксов=@FolderId AND f.Direction=@Direction
                    AND (@Unsaved=0 OR NOT EXISTS(SELECT * FROM Факсы_ИзображенияДокументов i (nolock) WHERE i.КодФакса=f.КодФакса)))
                SELECT * FROM Faxes WHERE RowNumber>@Offset AND RowNumber<=@End ORDER BY RowNumber;
                """, new { request.ActorId, request.FolderId, Direction = (int)request.Direction, Unsaved = request.UnsavedOnly, request.Offset, End = request.Offset + 101, Diff = difference }, token).ConfigureAwait(false);
            if (rows.Count > 101) throw new DeliveryRefusalException(DeliveryIssue.Capacity);
            var result = ImmutableArray.CreateBuilder<FaxSummary>();
            foreach (var row in rows.Take(100)) result.Add(await MapAsync(request.ActorId, row, token).ConfigureAwait(false));
            return new(result.ToImmutable(), rows.Count > 100);
        }
        catch (DatabaseFailureException) { throw new DeliveryRefusalException(DeliveryIssue.Unavailable); }
    }
    /// <inheritdoc />
    public async ValueTask<FaxSummary?> ReadAsync(int actorId, int faxId, CancellationToken token)
    {
        if (actorId <= 0 || faxId <= 0) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        try
        {
            var rows = await database.QueryAsync<Row>("Fax.Read", Identity + "SELECT TOP(2) " + Projection +
                " FROM vwФаксы f WHERE f.КодФакса=@Id;", new { ActorId = actorId, Id = faxId, Diff = difference }, token).ConfigureAwait(false);
            if (rows.Count == 0) return null;
            if (rows.Count != 1 || rows[0].Id != faxId) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
            return await MapAsync(actorId, rows[0], token).ConfigureAwait(false);
        }
        catch (DatabaseFailureException) { throw new DeliveryRefusalException(DeliveryIssue.Unavailable); }
    }
    /// <inheritdoc />
    public async ValueTask<DeliveryReceipt> MutateAsync(FaxMutation mutation, CancellationToken token)
    {
        if (mutation.IntentId == Guid.Empty || mutation.ActorId <= 0 || mutation.FaxId <= 0 || mutation.Version == Guid.Empty ||
            !Enum.IsDefined(mutation.Kind) || mutation.Description is not { Length: <= 4000 })
            return new(mutation.IntentId, DeliveryState.NotStarted, DeliveryIssue.Invalid);
        var row = await ReadAsync(mutation.ActorId, mutation.FaxId, token).ConfigureAwait(false);
        if (row is null || row.Direction != FaxDirection.Incoming || !row.Rights.Read || !row.Rights.EditIncoming)
            return new(mutation.IntentId, DeliveryState.NotStarted, DeliveryIssue.Denied);
        if (row.Version != mutation.Version) return new(mutation.IntentId, DeliveryState.NotStarted, DeliveryIssue.SourceChanged);
        string column = mutation.Kind switch { FaxMutationKind.Description => "Описание", FaxMutationKind.Spam => "Спам", _ => "Прочитан" };
        object value = mutation.Kind == FaxMutationKind.Description ? mutation.Description : mutation.Value;
        token.ThrowIfCancellationRequested();
        try
        {
            var changed = await database.ExecuteNonAtomicAsync<int>("Fax.Mutate", Identity +
                $"UPDATE vwФаксы SET {column}=@Value WHERE КодФакса=@Id; SELECT @@ROWCOUNT;",
                new { mutation.ActorId, Id = mutation.FaxId, Value = value }, token).ConfigureAwait(false);
            return changed.Count == 1 && changed[0] == 1 ? new(mutation.IntentId, DeliveryState.Accepted, DeliveryIssue.None, "FAX-MUTATION-" + mutation.IntentId.ToString("N")) :
                changed.Count == 1 && changed[0] == 0 ? new(mutation.IntentId, DeliveryState.NotStarted, DeliveryIssue.SourceChanged) :
                new(mutation.IntentId, DeliveryState.Unknown, DeliveryIssue.Unconfirmed);
        }
        catch (DatabaseFailureException) { return new(mutation.IntentId, DeliveryState.Unknown, DeliveryIssue.Unconfirmed); }
        catch (OperationCanceledException) { return new(mutation.IntentId, DeliveryState.Unknown, DeliveryIssue.Unconfirmed); }
    }
    private async ValueTask<FaxSummary> MapAsync(int actorId, Row row, CancellationToken token)
    {
        if (row.Id <= 0 || row.FolderId <= 0 || row.Direction is not (1 or 2) || row.TransferEnded is null || row.FileName is null)
            throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        var observed = await rights.ReadAsync(actorId, row.Id, (FaxDirection)row.Direction, token).ConfigureAwait(false);
        if (observed is null || !observed.Read) throw new DeliveryRefusalException(DeliveryIssue.Denied);
        var digest = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(row)); var version = new Guid(digest.AsSpan(0, 16));
        return new(row.Id, row.FolderId, (FaxDirection)row.Direction, row.Status, row.Read, row.Spam, row.Saved,
            new DateTimeOffset(DateTime.SpecifyKind(row.TransferEnded.Value, DateTimeKind.Unspecified), TimeSpan.FromHours(difference)),
            row.Description ?? "", row.FileName, row.Sender ?? "", row.Recipient ?? "", version, observed);
    }
    private sealed record Row(int Id, int FolderId, int Direction, short Status, bool Read, bool Spam, bool Saved,
        DateTime? TransferEnded, string? Description, string? FileName, string? Sender, string? Recipient);
}
