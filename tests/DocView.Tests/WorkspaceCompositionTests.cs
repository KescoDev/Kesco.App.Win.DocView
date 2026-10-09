using System.Collections;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Portable workspace display contracts: bounded page metadata, exact source tones and independently owned viewers.</summary>
public sealed class WorkspaceCompositionTests
{
    private static readonly DateTime Saved = new(2026, 10, 1, 12, 0, 0);
    private static DocumentMessage Message(bool read = false, int sender = 2, int minutes = 1) =>
        new(1, "Synthetic body", Saved.AddHours(3).AddMinutes(minutes), sender, "Synthetic sender", "Synthetic recipient", read);
    private sealed class Reader(Func<CancellationToken, Task<MessagePage?>> read) : IMessageReader
    {
        internal int Reads;
        public Task<MessagePage?> ReadAsync(WorkFolderKey folder, int id, PageRequest page, CancellationToken token)
        { Reads++; return read(token); }
    }
    private static MessageViewModel Model(Reader reader, Func<int>? offset = null) =>
        new(new MessageBrowser(reader, NullLogger<MessageBrowser>.Instance), offset ?? (() => 3));

    [Fact]
    public void PageChoicesSupportHugeDocumentsWithoutEagerAllocationAndRejectMutation()
    {
        var before = GC.GetAllocatedBytesForCurrentThread(); IList pages = new PreviewPageNumbers(int.MaxValue);
        Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 1024);
        Assert.Equal(int.MaxValue, pages.Count); Assert.Equal(int.MaxValue, pages[int.MaxValue - 1]);
        Assert.Equal(int.MaxValue - 1, pages.IndexOf(int.MaxValue)); Assert.False(pages.Contains("1"));
        var iterator = pages.GetEnumerator(); Assert.True(iterator.MoveNext()); Assert.Equal(1, iterator.Current);
        Assert.True(iterator.MoveNext()); Assert.Equal(2, iterator.Current);
        Assert.Throws<NotSupportedException>(() => pages.Add(1)); Assert.Throws<NotSupportedException>(() => pages[0] = 2);
        Assert.Throws<ArgumentOutOfRangeException>(() => new PreviewPageNumbers(-1));
        Assert.Empty(new PreviewPageNumbers(0).Cast<int>());
        Assert.Throws<ArgumentOutOfRangeException>(() => _ = pages[-1]);
        Assert.Throws<ArgumentOutOfRangeException>(() => _ = pages[int.MaxValue]);
    }

    [Theory]
    [InlineData(false, 1, 1, MessageDisplayTone.OwnUnread)]
    [InlineData(false, 2, 1, MessageDisplayTone.OtherUnread)]
    [InlineData(true, 1, 1, MessageDisplayTone.OwnRead)]
    [InlineData(true, 2, 1, MessageDisplayTone.OtherRead)]
    [InlineData(false, 1, 0, MessageDisplayTone.Older)]
    [InlineData(false, 2, 0, MessageDisplayTone.Older)]
    [InlineData(true, 1, -1, MessageDisplayTone.Older)]
    [InlineData(true, 2, -1, MessageDisplayTone.Older)]
    public void SourceColorMatrixUsesActualImageTimeAndReadActorFacts(bool read, int sender, int minutes, MessageDisplayTone expected) =>
        Assert.Equal(expected, MessageDisplay.Tone(Message(read, sender, minutes), 1, Saved, 3));

    [Theory]
    [InlineData(null, 2, 3)]
    [InlineData(0, 2, 3)]
    [InlineData(1, 0, 3)]
    [InlineData(1, 2, null)]
    [InlineData(1, 2, 15)]
    [InlineData(1, 2, -15)]
    public void MissingOrUntrustedFactsNeverInventAColor(int? actor, int sender, int? offset) =>
        Assert.Equal(MessageDisplayTone.Unavailable, MessageDisplay.Tone(Message(sender: sender), actor, Saved, offset));

    [Fact]
    public void MissingImageAndOverflowAreNeutral()
    {
        Assert.Equal(MessageDisplayTone.Unavailable, MessageDisplay.Tone(Message(), 1, null, 3));
        Assert.Equal(MessageDisplayTone.Unavailable, MessageDisplay.Tone(Message(), 1, default(DateTime), 3));
        Assert.Equal(MessageDisplayTone.Unavailable, MessageDisplay.Tone(Message(), 1, DateTime.MaxValue, 3));
    }

    [Fact]
    public async Task DisplayUpdatesPreserveSelectedRowAndNeverReadOrWriteAnotherPage()
    {
        var reader = new Reader(_ => Task.FromResult<MessagePage?>(new([Message()], false)));
        await using var model = Model(reader); var scope = new WorkDocumentContext(new(1));
        model.SetDisplayContext(1, scope, DocumentViewerContentTests.Image() with { SavedAt = Saved });
        await model.SelectContextAsync(scope, 1); var list = model.DisplayItems; var row = Assert.Single(list);
        Assert.Equal(MessageDisplayTone.OtherUnread, row.Tone); int changes = 0; row.PropertyChanged += (_, _) => changes++;
        model.SetDisplayContext(2, scope, DocumentViewerContentTests.Image() with { SavedAt = Saved });
        Assert.Same(list, model.DisplayItems); Assert.Same(row, Assert.Single(model.DisplayItems));
        Assert.Equal(MessageDisplayTone.OwnUnread, row.Tone); Assert.Equal(1, changes); Assert.Equal(1, reader.Reads);
        Assert.False(Assert.Single(model.Items).IsRead); Assert.DoesNotContain("Synthetic", row.ToString());
        model.SetDisplayContext(1, new WorkDocumentContext(new(2)), DocumentViewerContentTests.Image());
        Assert.Equal(MessageDisplayTone.Unavailable, row.Tone);
        model.SetDisplayContext(1, scope, DocumentViewerContentTests.Image(document: 2));
        Assert.Equal(MessageDisplayTone.Unavailable, row.Tone);
        model.SetDisplayContext(1, scope, null); Assert.Equal(MessageDisplayTone.Unavailable, row.Tone);
        model.Clear(); Assert.Empty(model.DisplayItems); Assert.Equal(1, reader.Reads);
    }

    [Fact]
    public async Task ClockChangeAndStaleCompletionCannotPublishTrustedColor()
    {
        int offset = 3;
        var release = new TaskCompletionSource<MessagePage?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var reader = new Reader(_ => release.Task); await using var model = Model(reader, () => offset);
        var scope = new WorkDocumentContext(new(1)); model.SetDisplayContext(1, scope, DocumentViewerContentTests.Image() with { SavedAt = Saved });
        var read = model.SelectContextAsync(scope, 1); offset = 4; release.SetResult(new([Message()], false));
        await read.WaitAsync(TimeSpan.FromSeconds(3)); Assert.Equal(MessageDisplayTone.Unavailable, Assert.Single(model.DisplayItems).Tone);
        var late = new TaskCompletionSource<MessagePage?>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var stale = Model(new(_ => late.Task)); stale.SetDisplayContext(1, scope, DocumentViewerContentTests.Image());
        var obsolete = stale.SelectContextAsync(scope, 1); stale.Clear(); late.SetResult(new([Message()], false));
        await obsolete.WaitAsync(TimeSpan.FromSeconds(3)); Assert.Empty(stale.DisplayItems);
    }

    [Fact]
    public async Task IndependentViewersKeepCommandsPagesAndMessagesAfterOtherOwnerCloses()
    {
        var leftFixture = new DocumentViewerContentTests.Fixture(); var rightFixture = new DocumentViewerContentTests.Fixture();
        var leftPreview = new PreviewViewModel(leftFixture.Catalog); var rightPreview = new PreviewViewModel(rightFixture.Catalog);
        var leftReader = new Reader(_ => Task.FromResult<MessagePage?>(new([Message()], false)));
        var rightReader = new Reader(_ => Task.FromResult<MessagePage?>(new([Message()], false)));
        var left = new DocumentWindowViewModel(DocumentViewerContentTests.Scope, 1, leftPreview,
            (_, _, _) => Task.FromResult<DocumentDetails?>(DocumentViewerContentTests.Details()), () => Model(leftReader));
        await using var right = new DocumentWindowViewModel(DocumentViewerContentTests.Scope, 1, rightPreview,
            (_, _, _) => Task.FromResult<DocumentDetails?>(DocumentViewerContentTests.Details()), () => Model(rightReader));
        try
        {
            await Task.WhenAll(left.RefreshAsync(), right.RefreshAsync()); left.SetMessageDisplayActor(1); right.SetMessageDisplayActor(2);
            await Task.WhenAll(left.SetMessagePositionAsync(1), right.SetMessagePositionAsync(2));
            Assert.Equal(MessageDisplayTone.OtherUnread, Assert.Single(left.Messages!.DisplayItems).Tone);
            Assert.Equal(MessageDisplayTone.OwnUnread, Assert.Single(right.Messages!.DisplayItems).Tone);
            leftPreview.PageNumber = "3"; await leftPreview.GoCommand.ExecuteAsync();
            Assert.Equal(2, leftPreview.PageIndex); Assert.Equal(0, rightPreview.PageIndex);
            rightPreview.PageNumber = "abc"; var frame = rightPreview.Frame; await rightPreview.GoCommand.ExecuteAsync();
            Assert.Same(frame, rightPreview.Frame); Assert.Equal("abc", rightPreview.PageNumber);
            await left.DisposeAsync(); Assert.Empty(left.Messages.DisplayItems);
            await rightPreview.NextCommand.ExecuteAsync(); Assert.Equal(1, rightPreview.PageIndex);
            Assert.Single(right.Messages.DisplayItems); Assert.Equal(1, rightReader.Reads);
            await right.SetMessagePositionAsync(0); Assert.Empty(right.Messages.DisplayItems);
        }
        finally { await left.DisposeAsync(); }
    }
    [Fact]
    public async Task Latest_panel_geometry_does_not_wait_for_cancellation_ignoring_read_and_preserves_viewport()
    {
        var fixture=new DocumentViewerContentTests.Fixture();var preview=new PreviewViewModel(fixture.Catalog);
        var entered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release=new TaskCompletionSource<MessagePage?>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken obsoleteToken=default;
        var reader=new Reader(token=>{if(!entered.Task.IsCompleted){obsoleteToken=token;entered.SetResult();return release.Task;}return Task.FromResult<MessagePage?>(new([Message() with {Id=2}],false));});
        await using var window=new DocumentWindowViewModel(DocumentViewerContentTests.Scope,1,preview,
            (_,_,_)=>Task.FromResult<DocumentDetails?>(DocumentViewerContentTests.Details()),()=>Model(reader));
        await window.RefreshAsync();var frame=preview.Frame;using var phase=new CancellationTokenSource();
        try
        {
            var obsolete=window.SetMessagePositionAsync(1,phase.Token);await entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
            phase.Cancel();window.RequestMessagePosition(2);
            Assert.Equal(2,window.MessagePosition);Assert.True(obsoleteToken.IsCancellationRequested);Assert.False(obsolete.IsCompleted);Assert.Same(frame,preview.Frame);
            var current=window.SetMessagePositionAsync(2);
            release.SetResult(new([Message()],false));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>obsolete);
            await current.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.Equal(2,Assert.Single(window.Messages!.Items).Id);Assert.Same(frame,preview.Frame);Assert.Equal(2,reader.Reads);
        }
        finally{release.TrySetResult(new([Message()],false));}
    }
}
