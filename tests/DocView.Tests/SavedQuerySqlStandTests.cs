using DocView.Domain;
using DocView.Application;
using DocView.DataAccess;
using System.Data;
using DocView.Persistence.SqlServer;
using Fixture = DocView.Tests.SubstitutionSqlStandTests.Fixture;

namespace DocView.Tests;

/// <summary>Original saved-query view/columns and separate mutation order/partial effects; all synthetic fixture DML rolls back.</summary>
[Collection("SQL stand")]
public sealed class SavedQuerySqlStandTests
{
    [SqlStandFact]
    public async Task OriginalXmlSnapshotsConflictOverwriteAndDeleteUseCurrentOperator()
    {
        await using var db = await Fixture.CreateAsync(); var store = new SqlSavedQueryStore(db);
        const string original = "<Options> <Option name='находится в Работе' value='42'/><Option name='Название' value='[%]_~'/></Options>";
        var first = await store.SaveAsync(new("DV-SAVED-source", original), default);
        Assert.Equal(SavedQueryOutcome.Completed, first.Outcome);
        var source = (await store.ReadAsync(first.Id!.Value, default))!; Assert.Equal(original, source.Xml);
        var targetReceipt = await store.SaveAsync(new("DV-SAVED-target", "<Options/>"), default);
        var conflict = await store.SaveAsync(new("DV-SAVED-target", original, source), default);
        Assert.Equal(SavedQueryOutcome.NameConflict, conflict.Outcome); Assert.Equal(targetReceipt.Id, conflict.Conflict!.Id);
        var saved = await store.SaveAsync(new("DV-SAVED-target", original, source, conflict.Conflict), default);
        Assert.Equal(first.Id, saved.Id); Assert.Null(await store.ReadAsync(targetReceipt.Id!.Value, default));
        Assert.Equal(SavedQueryOutcome.Changed, (await store.DeleteAsync(source, default)).Outcome);
        var current = (await store.ReadAsync(first.Id.Value, default))!;
        await db.ExecuteAsync("""
            UPDATE dbo.Запросы SET [XML] = '<Options changed="yes"/>'
            WHERE КодЗапроса = @Id
            """, new { current.Id });
        Assert.Equal(SavedQueryOutcome.Changed, (await store.SaveAsync(new("DV-SAVED-new", original, current), default)).Outcome);
        Assert.Equal(SavedQueryOutcome.Changed, (await store.DeleteAsync(current, default)).Outcome);
        current = (await store.ReadAsync(first.Id.Value, default))!;
        Assert.Equal(SavedQueryOutcome.Completed, (await store.DeleteAsync(current, default)).Outcome);
        Assert.Null(await store.ReadAsync(current.Id, default));
        await db.ExecuteAsync("""
            INSERT dbo.Запросы (Запрос, КодСотрудника, [XML]) VALUES ('DV-SAVED-other-owner', 2, '<Options/>');
            """);
        int other = Assert.Single(await db.QueryAsync<int>("Test.OtherQuery", """
            SELECT КодЗапроса
            FROM dbo.Запросы
            WHERE Запрос = 'DV-SAVED-other-owner'
            """, null, default));
        Assert.Null(await store.ReadAsync(other, default));
        Assert.DoesNotContain((await store.ListAsync(new(), default)).Items, x => x.Id == other);
        Assert.Equal(SavedQueryOutcome.Missing, (await store.DeleteAsync(new(other, "DV-SAVED-other-owner", "<Options/>"), default)).Outcome);
    }
    [SqlStandFact]
    public async Task EncodingLossAmbiguousNamesAndAbsentIdentityAreExplicitWithoutWrites()
    {
        await using var db = await Fixture.CreateAsync(); var store = new SqlSavedQueryStore(db);
        var row = await store.SaveAsync(new("DV-SAVED-safe", "<Options/>"), default);
        var source = (await store.ReadAsync(row.Id!.Value, default))!;
        Assert.Equal(SavedQueryOutcome.EncodingUnsupported, (await store.SaveAsync(new("emoji 😀", source.Xml, source), default)).Outcome);
        Assert.Equal(SavedQueryOutcome.EncodingUnsupported, (await store.SaveAsync(new(source.Name, "<Options value='😀'/>", source), default)).Outcome);
        Assert.Equal(source, await store.ReadAsync(source.Id, default));
        await db.ExecuteAsync("""
            INSERT dbo.Запросы (Запрос, КодСотрудника, [XML]) VALUES ('DV-SAVED-duplicate', 1, '<Options/>'),
            ('DV-SAVED-duplicate', 1, '<Options/>');
            """);
        Assert.Equal(SavedQueryOutcome.AmbiguousName, (await store.SaveAsync(new("DV-SAVED-duplicate", "<Options/>"), default)).Outcome);
        await db.ExecuteAsync("""
            UPDATE Инвентаризация.dbo.Сотрудники SET SID = NULL
            WHERE КодСотрудника = 1;
            """);
        Assert.Equal(SavedQueryOutcome.NoOperator, (await store.SaveAsync(new("unavailable", "<Options/>"), default)).Outcome);
        Assert.Null(await store.ReadAsync(source.Id, default)); Assert.Empty((await store.ListAsync(new(), default)).Items);
    }

