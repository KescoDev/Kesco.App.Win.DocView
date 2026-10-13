using DocView.Domain;
using DocView.Application;
using DocView.DataAccess;
using System.Data;
using DocView.Persistence.SqlServer;
using Fixture = DocView.Tests.SubstitutionSqlStandTests.Fixture;

namespace DocView.Tests;

/// <summary>Shared-folder SQL2022 rollback fixtures use unchanged rights/audit/tree triggers; no schema or SID impersonation.</summary>
[Collection("SQL stand")]
public sealed class SharedFolderSqlStandTests
{
    private static async Task<WorkFolderKey> Folder(Fixture db, WorkFolderKey? parent = null) =>
        (await new SqlFolderWriter(db).CreateAsync(parent ?? new(1), "DV-SH-" + Guid.NewGuid().ToString("N"), default))!.Key;
    /// <summary>Seed a synthetic foreign tree through original triggers, then transfer fixture ownership; no active substitution is required.</summary>
    private static async Task<(SharedFolderKey Root, SharedFolderKey Child)> Incoming(Fixture db, SharedFolderAccess access)
    {
        var root = await Folder(db); var child = await Folder(db, root); var store = new SqlSharedFolderStore(db, db);
        Assert.Equal(SharedGrantOutcome.Completed, (await store.EditGrantsAsync(root, [new(1, access, null)], default)).Outcome);
        await db.ExecuteAsync("""
            UPDATE dbo.ПапкиДокументов SET КодСотрудника = 2
            WHERE КодПапкиДокументов IN (@Root, @Child);
            INSERT dbo.ДокументыВРаботе (КодДокумента, КодСотрудника, КодПапкиДокументов) VALUES (123, 2, @Root),
            (124, 2, @Child),
            (140, 2, @Child);
            """, new { Root = root.FolderId, Child = child.FolderId });
        return (new(2, root.FolderId!.Value), new(2, child.FolderId!.Value));
    }

    [SqlStandFact]
    public async Task OwnerGrantCrudPreservesOriginalSameRightsTriggerAuditAndPreflightStaleConflict()
    {
        await using var db = await Fixture.CreateAsync(); var folder = await Folder(db); var store = new SqlSharedFolderStore(db, db);
        Assert.Empty((await store.ReadGrantsAsync(folder, default))!);
        var added = await store.EditGrantsAsync(folder, [new(2, SharedFolderAccess.ReadOnly, null), new(3, SharedFolderAccess.FullAccess, null)], default);
        Assert.Equal(SharedGrantOutcome.Completed, added.Outcome); Assert.Equal(2, added.Grants.Count); Assert.All(added.Grants, x => Assert.Equal(1, x.ModifiedBy));
        var first = added.Grants.Single(x => x.RecipientId == 2); var second = added.Grants.Single(x => x.RecipientId == 3);
        var repeated = await store.EditGrantsAsync(folder, [new(2, first.Access, first)], default); Assert.Equal(SharedGrantOutcome.Completed, repeated.Outcome);
        Assert.Equal(first.Access, repeated.Grants.Single(x => x.RecipientId == 2).Access); Assert.True(repeated.Grants.Single(x => x.RecipientId == 2).ModifiedUtc >= first.ModifiedUtc);
        Assert.Equal(SharedGrantOutcome.Duplicate, (await store.EditGrantsAsync(folder, [new(2, SharedFolderAccess.FullAccess, null)], default)).Outcome);
        await store.EditGrantsAsync(folder, [new(3, SharedFolderAccess.ReadOnly, second)], default);
        Assert.Equal(SharedGrantOutcome.Stale, (await store.EditGrantsAsync(folder, [new(2, null, first), new(3, null, second)], default)).Outcome); Assert.Equal(2, (await store.ReadGrantsAsync(folder, default))!.Count);
        var fresh = (await store.ReadGrantsAsync(folder, default))!; Assert.Empty((await store.EditGrantsAsync(folder, fresh.Select(x => new SharedGrantEdit(x.RecipientId, null, x)).ToArray(), default)).Grants);
        Assert.Equal(SharedGrantOutcome.Unavailable, (await store.EditGrantsAsync(folder, [new(int.MaxValue, SharedFolderAccess.ReadOnly, null)], default)).Outcome);
    }

