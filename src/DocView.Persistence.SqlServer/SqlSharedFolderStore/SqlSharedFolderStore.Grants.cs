using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

public sealed partial class SqlSharedFolderStore
{
    /// <inheritdoc />
    public Task<IReadOnlyList<SharedFolderGrant>?> ReadGrantsAsync(WorkFolderKey folder, CancellationToken token) => TranslateAsync(async () =>
    {
        var rows = await grantDatabase.QueryAsync<GrantRow>("Shared.Grants", OwnerGuard + GrantProjection,
            new { OwnerId = folder.EmployeeId, folder.FolderId }, token).ConfigureAwait(false);
        if (rows.Count == 0) return null;
        var grants = rows.Where(row => row.Id is not null).Select(row => Grant(row, folder)).ToArray();
        ValidateGrants(grants); return (IReadOnlyList<SharedFolderGrant>)grants;
    });

    /// <inheritdoc />
    public Task<SharedGrantReceipt> EditGrantsAsync(WorkFolderKey folder, IReadOnlyList<SharedGrantEdit> edits, CancellationToken token) =>
        TranslateAsync(() => EditOriginalAsync(folder, edits.ToArray(), token));

    /// <summary>Предварительно проверяет зафиксированный набор, затем сохраняет исходные записи с автоматической фиксацией в порядке ввода и независимые квитанции.</summary>
    /// <remarks>Individual preflight is not atomic with a later write. Same-value rights updates still execute the
    /// original trigger/audit. Partial failures retain the independently verified prefix and never resend a command.</remarks>
    private async Task<SharedGrantReceipt> EditOriginalAsync(WorkFolderKey folder, SharedGrantEdit[] edits, CancellationToken token)
    {
        if (folder.FolderId is null || edits.Length is < 1 or > 100 || edits.Select(edit => edit.RecipientId).Distinct().Count() != edits.Length ||
            edits.Any(edit => edit.RecipientId <= 0 || edit.Access is { } access && !Enum.IsDefined(access) ||
                edit.Original is null && edit.Access is null || edit.Original is { } original &&
                (original.Id <= 0 || original.Folder != folder || original.RecipientId != edit.RecipientId)))
            throw new ArgumentException("Invalid captured original grant series.");
        var current = await ReadGrantsAsync(folder, token).ConfigureAwait(false);
        if (current is null) return new(SharedGrantOutcome.Unavailable, []);
        foreach (var edit in edits)
        {
            var outcome = Check(edit, current.SingleOrDefault(grant => grant.RecipientId == edit.RecipientId));
            if (outcome != SharedGrantOutcome.Completed) return new(outcome, current);
        }
        if (current.Count + edits.Count(edit => edit.Original is null) > 10000)
            throw new SharedFolderException(Guid.NewGuid().ToString("N"));
        var recipients = new Dictionary<string, object?>(); var names = new string[edits.Length];
        for (int index = 0; index < edits.Length; index++)
        { names[index] = "@Recipient" + index; recipients[names[index][1..]] = edits[index].RecipientId; }
        var known = await grantDatabase.QueryAsync<int>("Shared.GrantRecipients", $$"""
            SELECT КодСотрудника
            FROM Инвентаризация.dbo.Сотрудники
            WHERE КодСотрудника IN ({{string.Join(',', names)}})
            """,
            recipients, token).ConfigureAwait(false);
        if (known.Count != edits.Length || !known.ToHashSet().SetEquals(edits.Select(edit => edit.RecipientId)))
            return new(SharedGrantOutcome.Unavailable, current);
        int confirmed = 0; bool dispatched = false;
        try
        {
            foreach (var edit in edits)
            {
                token.ThrowIfCancellationRequested();
                var latest = await ReadIndividualAsync(folder, edit.RecipientId, "Shared.GrantCurrent", token).ConfigureAwait(false);
                var outcome = Check(edit, latest);
                if (outcome != SharedGrantOutcome.Completed)
                {
                    if (!dispatched) return new(outcome, current);
                    throw new SharedFolderException(Guid.NewGuid().ToString("N"), true, confirmed);
                }
                var values = new Dictionary<string, object?>(); string sql; string operation;
                int actualId = edit.Original?.Id ?? 0;
                if (edit.Original is null)
                {
                    operation = "Shared.GrantAdd"; values["FolderID"] = folder.FolderId.Value;
                    values["ClientID"] = edit.RecipientId; values["Rights"] = (byte)edit.Access!.Value;
                    sql = """
                        INSERT INTO ПапкиДокументовОбщийДоступ (КодПапкиДокументов, КодСотрудника, Права) VALUES (@FolderID, @ClientID,
                            @Rights);
                        SELECT SCOPE_IDENTITY () AS Id;
                        """;
                }
                else if (edit.Access is { } access)
                {
                    operation = "Shared.GrantRights"; values["ID"] = edit.Original.Id; values["Rights"] = (byte)access;
                    sql = """
                        UPDATE ПапкиДокументовОбщийДоступ SET Права = @Rights
                        WHERE КодПапкиДокументовОбщегоДоступа = @ID;
                        SELECT 1 AS Responded;
                        """;
                }
                else
                {
                    operation = "Shared.GrantRemove"; values["ID"] = edit.Original.Id;
                    sql = """
                        DELETE ПапкиДокументовОбщийДоступ
                        WHERE КодПапкиДокументовОбщегоДоступа = @ID;
                        SELECT 1 AS Responded;
                        """;
                }
                token.ThrowIfCancellationRequested(); dispatched = true;
                var rows = await grantDatabase.ExecuteNonAtomicAsync<GrantResponse>(operation, sql, values, token).ConfigureAwait(false);
                if (rows.Count != 1) throw new InvalidDataException("Missing original grant response.");
                if (edit.Original is null)
                {
                    decimal id = rows[0].Id ?? 0;
                    if (id <= 0 || id > int.MaxValue || decimal.Truncate(id) != id) throw new InvalidDataException("Invalid original grant identity.");
                    actualId = checked((int)id);
                }
                else if (rows[0].Responded != 1) throw new InvalidDataException("Incomplete original grant response.");
                // Независимое подтверждение SQL использует срок ожидания исполнителя и переживает позднюю отмену вызывающего.
                var after = await ReadIndividualAsync(folder, edit.RecipientId, "Shared.GrantReceipt", CancellationToken.None).ConfigureAwait(false);
                if (edit.Access is null ? after is not null : after is null || after.Id != actualId || after.Access != edit.Access || after.ModifiedBy != folder.EmployeeId)
                    throw new InvalidDataException("Original grant receipt does not match its captured recipient.");
                confirmed++;
            }
            // Итоговый снимок независимо наблюдается после всех штатных отдельных ответов, включая позднюю отмену.
            // Независимое подтверждение SQL использует срок ожидания исполнителя и переживает позднюю отмену вызывающего.
            var afterAll = await ReadGrantsAsync(folder, CancellationToken.None).ConfigureAwait(false);
            if (afterAll is null || edits.Any(edit => edit.Access is null ? afterAll.Any(grant => grant.RecipientId == edit.RecipientId) :
                !afterAll.Any(grant => grant.RecipientId == edit.RecipientId && grant.Access == edit.Access)))
                throw new InvalidDataException("Whole original grant series lacks a current authorized receipt.");
            return new(SharedGrantOutcome.Completed, afterAll);
        }
        catch (SharedFolderException error) when (dispatched)
        { throw new SharedFolderException(error.DiagnosticReference, true, Math.Max(confirmed, error.ConfirmedCount)); }
        catch (Exception error) when (dispatched)
        {
            string reference = error is DatabaseFailureException failure ? failure.OperationId.ToString("N") : Guid.NewGuid().ToString("N");
            throw new SharedFolderException(reference, true, confirmed);
        }
    }