    [SqlStandFact]
    public async Task SaveFailureAfterConflictDeleteRetainsActualEarlierEffectWithoutSourceWrite()
    {
        await using var db = await Fixture.CreateAsync(); var original = new SqlSavedQueryStore(db);
        var first = await original.SaveAsync(new("DV-SAVED-partial-source", "<Options/>"), default);
        var second = await original.SaveAsync(new("DV-SAVED-partial-target", "<Options value='target'/>"), default);
        var source = (await original.ReadAsync(first.Id!.Value, default))!;
        var target = (await original.ReadAsync(second.Id!.Value, default))!;
        var boundary = new OriginalBoundary(db) { FailBefore = "SavedQuery.Save" };
        var error = await Assert.ThrowsAsync<SavedQueryException>(() => new SqlSavedQueryStore(boundary)
            .SaveAsync(new(target.Name, source.Xml, source, target), default));
        Assert.True(error.CommitOutcomeUnknown);
        Assert.Equal(SavedQueryConfirmedSteps.ConflictDeleted, error.ConfirmedSteps); Assert.Null(error.ConfirmedSourceId);
        Assert.Null(await original.ReadAsync(target.Id, default)); Assert.Equal(source, await original.ReadAsync(source.Id, default));
        Assert.Equal(new[] { "SavedQuery.Delete", "SavedQuery.Save" }, boundary.Commands.Select(x => x.Name));
    }

    [SqlStandFact]
    public async Task RenameWritesOnlyNameBeforeConflictDeleteAndRetainsConfirmedSourceOnLaterFailure()
    {
        await using var db = await Fixture.CreateAsync(); var original = new SqlSavedQueryStore(db);
        var first = await original.SaveAsync(new("DV-SAVED-rename-source", "<malformed-original"), default);
        var second = await original.SaveAsync(new("DV-SAVED-rename-target", "<Options value='target'/>"), default);
        var source = (await original.ReadAsync(first.Id!.Value, default))!;
        var target = (await original.ReadAsync(second.Id!.Value, default))!;
        var boundary = new OriginalBoundary(db) { FailBefore = "SavedQuery.Delete" };
        var error = await Assert.ThrowsAsync<SavedQueryException>(() => new SqlSavedQueryStore(boundary)
            .SaveAsync(new(target.Name, source.Xml, source, target, renameOnly: true), default));
        Assert.Equal(SavedQueryConfirmedSteps.SourceWritten, error.ConfirmedSteps); Assert.Equal(source.Id, error.ConfirmedSourceId);
        Assert.True(error.CommitOutcomeUnknown);
        Assert.Equal(target, await original.ReadAsync(target.Id, default));
        Assert.Equal(source with { Name = target.Name }, await original.ReadAsync(source.Id, default));
        Assert.Equal(new[] { "SavedQuery.Rename", "SavedQuery.Delete" }, boundary.Commands.Select(x => x.Name));
        string assigned = System.Text.RegularExpressions.Regex.Match(boundary.Commands[0].Sql,
            @"UPDATE\s+vwЗапросы\s+SET(.*?)WHERE", System.Text.RegularExpressions.RegexOptions.Singleline).Groups[1].Value;
        Assert.Contains("Запрос=@Name", assigned); Assert.DoesNotContain("[XML]", assigned); Assert.DoesNotContain("КодСотрудника", assigned);
    }