    [SqlStandFact]
    public async Task IncomingReadOnlyUsesActualOwnerAndIndependentDocumentRights()
    {
        await using var db = await Fixture.CreateAsync(); var keys = await Incoming(db, SharedFolderAccess.ReadOnly); var store = new SqlSharedFolderStore(db, db);
        var tree = await store.ReadFoldersAsync(default); Assert.Equal(2, tree.Count); Assert.Null(tree.Single(x => x.Key == keys.Root).ParentId); Assert.Equal(keys.Root.FolderId, tree.Single(x => x.Key == keys.Child).ParentId);
        Assert.All(tree, x => Assert.Equal(SharedFolderAccess.ReadOnly, x.Access));
        Assert.Equal(new[] { 123 }, (await store.ReadDocumentsAsync(keys.Root, new(), default))!.Items.Select(x => x.DocumentId));
        Assert.Equal(new[] { 124 }, (await store.ReadDocumentsAsync(keys.Child, new(), default))!.Items.Select(x => x.DocumentId));
        Assert.NotNull(await store.ReadDocumentAsync(keys.Child, 124, default)); Assert.Null(await store.ReadDocumentAsync(keys.Child, 140, default));
        Assert.Null(await store.ReadDocumentsAsync(new(1, keys.Child.FolderId), new(), default));
        Assert.Null(await store.ChangeMembershipsAsync(keys.Child, [new(124, keys.Child.Membership, false)], default));
        Assert.DoesNotContain((await new SqlArchiveReader(db).GetWorkspaceAsync(default)).Employees, x => x.Id == 2);
        Assert.Null(await new SqlArchiveReader(db).GetDocumentAsync(keys.Child.Membership, 124, default));
    }

    [SqlStandFact]
    public async Task FullAccessCannotBypassOriginalRemovalViewAndRevocationDeniesFurtherWrites()
    {
        await using var db = await Fixture.CreateAsync(); var keys = await Incoming(db, SharedFolderAccess.FullAccess); var store = new SqlSharedFolderStore(db, db);
        Assert.Null(await store.ChangeMembershipsAsync(keys.Child, [new(124, keys.Child.Membership, false), new(125, keys.Child.Membership, true)], default));
        Assert.Equal(new[] { 124 }, (await store.ReadDocumentsAsync(keys.Child, new(), default))!.Items.Select(x => x.DocumentId));
        var result = await store.ChangeMembershipsAsync(keys.Child, [new(125, keys.Child.Membership, true)], default);
        Assert.Equal(1, result!.Added); Assert.Equal(0, result.Removed); Assert.All(result.Changes, x => Assert.Equal(keys.Child.Membership, x.Folder));
        Assert.Empty((await store.ChangeMembershipsAsync(keys.Child, [new(125, keys.Child.Membership, true)], default))!.Changes);
        Assert.Contains((await new SqlArchiveReader(db).GetDocumentsAsync(new(1), new(0, 200), default)).Items, x => x.DocumentId == 125);
        Assert.Equal(new[] { 124, 125 }, (await store.ReadDocumentsAsync(keys.Child, new(), default))!.Items.Select(x => x.DocumentId).Order());
        Assert.Null(await store.ChangeMembershipsAsync(keys.Child, [new(123, keys.Child.Membership, true), new(140, keys.Child.Membership, true)], default));
        Assert.Null(await store.ReadGrantsAsync(keys.Child.Membership, default)); Assert.Equal(SharedGrantOutcome.Unavailable, (await store.EditGrantsAsync(keys.Child.Membership, [new(3, SharedFolderAccess.FullAccess, null)], default)).Outcome);
        await db.ExecuteAsync("""
            DELETE dbo.ПапкиДокументовОбщийДоступ
            WHERE КодПапкиДокументов = @Id;
            """, new { Id = keys.Root.FolderId });
        Assert.Empty(await store.ReadFoldersAsync(default)); Assert.Null(await store.ReadDocumentAsync(keys.Child, 125, default));
        Assert.Null(await store.ChangeMembershipsAsync(keys.Child, result.Changes.Select(x => x with { Present = !x.Present }).ToArray(), default));
    }

