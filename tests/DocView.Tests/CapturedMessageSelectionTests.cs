using System.Data;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Persistence.SqlServer;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class CapturedMessageSelectionTests
{
    public static TheoryData<DocumentReadContext> Contexts => new()
    {
        new WorkDocumentContext(new(2, 20)), new FoundDocumentContext(1),
        new CatalogDocumentContext(CatalogPath.Parse("|"), new(null, CatalogGrouping.None)),
        new DocumentNodeContext(1001), new SharedDocumentContext(new(2, 20))
    };

    [Theory, MemberData(nameof(Contexts))]
    public async Task ActualSourceIsRecheckedAndSendDoesNotAcquireWorkMembership(DocumentReadContext origin)
    {
        var fixture = new Fixture(); var ids = new[] { 1002, 1001 };
        var capture = new CapturedMessageDocumentSelection(origin, 1, ids); ids[0] = 999;
        await using var model = Model(capture, fixture);
        await model.LoadAsync(); Assert.True(model.CanEdit); Assert.False(model.CanRemoveWork);
        model.CommonText = "synthetic"; model.CheckAll(true);
        await model.SendAsync(true); Assert.Null(model.Result); Assert.Empty(fixture.Writes);
        await model.SendAsync(false); Assert.Equal(MessageSendStatus.Completed, model.Result!.Status);
        Assert.Equal(new[] { 1002, 1001 }, fixture.Writes.Select(row => row.DocumentId));
        Assert.All(fixture.Writes, row => Assert.Equal(1, row.ActorId));
        Assert.All(fixture.Reads, row => Assert.Same(origin, row.Context));
        await model.SendAsync(false); Assert.Equal(2, fixture.Writes.Count);
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task ActorChangeOrSourceRevocationBeforeSendNeverWrites(bool actorChange)
    {
        var fixture = new Fixture(); await using var model = Model(new(new FoundDocumentContext(1), 1, [1001]), fixture);
        await model.LoadAsync(); model.CommonText = "synthetic"; model.CheckAll(true);
        if (actorChange) fixture.Actor = 2; else fixture.Revoked = true;
        await model.SendAsync(false); Assert.Empty(fixture.Writes); Assert.Null(model.Result); Assert.False(model.RequiresOwnerRefresh);
    }

    [Fact]
    public async Task UnknownDispatchKeepsCommittedReceiptAndBlocksResend()
    {
        var fixture = new Fixture { LoseDispatch = true };
        await using var model = Model(new(new DocumentNodeContext(1001), 1, [1001]), fixture);
        await model.LoadAsync(); model.CommonText = "synthetic"; model.CheckAll(true);
        await model.SendAsync(false); Assert.Single(model.Result!.Prepared); Assert.True(model.RequiresReconciliation);
        await model.SendAsync(false); Assert.Single(fixture.Writes); Assert.Equal(1, fixture.Dispatches);
    }

    [Fact]
    public void CapturedOrderAndActingForNeverChangeSenderOrInventRemovalAuthority()
    {
        var work = new WorkDocumentContext(new(2, 20));
        var capture = new CapturedMessageDocumentSelection(work, 1, [1001], true);
        Assert.Equal(1, capture.ActorId); Assert.Equal(2, capture.ActingForEmployeeId); Assert.Equal(work.Folder, capture.RemovalSource);
        Assert.Throws<ArgumentException>(() => new CapturedMessageDocumentSelection(new FoundDocumentContext(1), 1, [1001], true));
        Assert.Throws<ArgumentException>(() => new CapturedMessageDocumentSelection(work, 1, Enumerable.Range(1, 101)));
        Assert.Throws<ArgumentException>(() => new CapturedMessageDocumentSelection(work, 1, [1001, 1001]));
        Assert.Throws<ArgumentException>(() => new CapturedMessageDocumentSelection(new UnsupportedContext(), 1, [1001]));
    }

    [Fact]
    public async Task LaunchDraftResolvesOnlyCapturedEmployeePagesAndDoesNotSend()
    {
        var fixture = new Fixture(); var pages = new List<int[]>();
        await using var model = Model(new(new DocumentNodeContext(1001), 1, [1001]), fixture, (ids, _) =>
        {
            pages.Add(ids.ToArray()); return Task.FromResult<IReadOnlyList<LookupEntry>>(ids.Select(id => new LookupEntry(id, "Synthetic")).ToArray());
        });
        model.ConfigureLaunchDraft(new(1001, "synthetic draft", [.. Enumerable.Range(1, 201)], CheckAll: true));
        await model.LoadAsync(); Assert.True(model.CanEdit); Assert.Equal(new[] { 100, 100, 1 }, pages.Select(page => page.Length));
        Assert.Equal("synthetic draft", model.CommonText); Assert.Equal(201, model.Recipients.Count);
        Assert.False(model.Recipients.Single(row => row.Id == 1).Common); Assert.Empty(fixture.Writes);
    }

    [Fact]
    public async Task MissingLaunchEmployeeRefusesDraftInsteadOfFabricatingAnEligibleRecipient()
    {
        var fixture = new Fixture(); await using var model = Model(new(new DocumentNodeContext(1001), 1, [1001]), fixture,
            (_, _) => Task.FromResult<IReadOnlyList<LookupEntry>>([]));
        model.ConfigureLaunchDraft(new(1001, "synthetic", [99])); await model.LoadAsync();
        Assert.False(model.CanEdit); await model.SendAsync(false); Assert.Empty(fixture.Writes);
    }

    [Fact]
    public async Task NativePrepareKeepsOriginalWritesAndChecksCapturedActorAgainstActualSid()
    {
        var database = new Database(); var fixture = new Fixture(); var native = new SqlMessageSendStore(database, fixture);
        var plan = MessageSendPlan.Create([1001], "synthetic", [new(2, true)]);
        await native.PrepareAsync(plan.Messages[0] with { ActorId = 7 }, default);
        Assert.Equal(7, database.Parameters!.GetType().GetProperty("ActorId")!.GetValue(database.Parameters));
        SqlTokenAssert.Contains("@ActorId<>@Current", database.Sql); SqlTokenAssert.Contains("SID=SUSER_SID()", database.Sql);
        SqlTokenAssert.Contains("INSERT dbo.Сообщения(", database.Sql); SqlTokenAssert.DoesNotContain("INSERT dbo.Работа", database.Sql);
        SqlTokenAssert.DoesNotContain("UPDATE dbo.Документы", database.Sql);
    }

    private static MessageSendViewModel Model(CapturedMessageDocumentSelection selection, Fixture fixture,
        Func<IReadOnlyList<int>, CancellationToken, Task<IReadOnlyList<LookupEntry>>>? employees = null)
    {
        var compose = new MessageComposeService(fixture);
        return new(selection, new(compose, fixture.Read), compose,
            new(fixture, new(new SimulatedArchiveReader(), NullLogger<WorkBatchService>.Instance), NullLogger<MessageSendService>.Instance),
            new(new SimulatedMailingListStore(), NullLogger<MailingListService>.Instance), employees);
    }
    private sealed record UnsupportedContext : DocumentReadContext;
    private sealed class Fixture : IMessageComposeReader, IMessageSendStore, IMessageDispatcher
    {
        internal int Actor = 1, Dispatches; internal bool Revoked, LoseDispatch;
        internal readonly List<MessageSubmission> Writes = [];
        internal readonly List<(DocumentReadContext Context, int Id)> Reads = [];
        public Task<MessageComposeContext?> LoadAsync(IReadOnlyList<int> documents, CancellationToken token) =>
            Task.FromResult<MessageComposeContext?>(new(Actor, [new(1, "Self"), new(2, "Synthetic recipient")]));
        internal Task<DocumentDetails?> Read(DocumentReadContext origin, int id, CancellationToken token)
        {
            Reads.Add((origin, id)); return Task.FromResult<DocumentDetails?>(Revoked ? null : new(id, "Synthetic", "PDF", "", null, "", 0, null, default, default));
        }
        public Task<MessageQueuedReceipt?> PrepareAsync(MessageSubmission submission, CancellationToken token)
        { Writes.Add(submission); return Task.FromResult<MessageQueuedReceipt?>(new(Writes.Count, submission.DocumentId)); }
        public Task<bool> DispatchAsync(MessageQueuedReceipt receipt, CancellationToken token)
        { Dispatches++; if (LoseDispatch) throw new MessageSendException("synthetic"); return Task.FromResult(true); }
    }
    private sealed class Database : ITransactionalDatabaseExecutor
    {
        internal string Sql = ""; internal object? Parameters;
        public Task<IReadOnlyList<T>> QueryAsync<T>(string operationName, string sql, object? parameters, CancellationToken token, CommandType type = CommandType.Text) => throw new InvalidOperationException();
        public Task<IReadOnlyList<T>> WriteAsync<T>(string operationName, string sql, object? parameters, CancellationToken token, CommandType type = CommandType.Text)
        { Sql = sql; Parameters = parameters; return Task.FromResult<IReadOnlyList<T>>([]); }
    }
}
