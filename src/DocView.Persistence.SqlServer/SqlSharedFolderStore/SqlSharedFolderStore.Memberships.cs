using DocView.Application;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

public sealed partial class SqlSharedFolderStore
{
    /// <summary>Сохраняет исходные операции записываемого представления каждого документа; общий доступ не обходит собственный отказ представления.</summary>
    /// <remarks>Called by SharedFolderService. Advisory observations do not hold a write lease. Each admitted
    /// command has independent effects; later failure retains a verified prefix and never retries or claims rollback.
    /// The caller owns the task; independent receipts use the central SQL timeout despite late cancellation after a normal response.</remarks>
    private async Task<WorkBatchReceipt?> ChangeOriginalMembershipsAsync(SharedFolderKey folder, WorkMembershipChange[] changes, CancellationToken token)
    {
        if (changes.Length is < 1 or > 100 || changes.Any(x => x.DocumentId <= 0 || x.Folder != folder.Membership) ||
            changes.Select(x => x.DocumentId).Distinct().Count() != changes.Length)
            throw new ArgumentException("Invalid shared membership selection.");
        var values = new Dictionary<string, object?> { ["SharedOwner"] = folder.OwnerId, ["SharedFolder"] = folder.FolderId };
        var before = new List<MembershipObservation>();
        foreach (var change in changes)
        {
            values["DocumentId"] = change.DocumentId;
            var observation = await ReadMembershipAsync(values, token).ConfigureAwait(false);
            if (observation is null || !change.Present && observation.Present && !observation.CanRemove) return null;
            before.Add(observation);
        }
        var actual = new List<WorkMembershipChange>(); int confirmed = 0; bool dispatched = false;
        try
        {
            for (int index = 0; index < changes.Length; index++)
            {
                var change = changes[index]; values["DocumentId"] = change.DocumentId;
                token.ThrowIfCancellationRequested();
                var current = await ReadMembershipAsync(values, token).ConfigureAwait(false);
                if (current is null || current.Present != before[index].Present || !change.Present && current.Present && !current.CanRemove)
                {
                    if (!dispatched) return null;
                    throw new SharedFolderException(Guid.NewGuid().ToString("N"), true, confirmed);
                }
                if (current.Present == change.Present) continue;
                object input; string sql;
                if (change.Present)
                {
                    input = new Dictionary<string, object?>
                    {
                        ["КодСотрудника"] = folder.OwnerId,
                        ["КодДокумента"] = change.DocumentId,
                        ["КодПапкиДокументов"] = folder.FolderId
                    };
                    sql = """
                        IF NOT EXISTS (
                            SELECT *
                            FROM vwДокументыВРаботе (NOLOCK)
                            WHERE КодДокумента = @КодДокумента
                            AND КодСотрудника = @КодСотрудника
                            AND КодПапкиДокументов = @КодПапкиДокументов)
                        INSERT INTO vwДокументыВРаботе (КодСотрудника, КодПапкиДокументов, КодДокумента)
                        SELECT @КодСотрудника,
                        @КодПапкиДокументов,
                        @КодДокумента;
                        SELECT 1 AS Responded;
                        """;
                }
                else
                {
                    input = new { DocID = change.DocumentId, EmpID = folder.OwnerId, FolderID = folder.FolderId };
                    sql = """
                        DELETE
                        FROM vwДокументыВРаботе
                        WHERE КодПапкиДокументов = @FolderID
                        AND КодДокумента = @DocID
                        AND КодСотрудника = @EmpID;
                        SELECT 1 AS Responded;
                        """;
                }
                token.ThrowIfCancellationRequested(); dispatched = true;
                var response = await grantDatabase.ExecuteNonAtomicAsync<int>("Shared.Membership", sql, input, token).ConfigureAwait(false);
                if (response.Count != 1 || response[0] != 1) throw new InvalidDataException("Original membership response unavailable.");
                // Независимое подтверждение SQL использует срок исполнителя и сохраняется при поздней отмене вызывающего.
                var after = await ReadMembershipAsync(values, CancellationToken.None).ConfigureAwait(false);
                if (after is null || after.Present != change.Present) throw new InvalidDataException("Original view did not confirm membership.");
                actual.Add(change); confirmed++;
            }
            return new(actual.Count(x => x.Present), actual.Count(x => !x.Present), 0) { Changes = actual.ToArray() };
        }
        catch (Exception) when (dispatched) { throw new SharedFolderException(Guid.NewGuid().ToString("N"), true, confirmed); }
    }

    /// <summary>Читает текущие FullAccess, видимость документа и точное физическое размещение; не создаёт блокировку и полномочия изменения.</summary>
    private async Task<MembershipObservation?> ReadMembershipAsync(Dictionary<string, object?> values, CancellationToken token)
    {
        var rows = await grantDatabase.QueryAsync<MembershipObservation>("Shared.MembershipObservation", SharedFolderSql.FolderGuard + """
            IF (
                SELECT MAX (Права)
                FROM dbo.vwПапкиДокументовОбщийДоступ
                WHERE КодСотрудника = @SharedOwner
                AND КодПапкиДокументов = @SharedFolder) <> 1
            RETURN;
            IF NOT EXISTS (
                SELECT 1
                FROM dbo.vwДокументы
                WHERE КодДокумента = @DocumentId)
            RETURN;
            SELECT CONVERT (bit, CASE WHEN EXISTS (
                    SELECT 1
                    FROM dbo.ДокументыВРаботе
                    WHERE КодСотрудника = @SharedOwner
                    AND КодПапкиДокументов = @SharedFolder
                    AND КодДокумента = @DocumentId) THEN 1
                ELSE 0
                END) AS Present,
            CONVERT (bit, CASE WHEN EXISTS (
                    SELECT 1
                    FROM dbo.vwДокументыВРаботе
                    WHERE КодСотрудника = @SharedOwner
                    AND КодПапкиДокументов = @SharedFolder
                    AND КодДокумента = @DocumentId) THEN 1
                ELSE 0
                END) AS CanRemove;
            """, values, token).ConfigureAwait(false);
        return rows.Count == 0 ? null : rows.Count == 1 ? rows[0] : throw new InvalidDataException("Invalid membership observation.");
    }

    private sealed record MembershipObservation(bool Present, bool CanRemove);
}
