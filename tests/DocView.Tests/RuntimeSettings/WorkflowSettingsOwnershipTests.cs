using DocView.Application;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests.RuntimeSettings;

public sealed class WorkflowSettingsOwnershipTests
{
    [Fact]
    public async Task UnconfirmedSaveBlocksRetryUntilExplicitReadAndNoOpDoesNotWrite()
    {
        var store=new Store(); await using var model=new WorkflowSettingsViewModel(store,NullLogger.Instance);
        await model.ReloadAsync(); var original=model.Current!;
        Assert.True(await model.SaveAsync(original));Assert.Equal(0,store.Writes);
        store.Throw=true; Assert.False(await model.SaveAsync(original with{BarcodeMultipleDocuments=false}));
        Assert.True(model.RequiresReload);Assert.Equal(original,model.Current);
        Assert.False(await model.SaveAsync(original with{PersonPrinter="fixture"}));Assert.Equal(1,store.Writes);
        store.Throw=false;await model.ReloadAsync();Assert.False(model.RequiresReload);
        Assert.True(await model.SaveAsync(original with{PersonPrinter="fixture"}));Assert.Equal(2,store.Writes);
    }
    [Fact]
    public async Task ShutdownCancelsButJoinsObservedConfirmedSaveWithoutPublishingClosedSnapshot()
    {
        var store=new Store{Hold=true};var model=new WorkflowSettingsViewModel(store,NullLogger.Instance);await model.ReloadAsync();
        int changes=0;model.Changed+=(_,_)=>changes++;
        var saving=model.SaveAsync(model.Current! with{PersonPrinter="fixture"});await store.Started.Task.WaitAsync(TimeSpan.FromSeconds(2));
        var closing=model.DisposeAsync().AsTask();Assert.False(closing.IsCompleted);Assert.True(store.Token.IsCancellationRequested);
        store.Release.SetResult(true);Assert.True(await saving);await closing;Assert.Equal(0,changes);Assert.Equal("",model.Current!.PersonPrinter);
    }
    private sealed class Store:IWorkflowPreferenceStore
    {
        internal bool Throw,Hold;internal int Writes;internal CancellationToken Token;
        internal TaskCompletionSource Started=new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource<bool> Release=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<WorkflowPreferences> ReadAsync(CancellationToken token)=>Task.FromResult(new WorkflowPreferences());
        public Task<bool> SaveAsync(WorkflowPreferences original,WorkflowPreferences next,CancellationToken token)
        { Writes++;Token=token;Started.TrySetResult(); if(Throw)throw new IOException("controlled uncertain failure");return Hold?Release.Task:Task.FromResult(true); }
    }
}
