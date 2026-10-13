using System.Data;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Persistence.SqlServer;
using static DocView.Tests.FolderCreateSqlStandTests;
using static DocView.Tests.DocumentWorkSqlStandTests;

namespace DocView.Tests;

/// <summary>Real views/triggers/procedures on guarded localhost fixtures; only per-run documents/folder/messages are changed and removed.</summary>
[Collection("SQL stand")]
public sealed class WorkBatchSqlStandTests
{
    [SqlStandFact]
    public async Task MixedCopyMoveDuplicateConcurrencyAndForeignBatchAreAtomic()
    {
        await using var fixture = await Fixture.Create(); var db = fixture.Db; var store = new SqlWorkBatchStore(fixture.Commands); var ids = fixture.Ids.Take(2).ToArray();
        var single = new SqlDocumentWorkStore(db);
        await single.AddAsync(ids[0], new(fixture.Owner), default); await single.AddAsync(ids[1], new(fixture.Owner), default);
        await single.AddAsync(ids[0], fixture.Folder, default);
        var snapshot = await store.ReadBatchAsync(fixture.Owner, ids, default); Assert.Equal(new[] { 2, 1 }, snapshot!.Documents.Select(x => x.Placements.Count));
        var metadata = await Task.WhenAll(ids.Select(id => Metadata(db, id)));
        var copy = new WorkBatchRequest(fixture.Owner, ids, [new(fixture.Folder, true)]);
        var concurrent = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => store.ApplyBatchAsync(copy, default)));
        Assert.Equal(1, concurrent.Sum(x => x!.Added)); Assert.All(concurrent, x => Assert.Equal(0, x!.Removed));
        var moved = await store.ApplyBatchAsync(copy with { Changes = [new(new(fixture.Owner), false)] }, default); Assert.Equal((0, 2, 0), Counts(moved));
        snapshot = await store.ReadBatchAsync(fixture.Owner, ids, default);
        Assert.All(snapshot!.Documents, d => Assert.Equal(fixture.Folder, Assert.Single(d.Placements).Folder));
        int hidden = Assert.Single(await db.QueryAsync<int>("Test.BatchHidden", """
            SELECT КодДокумента
            FROM dbo.Документы
            WHERE НомерДокумента = 'DV-TEST-139'
            """, null, default));
        Assert.Null(await store.ReadBatchAsync(fixture.Owner, [ids[0], hidden], default));
        Assert.Null(await store.ApplyBatchAsync(copy with { DocumentIds = [ids[0], hidden], EndWork = true, Changes = [] }, default));
        Assert.Null(await store.ApplyBatchAsync(copy with { EmployeeId = fixture.Owner + 1 }, default));
        int foreign = (await ReadTree(db)).Single(x => x.EmployeeId != fixture.Owner).Id;
        Assert.Null(await store.ApplyBatchAsync(copy with { Changes = [new(new(fixture.Owner, foreign), true)] }, default));
        Assert.Null(await store.ApplyBatchAsync(copy with { Changes = [new(new(fixture.Owner, int.MaxValue), false)] }, default));
        Assert.Equal(metadata, await Task.WhenAll(ids.Select(id => Metadata(db, id))));
        snapshot = await store.ReadBatchAsync(fixture.Owner, ids, default); Assert.All(snapshot!.Documents, d => Assert.Single(d.Placements));
    }
    [SqlStandFact]
    public async Task FailureCancellationAndTimeoutAfterWriteRollbackWholeBatch()
    {
        await using var fixture = await Fixture.Create(); var store = new SqlWorkBatchStore(fixture.Commands);
        var request = new WorkBatchRequest(fixture.Owner, fixture.Ids.Take(2).ToArray(), [new(fixture.Folder, true)]);
        await Assert.ThrowsAsync<DocumentWorkException>(() => new SqlWorkBatchStore(new AfterWrite(fixture.Commands, "RAISERROR('Synthetic batch failure',16,1);")).ApplyBatchAsync(request, default));
        Assert.All((await store.ReadBatchAsync(fixture.Owner, request.DocumentIds, default))!.Documents, d => Assert.Empty(d.Placements));
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new SqlWorkBatchStore(new AfterWrite(fixture.Commands, "WAITFOR DELAY '00:00:05';")).ApplyBatchAsync(request, cancel.Token));
        Assert.All((await store.ReadBatchAsync(fixture.Owner, request.DocumentIds, default))!.Documents, d => Assert.Empty(d.Placements));
        await Assert.ThrowsAsync<DocumentWorkException>(() => new SqlWorkBatchStore(new AfterWrite(Executor(1), "WAITFOR DELAY '00:00:05';")).ApplyBatchAsync(request, default));
        Assert.All((await store.ReadBatchAsync(fixture.Owner, request.DocumentIds, default))!.Documents, d => Assert.Empty(d.Placements));
    }
    [SqlStandFact]
    public async Task EndWorkKeepThenReadUsesExistingProceduresAndPreservesUnrelatedRecipients()
    {
        await using var fixture = await Fixture.Create(); var db = fixture.Db; var store = new SqlWorkBatchStore(fixture.Commands); var ids = fixture.Ids.Take(2).ToArray();
        await fixture.SeedMessages();
        await store.ApplyBatchAsync(new(fixture.Owner, ids, [new(new(fixture.Owner), true), new(fixture.Folder, true)]), default);
        var state = await store.ReadBatchAsync(fixture.Owner, ids, default); Assert.Equal(new[] { ids[0] }, state!.UnreadDocumentIds);
        Assert.Equal((0, 4, 0), Counts(await store.ApplyBatchAsync(new(fixture.Owner, ids, [], true, false), default)));
        Assert.All(await fixture.MessageRows(), x => Assert.Null(x.ReadAt));
        // Re-enter work, then prove both membership deletion and message reading roll back after the stored procedures ran.
        await store.ApplyBatchAsync(new(fixture.Owner, ids, [new(new(fixture.Owner), true)]), default);
        var end = new WorkBatchRequest(fixture.Owner, ids, [], true, true);
        await Assert.ThrowsAsync<DocumentWorkException>(() => new SqlWorkBatchStore(new AfterWrite(fixture.Commands, "RAISERROR('Synthetic post-read failure',16,1);")).ApplyBatchAsync(end, default));
        Assert.All(await fixture.MessageRows(), x => Assert.Null(x.ReadAt));
        Assert.All((await store.ReadBatchAsync(fixture.Owner, ids, default))!.Documents, x => Assert.Single(x.Placements));
        Assert.Equal((0, 2, 1), Counts(await store.ApplyBatchAsync(end, default)));
        var messages = await fixture.MessageRows();
        Assert.Equal(2, messages.Count(x => x.ReadAt.HasValue));
        Assert.All(messages.Where(x => x.DocumentId != ids[0] || x.EmployeeId != fixture.Owner || x.ParentId.HasValue), x => Assert.Null(x.ReadAt));
        Assert.All((await store.ReadBatchAsync(fixture.Owner, ids, default))!.Documents, x => Assert.Empty(x.Placements));
        Assert.Empty((await store.ReadBatchAsync(fixture.Owner, ids, default))!.UnreadDocumentIds);
        Assert.Equal(3, (await db.QueryAsync<int>("Test.BatchArchive", """
            SELECT КодДокумента
            FROM dbo.Документы
            WHERE Описание = @Marker
            """, new { fixture.Marker }, default)).Count);
    }
    private static (int, int, int) Counts(WorkBatchReceipt? receipt) => (receipt!.Added, receipt.Removed, receipt.ReadDocuments);
    [SqlStandFact]
    public async Task PostReadFailureCancellationTimeoutAndLostActivityOwnershipPreserveExactState()
    {
        await using var f = await Fixture.Create(); await f.SeedMessages(); var ids = f.Ids.Take(2).ToArray();
        var store = new SqlWorkBatchStore(f.Commands);
        await store.ApplyBatchAsync(new(f.Owner, ids, [new(new(f.Owner), true)]), default);
        var before = await SqlFixtureSnapshot.ReadAsync(f.Db);
        Assert.Single(await f.Db.QueryAsync<DateTime>("Test.PopulatedActivity", """
            SELECT Когда
            FROM dbo.ПоследняяАктивностьСотрудника
            WHERE КодСотрудника = @Owner
            """, new { f.Owner }, default));
        var end = new WorkBatchRequest(f.Owner, ids, [], true, true);
        await Assert.ThrowsAsync<DocumentWorkException>(() => new SqlWorkBatchStore(new AfterWrite(f.Commands, "RAISERROR('Synthetic post-read failure',16,1);")).ApplyBatchAsync(end, default));
        Assert.Equal(before, await SqlFixtureSnapshot.ReadAsync(f.Db));
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new SqlWorkBatchStore(new AfterWrite(f.Commands, "WAITFOR DELAY '00:00:05';")).ApplyBatchAsync(end, cancel.Token));
        Assert.Equal(before, await SqlFixtureSnapshot.ReadAsync(f.Db));
        var timeout = new ActivityPreservingExecutor(Executor(1));
        await Assert.ThrowsAsync<DocumentWorkException>(() => new SqlWorkBatchStore(new AfterWrite(timeout, "WAITFOR DELAY '00:00:05';")).ApplyBatchAsync(end, default));
        Assert.Equal(before, await SqlFixtureSnapshot.ReadAsync(f.Db));
        // Simulate losing the locked owned row inside this transaction; protection refuses and the real executor rolls back.
        await Assert.ThrowsAsync<DocumentWorkException>(() => new SqlWorkBatchStore(new AfterWrite(f.Commands, """
            DELETE dbo.ПоследняяАктивностьСотрудника
            WHERE КодСотрудника = (
                SELECT КодСотрудника
                FROM Инвентаризация.dbo.Сотрудники
                WHERE SID = SUSER_SID ());
            """)).ApplyBatchAsync(end, default));
        Assert.Equal(before, await SqlFixtureSnapshot.ReadAsync(f.Db));
    }
    [SqlStandFact]
    public async Task PartialFixtureSetupFailureAndCancellationRestoreExactPopulatedBaseline()
    {
        var db = Executor(); await Guard(db); var before = await SqlFixtureSnapshot.ReadAsync(db); var tree = await ReadTree(db);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Fixture.Create(() => throw new InvalidOperationException("Synthetic setup failure")));
        Assert.Equal(before, await SqlFixtureSnapshot.ReadAsync(db)); Assert.Equal(tree, await ReadTree(db));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Fixture.Create(() => Task.FromCanceled(new CancellationToken(true))));
        Assert.Equal(before, await SqlFixtureSnapshot.ReadAsync(db)); Assert.Equal(tree, await ReadTree(db));
        await using (var uncertain = await Fixture.Create()) uncertain.Ids.Clear();
        Assert.Equal(before, await SqlFixtureSnapshot.ReadAsync(db)); Assert.Equal(tree, await ReadTree(db));
    }
    internal sealed class Fixture : IAsyncDisposable
    {
        internal readonly SqlDatabaseExecutor Db = Executor(); internal int Owner; internal WorkFolderKey Folder = null!;
        internal readonly string Marker = "DV-BATCH-" + Guid.NewGuid().ToString("N"); internal readonly List<int> Ids = [];
        internal ITransactionalDatabaseExecutor Commands => new ActivityPreservingExecutor(Db);
        private IReadOnlyList<TreeRow> original = [];
        private SqlFixtureSnapshot baseline = null!;
        internal static async Task<Fixture> Create(Func<Task>? faultAfterFirstDocument = null)
        {
            var f = new Fixture(); f.Owner = await Guard(f.Db); f.original = await ReadTree(f.Db);
            f.baseline = await SqlFixtureSnapshot.ReadAsync(f.Db);
            try
            {
                f.Folder = (await new SqlFolderWriter(f.Db).CreateAsync(new(f.Owner), f.Marker, default))!.Key;
                for (int i = 0; i < 3; i++)
                {
                    f.Ids.Add(await CreateDocument(f.Db, f.Marker));
                    if (i == 0 && faultAfterFirstDocument is not null) await faultAfterFirstDocument();
                }
                return f;
            }
            catch (Exception setupError)
            {
                try { await f.DisposeAsync(); }
                catch (Exception cleanupError) { throw new AggregateException("Fixture setup and cleanup failed", setupError, cleanupError); }
                throw;
            }
        }
        internal async Task SeedMessages()
        {
            await Db.WriteAsync<int>("Test.BatchMessages", """
                DECLARE @A int,
                @B int,
                @C int,
                @D int;
                INSERT dbo.Сообщения (Сообщение, КодДокумента, КодСотрудникаОтправителя, Отправитель) VALUES (@Marker, @Doc, @Owner,
                    'test');
                SET @A = CONVERT (int, SCOPE_IDENTITY ());
                INSERT dbo.Сообщения (Сообщение, КодДокумента, КодСотрудникаОтправителя, Отправитель) VALUES (@Marker, @Other, @Owner,
                    'test');
                SET @B = CONVERT (int, SCOPE_IDENTITY ());
                INSERT dbo.Сообщения (Сообщение, КодДокумента, КодСотрудникаОтправителя, Отправитель) VALUES (@Marker, @Doc, @Owner,
                    'test');
                SET @C = CONVERT (int, SCOPE_IDENTITY ());
                INSERT dbo.Сообщения (Сообщение, КодДокумента, КодСотрудникаОтправителя, Отправитель) VALUES (@Marker, @Doc, @Owner,
                    'test');
                SET @D = CONVERT (int, SCOPE_IDENTITY ());
                INSERT dbo.ПолучателиСообщений (КодСообщения, КодСотрудникаПолучателя, КодСообщенияОсновного) VALUES (@A, @Owner,
                    NULL),
                (@B, @Owner, NULL),
                (@C, @Owner, NULL),
                (@D, @Owner, @A),
                (@A, @Owner + 1, NULL);
                SELECT 1;
                """, new { Marker, Owner, Doc = Ids[0], Other = Ids[2] }, default);
        }
        internal Task<IReadOnlyList<MessageRow>> MessageRows() => Db.QueryAsync<MessageRow>("Test.BatchMessageState", """
            SELECT s.КодДокумента AS DocumentId,
            p.КодСотрудникаПолучателя AS EmployeeId,
            p.КодСообщенияОсновного AS ParentId,
            p.Прочитано AS ReadAt
            FROM dbo.ПолучателиСообщений p
            JOIN dbo.Сообщения s ON s.КодСообщения = p.КодСообщения
            WHERE s.Сообщение = @Marker
            ORDER BY s.КодСообщения,
            p.КодСотрудникаПолучателя;
            """, new { Marker }, default);
        public async ValueTask DisposeAsync()
        {
            // Observe exact owned markers if a committed creation's returned ID was lost; never repeat creation.
            var observed = await Db.QueryAsync<int>("Test.BatchOwnedDocuments", """
                SELECT TOP (4) КодДокумента
                FROM dbo.Документы
                WHERE Описание = @Marker
                AND НомерДокумента = @Marker
                AND Сохранил = @Owner
                ORDER BY КодДокумента;
                """, new { Marker, Owner }, default);
            Assert.True(observed.Count <= 3, "Fixture refuses an expanded owned-document set");
            foreach (int id in Ids.Concat(observed).Distinct())
            {
                await Db.WriteAsync<int>("Test.BatchMessageCleanup", """
                    DELETE p
                    FROM dbo.ПолучателиСообщений p
                    JOIN dbo.Сообщения s ON s.КодСообщения = p.КодСообщения
                    JOIN dbo.Документы d ON d.КодДокумента = s.КодДокумента
                    WHERE d.КодДокумента = @Id
                    AND d.Описание = @Marker
                    AND d.Сохранил = @Owner
                    AND s.Сообщение = @Marker;
                    SELECT 1;
                    """, new { Id = id, Marker, Owner }, default);
                await CleanupDocument(Db, id, Owner, Marker);
            }
            await Cleanup(Db, Owner, Marker); await Guard(Db); Assert.Equal(original, await ReadTree(Db));
            Assert.Equal(baseline, await SqlFixtureSnapshot.ReadAsync(Db));
        }
    }
    internal sealed record MessageRow(int DocumentId, int EmployeeId, int? ParentId, DateTime? ReadAt);
    private sealed class AfterWrite(ITransactionalDatabaseExecutor inner, string suffix) : ITransactionalDatabaseExecutor
    {
        public Task<IReadOnlyList<T>> QueryAsync<T>(string name, string sql, object? p, CancellationToken ct, CommandType type = CommandType.Text) => inner.QueryAsync<T>(name, sql, p, ct, type);
        public Task<IReadOnlyList<T>> WriteAsync<T>(string name, string sql, object? p, CancellationToken ct, CommandType type = CommandType.Text) => inner.WriteAsync<T>(name, sql + "\n" + suffix, p, ct, type);
    }
}
