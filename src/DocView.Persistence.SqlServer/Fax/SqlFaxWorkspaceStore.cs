using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Исходные чтения vwФаксы и записи входящих Description, Spam и Read только через DataAccess.</summary>
/// <remarks>Source: FaxDALC.GetFolderFaxes/MarkSpam and MainForm captured SetField commands. Preserves
/// original fax-image EXISTS association, NOLOCK list reads, DATEADD(hour,@Diff,transfer date) and single
/// autocommit column write to the existing view. No server audit/editor/default fields are assigned, no
/// new procedure, transaction, status mutation or schema query. Client hash is an invalidation marker, not
/// a DB rowversion/atomic compare-and-swap. Existing triggers/defaults and last-committed write semantics
/// remain server-owned. SID recheck and IFaxOperatorRights refuse unknown authority. SQL2008R2 paging
/// uses ROW_NUMBER; actual native/stand acceptance requires B's configured roots/rights and sequential stand.</remarks>
public sealed class SqlFaxWorkspaceStore(INonTransactionalDatabaseExecutor database, IFaxOperatorRights rights,
    int timeDifferenceHours = 0, ISearchEmployeeReader? employeeNames = null) : IFaxWorkspaceStore
{
    private readonly int difference = timeDifferenceHours is >= -14 and <= 14 ? timeDifferenceHours : throw new ArgumentOutOfRangeException(nameof(timeDifferenceHours));
    private const string Identity = """
        IF (
            SELECT COUNT (*)
            FROM Инвентаризация.dbo.Сотрудники
            WHERE SID = SUSER_SID ()) <> 1
        RETURN;
        IF NOT EXISTS (
            SELECT 1
            FROM Инвентаризация.dbo.Сотрудники
            WHERE SID = SUSER_SID ()
            AND КодСотрудника = @ActorId)
        RETURN;
        """;
    private const string Projection = """
        f.КодФакса AS Id,f.КодПапкиФаксов AS FolderId,f.Direction,f.Status,f.Прочитан AS [Read],f.Спам AS Spam,
        CONVERT(bit,CASE WHEN EXISTS(SELECT * FROM Факсы_ИзображенияДокументов i (nolock)
            WHERE i.КодФакса=f.КодФакса) THEN 1 ELSE 0 END) AS Saved,
        DATEADD(hour,@Diff,f.ВремяКонцаПередачи) AS TransferEnded,f.Описание AS Description,f.FileName,
        f.Отправитель AS Sender,f.Получатель AS Recipient,f.CSID,f.АдресОтправителя AS SenderAddress,
        f.АдресПолучателя AS RecipientAddress,CONVERT(nvarchar(128),f.ModemID) AS Modem,
        CONVERT(nvarchar(128),f.Baudrate) AS Speed,CONVERT(nvarchar(128),f.Duration) AS Duration,
        CONVERT(nvarchar(128),f.ItemsRecv) AS ReceivedPages,CONVERT(nvarchar(128),f.ItemsSent) AS SentPages,
        f.Редактор AS EditorId,DATEADD(hour,@Diff,f.Изменено) AS Edited,
        CASE WHEN @Russian=1 THEN e.Сообщение ELSE e.Message END AS StatusMessage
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
                FROM vwФаксы f (nolock) LEFT JOIN dbo.ErrorMessages e ON e.КодОшибки=f.Status WHERE f.КодПапкиФаксов=@FolderId AND f.Direction=@Direction
                    AND (@Unsaved=0 OR NOT EXISTS(SELECT * FROM Факсы_ИзображенияДокументов i (nolock) WHERE i.КодФакса=f.КодФакса)))
                SELECT * FROM Faxes WHERE RowNumber>@Offset AND RowNumber<=@End ORDER BY RowNumber;
                """, new { request.ActorId, request.FolderId, Direction = (int)request.Direction, Unsaved = request.UnsavedOnly, request.Offset, End = request.Offset + 101, Diff = difference,
                    Russian = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ru" }, token).ConfigureAwait(false);
            if (rows.Count > 101) throw new DeliveryRefusalException(DeliveryIssue.Capacity);
            var names = await ReadEditorNamesAsync(rows.Take(100), token).ConfigureAwait(false);
            var result = ImmutableArray.CreateBuilder<FaxSummary>();
            foreach (var row in rows.Take(100)) result.Add(await MapAsync(request.ActorId, row, token, names).ConfigureAwait(false));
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
                " FROM vwФаксы f LEFT JOIN dbo.ErrorMessages e ON e.КодОшибки=f.Status WHERE f.КодФакса=@Id;", new { ActorId = actorId, Id = faxId, Diff = difference,
                    Russian = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ru" }, token).ConfigureAwait(false);
            if (rows.Count == 0) return null;
            if (rows.Count != 1 || rows[0].Id != faxId) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
            return await MapAsync(actorId, rows[0], token, await ReadEditorNamesAsync(rows, token).ConfigureAwait(false)).ConfigureAwait(false);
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
                $$"""
                    UPDATE vwФаксы SET {{column}} = @Value
                    WHERE КодФакса = @Id;
                    SELECT @@ROWCOUNT;
                    """,
                new { mutation.ActorId, Id = mutation.FaxId, Value = value }, token).ConfigureAwait(false);
            return changed.Count == 1 && changed[0] == 1 ? new(mutation.IntentId, DeliveryState.Accepted, DeliveryIssue.None, "FAX-MUTATION-" + mutation.IntentId.ToString("N")) :
                changed.Count == 1 && changed[0] == 0 ? new(mutation.IntentId, DeliveryState.NotStarted, DeliveryIssue.SourceChanged) :
                new(mutation.IntentId, DeliveryState.Unknown, DeliveryIssue.Unconfirmed);
        }
        catch (DatabaseFailureException) { return new(mutation.IntentId, DeliveryState.Unknown, DeliveryIssue.Unconfirmed); }
        catch (OperationCanceledException) { return new(mutation.IntentId, DeliveryState.Unknown, DeliveryIssue.Unconfirmed); }
    }
    /// <inheritdoc />
    public async ValueTask<DeliveryReceipt> SetReadBatchAsync(FaxReadBatch batch, CancellationToken token)
    {
        if (!batch.IsValid()) return new(batch.IntentId, DeliveryState.NotStarted, DeliveryIssue.Invalid);
        foreach (var target in batch.Targets)
        {
            var row = await ReadAsync(batch.ActorId, target.Id, token).ConfigureAwait(false);
            if (row is null || row.FolderId != batch.FolderId || row.Direction != FaxDirection.Incoming || !row.Rights.Read || !row.Rights.EditIncoming)
                return new(batch.IntentId, DeliveryState.NotStarted, DeliveryIssue.Denied);
            if (row.Version != target.Version) return new(batch.IntentId, DeliveryState.NotStarted, DeliveryIssue.SourceChanged);
        }
        // Исходный DALC.SetField(ids) выполняет один UPDATE с автоматической фиксацией, а не несколько независимых записей.
        // Перечитывание версий служит допуску и сбросу, а не атомарному сравнению с заменой; триггеры и отметки времени редактора остаются у сервера.
        var parameters = new Dictionary<string, object?> { ["ActorId"] = batch.ActorId, ["Value"] = batch.Value };
        var names = batch.Targets.Select((target, index) => { string name = "Fax" + index; parameters.Add(name, target.Id); return "@" + name; }).ToArray();
        token.ThrowIfCancellationRequested();
        try
        {
            var changed = await database.ExecuteNonAtomicAsync<int>("Fax.ReadBatch", Identity +
                """
                    UPDATE vwФаксы SET Прочитан = @Value
                    WHERE КодФакса IN (
                    """ + string.Join(',', names) + "); SELECT @@ROWCOUNT;", parameters, token).ConfigureAwait(false);
            return changed.Count == 1 && changed[0] == batch.Targets.Length
                ? new(batch.IntentId, DeliveryState.Accepted, DeliveryIssue.None, "FAX-READ-" + batch.IntentId.ToString("N"))
                : new(batch.IntentId, DeliveryState.Unknown, DeliveryIssue.Unconfirmed);
        }
        catch (Exception failure) when (failure is DatabaseFailureException or OperationCanceledException)
        { return new(batch.IntentId, DeliveryState.Unknown, DeliveryIssue.Unconfirmed); }
    }
    private async Task<IReadOnlyDictionary<int, string>> ReadEditorNamesAsync(IEnumerable<Row> rows, CancellationToken token)
    {
        var ids = rows.Where(row => row.EditorId is > 0).Select(row => row.EditorId!.Value).Distinct().ToArray();
        if (employeeNames is null || ids.Length == 0) return new Dictionary<int, string>();
        var names = await employeeNames.ReadSearchEmployeeNamesAsync(ids, token).ConfigureAwait(false);
        if (names.Count > ids.Length || names.Any(name => !ids.Contains(name.Id)) || names.Select(name => name.Id).Distinct().Count() != names.Count)
            throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        return names.ToDictionary(name => name.Id, name => name.Caption);
    }
    private async ValueTask<FaxSummary> MapAsync(int actorId, Row row, CancellationToken token, IReadOnlyDictionary<int, string> names)
    {
        if (row.Id <= 0 || row.FolderId <= 0 || row.Direction is not (1 or 2) || row.TransferEnded is null || row.FileName is null)
            throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        var observed = await rights.ReadAsync(actorId, row.Id, (FaxDirection)row.Direction, token).ConfigureAwait(false);
        if (observed is null || !observed.Read) throw new DeliveryRefusalException(DeliveryIssue.Denied);
        var digest = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(row)); var version = new Guid(digest.AsSpan(0, 16));
        return new(row.Id, row.FolderId, (FaxDirection)row.Direction, row.Status, row.Read, row.Spam, row.Saved,
            new DateTimeOffset(DateTime.SpecifyKind(row.TransferEnded.Value, DateTimeKind.Unspecified), TimeSpan.FromHours(difference)),
            row.Description ?? "", row.FileName, row.Sender ?? "", row.Recipient ?? "", version, observed)
        { Facts = new(row.CSID ?? "", row.SenderAddress ?? "", row.RecipientAddress ?? "", row.Modem ?? "", row.Speed ?? "", row.Duration ?? "",
            row.ReceivedPages ?? "", row.SentPages ?? "", row.EditorId, row.Edited is { } edited ?
                new DateTimeOffset(DateTime.SpecifyKind(edited, DateTimeKind.Unspecified), TimeSpan.FromHours(difference)) : null, row.StatusMessage ?? "",
                row.EditorId is { } editor ? names.GetValueOrDefault(editor, "") : "") };
    }
    private sealed record Row(int Id, int FolderId, int Direction, short Status, bool Read, bool Spam, bool Saved,
        DateTime? TransferEnded, string? Description, string? FileName, string? Sender, string? Recipient,
        string? CSID = null, string? SenderAddress = null, string? RecipientAddress = null, string? Modem = null,
        string? Speed = null, string? Duration = null, string? ReceivedPages = null, string? SentPages = null, int? EditorId = null, DateTime? Edited = null, string? StatusMessage = null);
}
