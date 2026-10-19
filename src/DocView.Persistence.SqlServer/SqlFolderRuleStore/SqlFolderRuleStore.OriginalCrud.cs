using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

public sealed partial class SqlFolderRuleStore
{
    /// <summary>Сохраняет единственную исходную команду сохранения после рекомендательных проверок; независимая квитанция использует центральный срок SQL несмотря на позднюю отмену.</summary>
    /// <remarks>Caller owns the task. No transaction, retry or write lock. INSERT identity is a supplementary
    /// read-only observation, not an original server output or post-trigger success. Audit fields stay server-owned.</remarks>
    private async Task<FolderRuleWriteResult> SaveOriginalAsync(WorkFolderKey destination, FolderRuleDefinition definition,
        FolderRuleSnapshot? original, CancellationToken token)
    {
        definition.Validate();
        if (original is not null && (original.Id <= 0 || original.Destination != destination)) throw new ArgumentException("Invalid rule revision.");
        var commands = database as INonTransactionalDatabaseExecutor ?? throw new NotSupportedException("Original rule write capability unavailable.");
        var values = Parameters(destination, original is null ? [] : [original]);
        values["Id"] = original?.Id; AddDefinition(values, definition);
        var rows = await ReadRowsAsync("Save.Preflight", FolderRuleSql.SavePreflight, values, token).ConfigureAwait(false);
        var first = rows.SingleOrDefault();
        if (first is null) return new(FolderRuleOutcome.Unavailable);
        if (first.Outcome != FolderRuleOutcome.Completed)
            return new(first.Outcome, first.Id is null ? null : Snapshot(first, destination));
        IReadOnlyList<int> actors;
        try { actors = await database.QueryAsync<int>("FolderRule.Actor", """
            SELECT КодСотрудника
            FROM Инвентаризация.dbo.Сотрудники
            WHERE SID = SUSER_SID ()
            """, null, token).ConfigureAwait(false); }
        catch (DatabaseFailureException error) { throw Failure(error.OperationId, false, 0); }
        if (actors.Count != 1 || actors[0] <= 0) return new(FolderRuleOutcome.Unavailable);
        // Отправляем только исходные доступные записи поля, а не закрытый XML версии или значения предварительной проверки исполнителя.
        var input = new Dictionary<string, object?>(); AddDefinition(input, definition);
        if (original is null) input["FolderId"] = destination.FolderId; else input["Id"] = original.Id;
        bool dispatched = false;
        try
        {
            token.ThrowIfCancellationRequested(); dispatched = true;
            var response = await commands.ExecuteNonAtomicAsync<OriginalRuleResponse>("FolderRule.Save", original is null ? FolderRuleSql.Insert : FolderRuleSql.Update, input, token).ConfigureAwait(false);
            if (response.Count != 1) throw new InvalidDataException("Original rule response unavailable.");
            int actualId = original?.Id ?? CandidateId(response[0].CandidateId);
            if (original is not null && response[0].Responded != 1) throw new InvalidDataException("Original rule response incomplete.");
            // Независимое подтверждение SQL использует срок ожидания исполнителя и переживает позднюю отмену вызывающего.
            var after = await ReadRuleReceiptAsync(destination, actualId, CancellationToken.None).ConfigureAwait(false);
            if (after is null || after.Definition != definition || after.ModifiedBy != actors[0])
                throw new InvalidDataException("Original rule state unavailable.");
            return new(FolderRuleOutcome.Completed, after);
        }
        catch (DatabaseFailureException error) { throw Failure(error.OperationId, dispatched || error.CommitOutcomeUnknown, 0); }
        catch (Exception error) when (dispatched && error is not FolderRuleException) { throw Failure(Guid.NewGuid(), true, 0); }
        catch (FolderRuleException) when (dispatched) { throw Failure(Guid.NewGuid(), true, 0); }
    }

