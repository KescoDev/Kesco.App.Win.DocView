using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Tests;

public sealed class ScannerWatch57Tests
{
    [Fact]
    public async Task DeepInvalidationsCoalesceToTheirParentAndDisposeDrainsWithoutOpeningPixels()
    {
        string root = Path.Combine(Path.GetTempPath(),"scanner-watch-fixture");
        var source = new Source(); var received = new ConcurrentQueue<string>();
        var complete = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var owner = new ScannerTreeWatchSession(root,source);
        source.Send(new(IncomingChangeKind.Changed,Path.Combine("child","one.tif")));
        source.Send(new(IncomingChangeKind.Removed,Path.Combine("child","deep","two.pdf")));
        owner.Start((path,_)=>{received.Enqueue(path);complete.TrySetResult();return Task.CompletedTask;});
        await complete.Task.WaitAsync(TimeSpan.FromSeconds(3));
        await owner.DisposeAsync();
        Assert.Equal(Path.Combine(root,"child"),Assert.Single(received)); Assert.True(source.Disposed);
    }
    [Fact]
    public async Task OverflowRequiresRootRescanAndEscapingNamesNeverBecomeReadTargets()
    {
        string root = Path.Combine(Path.GetTempPath(),"scanner-watch-fixture");
        var source = new Source(); var received = new ConcurrentQueue<string>();
        var complete = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var owner = new ScannerTreeWatchSession(root,source);
        source.Send(new(IncomingChangeKind.Changed,Path.Combine("..","escape.tif")));
        for(int i=0;i<600;i++)source.Send(new(IncomingChangeKind.Changed,Path.Combine("child"+i,"page.tif")));
        await source.AllRead.Task.WaitAsync(TimeSpan.FromSeconds(3));
        owner.Start((path,_)=>{received.Enqueue(path);complete.TrySetResult();return Task.CompletedTask;});
        await complete.Task.WaitAsync(TimeSpan.FromSeconds(3));await owner.DisposeAsync();
        Assert.Equal(root,Assert.Single(received));Assert.True(source.Disposed);
    }
    private sealed class Source:IIncomingFileSource
    {
        private readonly Channel<IncomingFileChange> changes=Channel.CreateUnbounded<IncomingFileChange>();
        internal readonly TaskCompletionSource AllRead=new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal bool Disposed;
        internal void Send(IncomingFileChange change)=>changes.Writer.TryWrite(change);
        public ValueTask<IncomingFilePage> ListAsync(string? cursor,CancellationToken token)=>throw new InvalidOperationException("Watch only.");
        public ValueTask<IIncomingFileRead> OpenReadyAsync(IncomingFile file,CancellationToken token)=>throw new InvalidOperationException("No pixels.");
        public async IAsyncEnumerable<IncomingFileChange> ChangesAsync([EnumeratorCancellation]CancellationToken token)
        { int read=0;await foreach(var change in changes.Reader.ReadAllAsync(token)){yield return change;if(++read==601)AllRead.TrySetResult();} }
        public ValueTask DisposeAsync(){Disposed=true;return ValueTask.CompletedTask;}
    }
}