    [SqlStandFact]
    public async Task LostConflictDeletionResponseDoesNotReplaySaveOrClaimObservedDeletion()
    {
        await using var db = await Fixture.CreateAsync(); var original = new SqlSavedQueryStore(db);
        var first = await original.SaveAsync(new("DV-SAVED-lost-source", "<Options/>"), default);
        var second = await original.SaveAsync(new("DV-SAVED-lost-target", "<Options/>"), default);
        var source = (await original.ReadAsync(first.Id!.Value, default))!;
        var target = (await original.ReadAsync(second.Id!.Value, default))!;
        var boundary = new OriginalBoundary(db) { LoseAfter = "SavedQuery.Delete" };
        var error = await Assert.ThrowsAsync<SavedQueryException>(() => new SqlSavedQueryStore(boundary)
            .SaveAsync(new(target.Name, source.Xml, source, target), default));
        Assert.True(error.CommitOutcomeUnknown); Assert.Equal(SavedQueryConfirmedSteps.None, error.ConfirmedSteps);
        Assert.Single(boundary.Commands); Assert.Null(await original.ReadAsync(target.Id, default));
        Assert.Equal(source, await original.ReadAsync(source.Id, default));
    }

    [SqlStandFact]
    public async Task CancellationAfterConfirmedConflictDeletionPreservesStepsAndLeavesSourceUnchanged()
    {
        await using var db = await Fixture.CreateAsync(); var original = new SqlSavedQueryStore(db);
        var first = await original.SaveAsync(new("DV-SAVED-cancel-source", "<Options/>"), default);
        var second = await original.SaveAsync(new("DV-SAVED-cancel-target", "<Options/>"), default);
        var source = (await original.ReadAsync(first.Id!.Value, default))!;
        var target = (await original.ReadAsync(second.Id!.Value, default))!;
        using var cancel = new CancellationTokenSource();
        var boundary = new OriginalBoundary(db) { CancelAfter = cancel };
        var error = await Assert.ThrowsAsync<SavedQueryCanceledException>(() => new SqlSavedQueryStore(boundary)
            .SaveAsync(new(target.Name, source.Xml, source, target), cancel.Token));
        Assert.True(error.OutcomeUnknown); Assert.Equal(SavedQueryConfirmedSteps.ConflictDeleted, error.ConfirmedSteps);
        Assert.Null(await original.ReadAsync(target.Id, default)); Assert.Equal(source, await original.ReadAsync(source.Id, default));
    }

    /// <summary>Test boundary exposes no WriteAsync transaction API; faults surround actual fixture commands, never production.</summary>
    private sealed class OriginalBoundary(Fixture fixture) : INonTransactionalDatabaseExecutor
    {
        internal string? FailBefore, LoseAfter;
        internal CancellationTokenSource? CancelAfter;
        internal List<(string Name, string Sql)> Commands { get; } = [];
        public Task<IReadOnlyList<T>> QueryAsync<T>(string operationName, string sql, object? parameters, CancellationToken token,
            CommandType commandType = CommandType.Text) => fixture.QueryAsync<T>(operationName, sql, parameters, token, commandType);
        public async Task<IReadOnlyList<T>> ExecuteNonAtomicAsync<T>(string operationName, string sql, object? parameters,
            CancellationToken token, CommandType commandType = CommandType.Text)
        {
            Commands.Add((operationName, sql)); token.ThrowIfCancellationRequested();
            if (FailBefore == operationName) throw new DatabaseFailureException(DatabaseFailureKind.Execution, Guid.NewGuid(), false);
            var result = await fixture.ExecuteNonAtomicAsync<T>(operationName, sql, parameters, token, commandType);
            if (LoseAfter == operationName) throw new DatabaseFailureException(DatabaseFailureKind.Unavailable, Guid.NewGuid(), true);
            CancelAfter?.Cancel(); return result;
        }
    }
}