    [SqlStandFact]
    public async Task OverlappingGrantsDeduplicateChildrenAndKeepHiddenParentOutOfTree()
    {
        await using var db = await Fixture.CreateAsync(); var root = await Folder(db); var child = await Folder(db, root); var grand = await Folder(db, child); var store = new SqlSharedFolderStore(db, db);
        await store.EditGrantsAsync(root, [new(1, SharedFolderAccess.ReadOnly, null)], default); await store.EditGrantsAsync(child, [new(1, SharedFolderAccess.FullAccess, null)], default);
        await db.ExecuteAsync("""
            UPDATE dbo.ПапкиДокументов SET КодСотрудника = 2
            WHERE КодПапкиДокументов IN (@Root, @Child, @Grand);
            """, new { Root = root.FolderId, Child = child.FolderId, Grand = grand.FolderId });
        var rows = await store.ReadFoldersAsync(default); Assert.Equal(3, rows.Count); Assert.Equal(SharedFolderAccess.FullAccess, rows.Single(x => x.Key.FolderId == grand.FolderId).Access);
        await db.ExecuteAsync("""
            DELETE dbo.ПапкиДокументовОбщийДоступ
            WHERE КодПапкиДокументов = @Id;
            """, new { Id = root.FolderId });
        rows = await store.ReadFoldersAsync(default); Assert.Equal(2, rows.Count); Assert.Null(rows.Single(x => x.Key.FolderId == child.FolderId).ParentId);
        Assert.Empty((await store.ReadDocumentsAsync(new(2, grand.FolderId!.Value), new(), default))!.Items);
    }

    [SqlStandFact]
    public async Task OriginalIndividualDeleteSurvivesFailureOfNextRightsCommand()
    {
        await using var db = await Fixture.CreateAsync(); var folder = await Folder(db); var store = new SqlSharedFolderStore(db, db);
        var originals = (await store.EditGrantsAsync(folder, [new(2, SharedFolderAccess.ReadOnly, null), new(3, SharedFolderAccess.ReadOnly, null)], default)).Grants;
        var fault = new SqlSharedFolderStore(db, new GrantFaultExecutor(db));
        var error = await Assert.ThrowsAsync<DocView.Application.SharedFolderException>(() => fault.EditGrantsAsync(folder, [new(2, null, originals.Single(x => x.RecipientId == 2)), new(3, SharedFolderAccess.FullAccess, originals.Single(x => x.RecipientId == 3))], default));
        Assert.True(error.MayHaveCommitted); Assert.Equal(1, error.ConfirmedCount);
        Assert.Equal(originals.Single(x => x.RecipientId == 3), Assert.Single((await store.ReadGrantsAsync(folder, default))!));
    }

    [SqlStandFact]
    public async Task FailureBetweenOriginalSharedCommandsPreservesFirstEffectWithoutRetry()
    {
        await using var db = await Fixture.CreateAsync(); var keys = await Incoming(db, SharedFolderAccess.FullAccess); var store = new SqlSharedFolderStore(db, db);
        var fault = new SqlSharedFolderStore(db, new FaultExecutor(db));
        var error = await Assert.ThrowsAsync<SharedFolderException>(() => fault.ChangeMembershipsAsync(keys.Child, [new(123, keys.Child.Membership, true), new(125, keys.Child.Membership, true)], default));
        Assert.True(error.MayHaveCommitted); Assert.Equal(1, error.ConfirmedCount);
        var after = (await store.ReadDocumentsAsync(keys.Child, new(), default))!.Items;
        Assert.Contains(after, x => x.DocumentId == 123); Assert.Contains(after, x => x.DocumentId == 124);
    }

