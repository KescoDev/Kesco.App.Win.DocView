using DocView.Application;
using DocView.Domain;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>DIV-001 regression and legacy send transaction/order contract, independent of SQL and WPF.</summary>
public sealed class MessageSendTests
{
    [Theory]
    [InlineData("")][InlineData(" ")][InlineData("\t\r\n")][InlineData("\u00a0")]
    public async Task EmptyNormalizedSendAndDeleteNeverCallsAnyWriter(string body)
    {
        var store=new Store();var work=new SimulatedArchiveReader();var service=Service(store,work);
        await Assert.ThrowsAsync<ArgumentException>(()=>service.SendAsync(new(1),[1001],body,[new(2,true," \t")],true,default));
        Assert.Empty(store.Calls);Assert.Equal(2,(await work.ReadAsync(1001,1,default))!.Placements.Count);
    }
    [Fact]
    public void TextWithoutRecipientIsRejectedButPersonalMessageAllowsEmptyCommon()
    {
        Assert.Throws<ArgumentException>(()=>MessageSendPlan.Create([1001],"message",[new(2,false)]));
        var plan=MessageSendPlan.Create([1001]," \t",[new(2,false," personal ")]);
        var message=Assert.Single(plan.Messages);Assert.True(message.Personal);Assert.Equal("personal",message.Body);Assert.Equal([2],message.RecipientIds);
    }
    [Fact]
    public void CapturesDraftAndPreservesPersonalBeforeCommonAndDocumentOrder()
    {
        int[] ids=[1002,1001];MessageRecipientDraft[] recipients=[new(3,true),new(2,true)];
        var plan=MessageSendPlan.Create(ids," common ",recipients);ids[0]=2001;recipients[0]=new(1,false);
        Assert.Equal(new[]{1002,1001},plan.Messages.Select(x=>x.DocumentId));
        Assert.All(plan.Messages,m=>{Assert.Equal("common",m.Body);Assert.Equal(new[]{3,2},m.RecipientIds);});
        plan=MessageSendPlan.Create([1001],"common",[new(3,true,"three"),new(2,false,"two")]);
        Assert.Equal(new[]{true,true,false},plan.Messages.Select(x=>x.Personal));
        Assert.Equal(new[]{"three","two","common"},plan.Messages.Select(x=>x.Body));
    }
    [Fact]
    public void RejectsInvalidAndOversizedDraftBeforeAnySideEffect()
    {
        Assert.Throws<ArgumentException>(()=>MessageSendPlan.Create([1001,1001],"x",[new(2,true)]));
        Assert.Throws<ArgumentException>(()=>MessageSendPlan.Create([1001],"x",[new(2,true),new(2,false)]));
        Assert.Throws<ArgumentException>(()=>MessageSendPlan.Create([1001,1002],"x",[new(2,true,"personal")]));
        Assert.Throws<ArgumentException>(()=>MessageSendPlan.Create([1001],new string('x',1001),[new(2,true)]));
        Assert.Throws<ArgumentException>(()=>MessageSendPlan.Create(Enumerable.Range(1,101).ToArray(),"x",[new(2,true)]));
        Assert.Throws<ArgumentException>(()=>MessageSendPlan.Create(Enumerable.Range(1,100).ToArray(),"x",Enumerable.Range(1,101).Select(id=>new MessageRecipientDraft(id,true)).ToArray()));
    }
    [Theory][InlineData(false)][InlineData(true)]
    public async Task SuccessfulSendThenRemoveUsesCapturedFolderOrAllRootPlacements(bool root)
    {
        var store=new Store();var work=new SimulatedArchiveReader();var service=Service(store,work);
        var result=await service.SendAsync(new(1,root?null:10),[1002,1001]," common ",[new(2,true)],true,default);
        Assert.Equal(MessageSendStatus.Completed,result.Status);Assert.Equal(2,result.Dispatched);Assert.Equal(2,result.Prepared.Count);
        Assert.Equal(new[]{"prepare:1002","dispatch:1","prepare:1001","dispatch:2"},store.Calls);
        Assert.Equal(root?4:2,result.WorkRemoval!.Removed);
        Assert.All((await work.ReadBatchAsync(1,[1001,1002],default))!.Documents,d=>Assert.Equal(root?0:1,d.Placements.Count));
    }
    [Theory][InlineData(false)][InlineData(true)]
    public async Task FirstFailureStopsSubsequentMessagesAndRemovalAndKeepsKnownCommits(bool dispatchFailure)
    {
        var store=new Store{FailPrepare=dispatchFailure?0:2,FailDispatch=dispatchFailure?1:0};var work=new SimulatedArchiveReader();
        var result=await Service(store,work).SendAsync(new(1),[1001,1002],"body",[new(2,true)],true,default);
        Assert.Equal(MessageSendStatus.Failed,result.Status);Assert.Single(result.Prepared);
        Assert.Equal(dispatchFailure?0:1,result.Dispatched);Assert.Null(result.WorkRemoval);
        Assert.Equal(dispatchFailure?2:3,store.Calls.Count);Assert.Equal(2,(await work.ReadAsync(1001,1,default))!.Placements.Count);
    }
    [Fact]
    public async Task LatePrepareCancellationKeepsReceiptAndDoesNotDispatchOrDelete()
    {
        using var cancel=new CancellationTokenSource();var store=new Store{AfterPrepare=()=>cancel.Cancel()};var work=new SimulatedArchiveReader();
        var result=await Service(store,work).SendAsync(new(1),[1001],"body",[new(2,true)],true,cancel.Token);
        Assert.Equal(MessageSendStatus.Cancelled,result.Status);Assert.Single(result.Prepared);Assert.Single(store.Calls);Assert.Null(result.WorkRemoval);
        Assert.Equal(2,(await work.ReadAsync(1001,1,default))!.Placements.Count);
    }
    [Fact]
    public async Task PreCancellationAndDeadlineNeverContinueOrRetry()
    {
        var store=new Store{Wait=true};var work=new SimulatedArchiveReader();var service=Service(store,work,TimeSpan.FromMilliseconds(25));
        Assert.Equal(MessageSendStatus.Cancelled,(await service.SendAsync(new(1),[1001],"body",[new(2,true)],true,new(true))).Status);
        Assert.Empty(store.Calls);
        Assert.Equal(MessageSendStatus.TimedOut,(await service.SendAsync(new(1),[1001],"body",[new(2,true)],true,default)).Status);
        Assert.Single(store.Calls);Assert.True(store.Token.IsCancellationRequested);
    }
    [Fact]
    public async Task RevokedWorkContextAfterSuccessfulSendDoesNotLoseCommittedMessageIdentities()
    {
        var store=new Store();var work=new SimulatedArchiveReader();
        var result=await Service(store,work).SendAsync(new(2),[1001],"body",[new(2,true)],true,default);
        Assert.Equal(MessageSendStatus.Unavailable,result.Status);Assert.Single(result.Prepared);Assert.Equal(1,result.Dispatched);Assert.Null(result.WorkRemoval);
    }
    [Theory][InlineData(false)][InlineData(true)]
    public async Task UnavailablePrepareOrDispatchStopsWithoutWorkRemoval(bool dispatch)
    {
        var store=new Store{UnavailablePrepare=!dispatch,UnavailableDispatch=dispatch};var work=new SimulatedArchiveReader();
        var result=await Service(store,work).SendAsync(new(1),[1001,1002],"body",[new(2,true)],true,default);
        Assert.Equal(MessageSendStatus.Unavailable,result.Status);Assert.Equal(dispatch?1:0,result.Prepared.Count);
        Assert.Equal(0,result.Dispatched);Assert.Null(result.WorkRemoval);Assert.Equal(dispatch?2:1,store.Calls.Count);
        Assert.Equal(2,(await work.ReadAsync(1001,1,default))!.Placements.Count);
    }
    private static MessageSendService Service(Store store,SimulatedArchiveReader work,TimeSpan? timeout=null)=>
        new(store,new(work,NullLogger<WorkBatchService>.Instance),NullLogger<MessageSendService>.Instance,timeout);
    private sealed class Store:IMessageSendStore
    {
        internal readonly List<string> Calls=[];internal int FailPrepare,FailDispatch;internal Action? AfterPrepare;internal bool Wait,UnavailablePrepare,UnavailableDispatch;internal CancellationToken Token;private int id;
        public async Task<MessageQueuedReceipt?> PrepareAsync(MessageSubmission message,CancellationToken token)
        {
            Calls.Add($"prepare:{message.DocumentId}");Token=token;
            if(UnavailablePrepare)return null;
            if(Wait)await Task.Delay(Timeout.Infinite,token);
            if(++id==FailPrepare)throw new MessageSendException("synthetic");
            AfterPrepare?.Invoke();return new(id,message.DocumentId);
        }
        public Task<bool> DispatchAsync(MessageQueuedReceipt receipt,CancellationToken token)
        {Calls.Add($"dispatch:{receipt.MessageId}");if(receipt.MessageId==FailDispatch)throw new MessageSendException("synthetic");return Task.FromResult(!UnavailableDispatch);}
    }
}
