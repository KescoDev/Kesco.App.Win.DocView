using System.Data;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Persistence.SqlServer;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace DocView.Tests;

public sealed class MessageQueueDispatchParityTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task F7CommitsRecipientQueueBeforeCallingDocumentsProcedure(bool dispatchFails)
    {
        var db = new Database { FailDispatch = dispatchFails };
        var archive = new SimulatedArchiveReader(); var compose = new SimulatedMessageSendStore(archive, archive);
        var store = new SqlMessageSendStore(db, new SqlMessageDispatcher(db));
        var send = new MessageSendService(store, new(archive, NullLogger<WorkBatchService>.Instance), NullLogger<MessageSendService>.Instance);
        await using var model = new MessageSendViewModel(new(1), [1001], new(compose), send,
            new(new SimulatedMailingListStore(), NullLogger<MailingListService>.Instance));
        await model.LoadAsync(); await model.AddListAsync(1); model.CheckAll(true); model.CommonText = "queue regression";
        var pending = model.SendAsync(false);
        await db.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(new[] { "MessageSend.Prepare" }, db.Operations);
        Assert.False(pending.IsCompleted);
        db.Commit.SetResult(); await pending;
        Assert.Equal(new[] { "MessageSend.Prepare", "MessageSend.Dispatch" }, db.Operations);
        Assert.Single(model.Result!.Prepared); Assert.Equal(71, model.Result.Prepared[0].MessageId);
        Assert.Equal(dispatchFails ? MessageSendStatus.Failed : MessageSendStatus.Completed, model.Result.Status);
        Assert.Equal(dispatchFails ? 0 : 1, model.Result.Dispatched);
        await model.SendAsync(false); Assert.Equal(2, db.Operations.Count); // No duplicate queue insert after dispatcher failure.
    }

    private sealed class Database : ITransactionalDatabaseExecutor, INonTransactionalDatabaseExecutor
    {
        internal readonly List<string> Operations = [];
        internal readonly TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource Commit = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal bool FailDispatch;
        public Task<IReadOnlyList<T>> QueryAsync<T>(string operation, string sql, object? parameters, CancellationToken token, CommandType type = CommandType.Text) => throw new InvalidOperationException();
        public async Task<IReadOnlyList<T>> WriteAsync<T>(string operation, string sql, object? parameters, CancellationToken token, CommandType type = CommandType.Text)
        {
            Operations.Add(operation); Parse(sql);
            SqlTokenAssert.Contains("INSERT dbo.ПолучателиСообщенийНаОтправку", sql);
            SqlTokenAssert.Contains("INSERT dbo.Сообщения", sql);
            Assert.DoesNotContain("master", sql, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("sp_ОтправкаСообщения", sql);
            Entered.SetResult(); await Commit.Task.WaitAsync(token);
            return [(T)(object)new MessageQueuedReceipt(71, 1001)];
        }
        public Task<IReadOnlyList<T>> ExecuteNonAtomicAsync<T>(string operation, string sql, object? parameters, CancellationToken token, CommandType type = CommandType.Text)
        {
            Assert.True(Commit.Task.IsCompletedSuccessfully); Operations.Add(operation); Parse(sql);
            SqlTokenAssert.Contains("dbo.sp_ОтправкаСообщения", sql);
            Assert.DoesNotContain("master", sql, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(71, parameters!.GetType().GetProperty("MessageId")!.GetValue(parameters));
            if (FailDispatch) throw new MessageSendException("synthetic dispatcher failure");
            return Task.FromResult<IReadOnlyList<T>>([(T)(object)1]);
        }
        private static void Parse(string sql) { new TSql100Parser(true).Parse(new StringReader(sql), out var errors); Assert.Empty(errors); }
    }
}