    /// <summary>Читает единственного текущего получателя или получателя квитанции с полномочиями фактического владельца; разрешённое отсутствие строки отличается от отказа.</summary>
    private async Task<SharedFolderGrant?> ReadIndividualAsync(WorkFolderKey folder, int recipientId, string operation, CancellationToken token)
    {
        string sql = OwnerGuard + """
            SELECT TOP (2) g.КодПапкиДокументовОбщегоДоступа AS Id,
            g.КодСотрудника AS RecipientId,
            ISNULL (e.Сотрудник, '') AS RecipientName,
            g.Права AS Access,
            g.Изменил AS ModifiedBy,
            g.Изменено AS ModifiedUtc
            FROM (
                SELECT 1 AS Anchor) a
            LEFT
            JOIN dbo.ПапкиДокументовОбщийДоступ g ON g.КодПапкиДокументов = @FolderId
            AND g.КодСотрудника = @RecipientId
            LEFT
            JOIN Инвентаризация.dbo.Сотрудники e ON e.КодСотрудника = g.КодСотрудника;
            """;
        var rows = await grantDatabase.QueryAsync<GrantRow>(operation, sql,
            new { OwnerId = folder.EmployeeId, folder.FolderId, RecipientId = recipientId }, token).ConfigureAwait(false);
        if (rows.Count != 1) throw new InvalidDataException("Original grant authority or single-recipient scope changed.");
        if (rows[0].Id is null) return null;
        var grant = Grant(rows[0], folder); ValidateGrants([grant]);
        return grant.RecipientId == recipientId ? grant : throw new InvalidDataException("Unexpected grant recipient.");
    }