    /// <summary>Проверяет полный зафиксированный набор, затем сохраняет исходные отдельные удаления только по ID в порядке ввода.</summary>
    /// <remarks>Preflight does not exclude concurrent edits/revocations between commands. Each normal response
    /// is independently verified under the central SQL timeout before the next command. Failed response does not begin
    /// another command, even if its row disappeared. The owning presentation queue quarantines uncertain state.</remarks>
    private async Task<FolderRuleDeleteResult> DeleteOriginalAsync(FolderRuleSnapshot[] originals, CancellationToken token)
    {
        if (originals.Length is < 1 or > 200 || originals.Any(x => x.Id <= 0 || x.Destination != originals[0].Destination) ||
            originals.Select(x => x.Id).Distinct().Count() != originals.Length) throw new ArgumentException("Invalid original deletion selection.");
        var commands = database as INonTransactionalDatabaseExecutor ?? throw new NotSupportedException("Original rule write capability unavailable.");
        var destination = originals[0].Destination;
        var first = await CheckDeleteAsync(destination, originals, token).ConfigureAwait(false);
        if (first != FolderRuleOutcome.Completed) return new(first);
        int confirmed = 0; bool dispatched = false;
        try
        {
            foreach (var original in originals)
            {
                token.ThrowIfCancellationRequested();
                var current = await CheckDeleteAsync(destination, [original], token).ConfigureAwait(false);
                if (current != FolderRuleOutcome.Completed)
                {
                    if (!dispatched) return new(current);
                    throw Failure(Guid.NewGuid(), true, confirmed);
                }
                token.ThrowIfCancellationRequested(); dispatched = true;
                var response = await commands.ExecuteNonAtomicAsync<OriginalRuleResponse>("FolderRule.Delete", FolderRuleSql.DeleteOne,
                    new Dictionary<string, object?> { ["ID"] = original.Id }, token).ConfigureAwait(false);
                if (response.Count != 1 || response[0].Responded != 1) throw new InvalidDataException("Original deletion response incomplete.");
                // Независимое подтверждение SQL использует срок ожидания исполнителя и переживает позднюю отмену вызывающего.
                if (await ReadRuleReceiptAsync(destination, original.Id, CancellationToken.None).ConfigureAwait(false) is not null)
                    throw new InvalidDataException("Original deletion state unavailable.");
                confirmed++;
            }
            // Независимое подтверждение SQL использует срок ожидания исполнителя и переживает позднюю отмену вызывающего.
            var after = await ReadRowsAsync("Delete.Receipt", FolderRuleSql.DeleteReceipt, Parameters(destination, originals), CancellationToken.None).ConfigureAwait(false);
            if (after.Count != 1 || after[0].Deleted != 0) throw new InvalidDataException("Original deletion series unavailable.");
            return new(FolderRuleOutcome.Completed, confirmed);
        }
        catch (FolderRuleException error) { throw Failure(Guid.NewGuid(), dispatched || error.MayHaveChangedRules, confirmed); }
        catch (DatabaseFailureException error) { throw Failure(error.OperationId, dispatched || error.CommitOutcomeUnknown, confirmed); }
        catch (Exception) when (dispatched) { throw Failure(Guid.NewGuid(), true, confirmed); }
    }

    /// <summary>Полная проверка версии чтением; пустой результат означает отказ, а не разрешённый пустой набор.</summary>
    private async Task<FolderRuleOutcome> CheckDeleteAsync(WorkFolderKey destination, FolderRuleSnapshot[] originals, CancellationToken token)
    {
        var rows = await ReadRowsAsync("Delete.Preflight", FolderRuleSql.DeletePreflight, Parameters(destination, originals), token).ConfigureAwait(false);
        return rows.SingleOrDefault()?.Outcome ?? FolderRuleOutcome.Unavailable;
    }

    /// <summary>Независимо читает точный идентификатор кандидата; разрешённое отсутствие значимо только после нормального завершения команды.</summary>
    private async Task<FolderRuleSnapshot?> ReadRuleReceiptAsync(WorkFolderKey destination, int id, CancellationToken token)
    {
        var values = Parameters(destination); values["Id"] = id;
        var rows = await ReadRowsAsync("Crud.Receipt", FolderRuleSql.Receipt, values, token).ConfigureAwait(false);
        if (rows.Count != 1) throw new InvalidDataException("Rule receipt context unavailable.");
        return rows[0].Id is null ? null : Snapshot(rows[0], destination);
    }

    /// <summary>Отклоняет NULL, дробные и выходящие за пределы идентификаторы без создания запасного значения.</summary>
    private static int CandidateId(decimal? value) => value is { } id && id > 0 && id <= int.MaxValue && decimal.Truncate(id) == id
        ? checked((int)id) : throw new InvalidDataException("Original rule identity unavailable.");

    private static FolderRuleException Failure(Guid operationId, bool possible, int confirmed) => new(operationId.ToString("N"), possible, confirmed);

    /// <summary>Закрытое подтверждение команды; скалярный идентификатор не доказывает успех триггера.</summary>
    private sealed class OriginalRuleResponse
    {
        public decimal? CandidateId { get; set; }
        public int Responded { get; set; }
    }
}