    [SqlStandFact]
    public async Task SharedMessagePeopleAndLinkGuardsDenyRevokedOrHiddenDocumentAndForeignGrantDelete()
    {
        await using var db = await Fixture.CreateAsync(); var keys = await Incoming(db, SharedFolderAccess.FullAccess); var context = new SharedDocumentContext(keys.Child);
        var messages = new SqlMessageReader(db); var catalog = new SqlCatalogStore(db);
        Assert.NotNull(await messages.ReadInContextAsync(context, 124, new(), default)); Assert.Null(await messages.ReadInContextAsync(context, 140, new(), default));
        await catalog.ReadDocumentPeopleAsync(context, 124, new(), default); await catalog.HasDirectLinksAsync(context, 124, default);
        var original = Assert.Single(await db.QueryAsync<GrantSeed>("Test.SharedGrant", """
            SELECT КодПапкиДокументовОбщегоДоступа AS Id,
            Изменил AS ModifiedBy,
            Изменено AS ModifiedUtc
            FROM dbo.ПапкиДокументовОбщийДоступ
            WHERE КодПапкиДокументов = @Id
            """, new { Id = keys.Root.FolderId }, default));
        var captured = new SharedFolderGrant(original.Id, keys.Root.Membership, 1, "", SharedFolderAccess.FullAccess, original.ModifiedBy, original.ModifiedUtc);
        Assert.Equal(SharedGrantOutcome.Unavailable, (await new SqlSharedFolderStore(db, db).EditGrantsAsync(keys.Root.Membership, [new(1, null, captured)], default)).Outcome);
        Assert.NotNull(await messages.ReadInContextAsync(context, 124, new(), default));
        await db.ExecuteAsync("""
            DELETE dbo.ПапкиДокументовОбщийДоступ
            WHERE КодПапкиДокументов = @Id;
            """, new { Id = keys.Root.FolderId });
        Assert.Null(await messages.ReadInContextAsync(context, 124, new(), default)); Assert.Empty((await catalog.ReadDocumentPeopleAsync(context, 124, new(), default)).Items); Assert.False(await catalog.HasDirectLinksAsync(context, 124, default));
    }

    private sealed record GrantSeed(int Id, int ModifiedBy, DateTime ModifiedUtc);
    /// <summary>Fails the second original autocommit operation; no transaction/savepoint API is exposed to the grant path.</summary>
    private sealed class GrantFaultExecutor(Fixture fixture) : INonTransactionalDatabaseExecutor
    {
        public Task<IReadOnlyList<T>> QueryAsync<T>(string name, string sql, object? values, CancellationToken token, CommandType type = CommandType.Text) => fixture.QueryAsync<T>(name, sql, values, token, type);
        public Task<IReadOnlyList<T>> ExecuteNonAtomicAsync<T>(string name, string sql, object? values, CancellationToken token, CommandType type = CommandType.Text) =>
            name == "Shared.GrantRights" ? throw new DatabaseFailureException(DatabaseFailureKind.Unavailable, Guid.NewGuid(), false) : fixture.ExecuteNonAtomicAsync<T>(name, sql, values, token, type);
    }
    /// <summary>Fails original deletion after an independently confirmed insertion; only the outer stand fixture rolls back.</summary>
    private sealed class FaultExecutor(Fixture fixture) : INonTransactionalDatabaseExecutor
    {
        private int dispatches;
        public Task<IReadOnlyList<T>> QueryAsync<T>(string name, string sql, object? values, CancellationToken token, CommandType type = CommandType.Text) => fixture.QueryAsync<T>(name, sql, values, token, type);
        public Task<IReadOnlyList<T>> ExecuteNonAtomicAsync<T>(string name, string sql, object? values, CancellationToken token, CommandType type = CommandType.Text) =>
            ++dispatches == 2
                ? throw new DatabaseFailureException(DatabaseFailureKind.Unavailable, Guid.NewGuid(), true)
                : fixture.ExecuteNonAtomicAsync<T>(name, sql, values, token, type);
    }
}
