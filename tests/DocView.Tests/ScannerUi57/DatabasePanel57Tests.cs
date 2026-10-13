using System.Collections.Concurrent;
using DocView.Application;

namespace DocView.Tests;

[Collection("Database activity")]
public sealed class DatabasePanel57Tests
{
    [Fact]
    public async Task ParallelPanelScopesRetainTheirEntryOwnerThroughReleaseAndBackgroundHasNone()
    {
        var changes=new ConcurrentQueue<DatabaseActivityChange>();
        using var observation=DatabaseActivity.ObserveChanges(change=>{changes.Enqueue(change);return Task.CompletedTask;});
        Guid first=Guid.NewGuid(),second=Guid.NewGuid(); IDisposable a,b;
        using(DatabaseActivity.RoutePanel(first)) a=await DatabaseActivity.EnterAsync();
        using(DatabaseActivity.RoutePanel(second)) b=await DatabaseActivity.EnterAsync();
        Assert.Null(DatabaseActivity.CurrentPanelOwner); Assert.Equal(2,DatabaseActivity.ActiveCount);
        a.Dispose();a.Dispose();Assert.Equal(1,DatabaseActivity.ActiveCount);b.Dispose();
        using(var background=await DatabaseActivity.EnterAsync()) Assert.Null(changes.Last().PanelOwner);
        var events=changes.ToArray(); Assert.Equal(first,events[0].PanelOwner);Assert.Equal(second,events[1].PanelOwner);
        Assert.Equal(first,events[2].PanelOwner);Assert.Equal(second,events[3].PanelOwner);Assert.Equal(0,DatabaseActivity.ActiveCount);
    }
    [Fact]
    public async Task ProducerRoutingSurvivesAwaitAndOldBindingCannotRemoveNewPanel()
    {
        object producer=new();Guid old=Guid.NewGuid(),current=Guid.NewGuid();
        var previous=DatabaseActivity.BindPanel(producer,"Content",old);
        using var binding=DatabaseActivity.BindPanel(producer,"Content",current);previous.Dispose();
        using(DatabaseActivity.RoutePanel(producer,"Content"))
        {
            await Task.Yield();Assert.Equal(current,DatabaseActivity.CurrentPanelOwner);
            using(DatabaseActivity.RoutePanel(producer,"Thumbnails")) Assert.Null(DatabaseActivity.CurrentPanelOwner);
            Assert.Equal(current,DatabaseActivity.CurrentPanelOwner);
        }
        Assert.Null(DatabaseActivity.CurrentPanelOwner);
    }
}