    /// <summary>Изменение названий не меняет полномочия выдачи доступа; исходную версию составляют идентичность, доступ и серверный аудит.</summary>
    private static SharedGrantOutcome Check(SharedGrantEdit edit, SharedFolderGrant? current) => edit.Original is null ?
        current is null ? SharedGrantOutcome.Completed : SharedGrantOutcome.Duplicate :
        current is not null && current.Id == edit.Original.Id && current.Folder == edit.Original.Folder &&
        current.RecipientId == edit.Original.RecipientId && current.Access == edit.Original.Access &&
        current.ModifiedBy == edit.Original.ModifiedBy && current.ModifiedUtc == edit.Original.ModifiedUtc ?
            SharedGrantOutcome.Completed : SharedGrantOutcome.Stale;

    private static SharedFolderGrant Grant(GrantRow row, WorkFolderKey folder) =>
        new(row.Id!.Value, folder, row.RecipientId, row.RecipientName ?? "", (SharedFolderAccess)row.Access, row.ModifiedBy, row.ModifiedUtc);

    /// <summary>Отклоняет повреждённые и чрезмерные снимки владельца до использования для разрешения следующей команды.</summary>
    private static void ValidateGrants(IReadOnlyList<SharedFolderGrant> rows)
    {
        if (rows.Count > 10000 || rows.Any(row => row.Id <= 0 || row.RecipientId <= 0 || !Enum.IsDefined(row.Access)) ||
            rows.Select(row => row.Id).Distinct().Count() != rows.Count || rows.Select(row => row.RecipientId).Distinct().Count() != rows.Count)
            throw new InvalidDataException("Invalid original grant snapshot.");
    }

    /// <summary>Проверка фактического владельца SID чтением охватывает DELETE; исходный триггер разрешений не проверяет право удаления.</summary>
    private static string OwnerGuard => SharedFolderSql.Actor(false) + """
        IF NOT EXISTS (
            SELECT 1
            FROM Инвентаризация.dbo.Сотрудники
            WHERE КодСотрудника = @OwnerId
            AND SID = SUSER_SID ())
        RETURN;
        IF NOT EXISTS (
            SELECT 1
            FROM dbo.vwПапкиДокументов
            WHERE КодПапкиДокументов = @FolderId
            AND КодСотрудника = @OwnerId)
        RETURN;
        """;

    // The sentinel distinguishes an authorized empty owner list from a denied read after all-grants deletion.
    private const string GrantProjection = """
        SELECT TOP (10001) g.КодПапкиДокументовОбщегоДоступа AS Id,
        g.КодСотрудника AS RecipientId,
        ISNULL (e.Сотрудник, '') AS RecipientName,
        g.Права AS Access,
        g.Изменил AS ModifiedBy,
        g.Изменено AS ModifiedUtc
        FROM (
            SELECT 1 AS Anchor) a
        LEFT
        JOIN dbo.ПапкиДокументовОбщийДоступ g ON g.КодПапкиДокументов = @FolderId
        LEFT
        JOIN Инвентаризация.dbo.Сотрудники e ON e.КодСотрудника = g.КодСотрудника
        ORDER BY e.Сотрудник,
        g.КодПапкиДокументовОбщегоДоступа;
        """;

    private sealed class GrantResponse
    {
        public decimal? Id { get; set; }
        public int Responded { get; set; }
    }
    private sealed class GrantRow
    {
        public int? Id { get; set; }
        public int RecipientId { get; set; }
        public string? RecipientName { get; set; }
        public byte Access { get; set; }
        public int ModifiedBy { get; set; }
        public DateTime ModifiedUtc { get; set; }
    }
}
