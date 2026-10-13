using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class Ui59IncrementalPickerTests
{
    [Fact]
    public async Task ThreeBoundedPagesRetainCardRowsAndStopAtEnd()
    {
        var reader = new Reader(); await using var model = Create(reader);
        await model.LoadPageAsync(); await model.SelectAsync(20);
        var first = model.Documents[0]; var card = model.Details;
        await model.LoadMoreAsync(); await model.LoadMoreAsync(); await model.LoadMoreAsync();
        Assert.Equal([0,100,200],reader.Offsets); Assert.Equal(237,model.Documents.Count);
        Assert.Equal(237,model.Documents.Select(row=>row.DocumentId).Distinct().Count());
        Assert.Same(first,model.Documents[0]); Assert.Same(card,model.Details); Assert.Equal(20,model.SelectedId);
        Assert.False(model.HasMore); Assert.True(model.CanAccept);
    }
    [Fact]
    public async Task DuplicateScrollIsCoalescedAndRefreshRejectsCancellationIgnoringOldPage()
    {
        var reader = new Reader { Hold = true }; await using var model = Create(reader);
        await model.LoadPageAsync(); var old = model.LoadMoreAsync();
        await reader.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await model.LoadMoreAsync(); await model.SelectAsync(30);
        Assert.Equal(30,model.SelectedId); Assert.NotNull(model.Details);
        Task refresh = model.LoadPageAsync(); reader.Release.SetResult();
        await Task.WhenAll(old,refresh).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal([0,100,0],reader.Offsets); Assert.Equal(100,model.Documents.Count);
        Assert.Equal(0,model.Offset); Assert.Null(model.SelectedId); Assert.False(model.IsAppending);
    }
    [Fact]
    public async Task FailedAppendPreservesRowsAndAllowsExplicitSameOffsetRetry()
    {
        var reader = new Reader { Fail = true }; await using var model = Create(reader);
        await model.LoadPageAsync(); await model.SelectAsync(10);
        var rows = model.Documents; var card = model.Details;
        await model.LoadMoreAsync(); Assert.Same(rows,model.Documents); Assert.Same(card,model.Details);
        Assert.Equal(0,model.Offset); Assert.Contains("Повторите",model.Status);
        reader.Fail = false; await model.LoadMoreAsync();
        Assert.Equal([0,100,100],reader.Offsets); Assert.Equal(200,model.Documents.Count);
    }
    private static SearchDocumentPickerViewModel Create(Reader reader) => new(new(reader,NullLogger<SearchResultsBrowser>.Instance),1,
        new([new DocumentIdsCriterion(Enumerable.Range(1,237).ToArray())],FoundSearchMode.Replace));
    private sealed class Reader : ISearchResultsReader
    {
        internal bool Hold, Fail;
        internal List<int> Offsets { get; } = [];
        internal TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task<FoundDocumentPage> ReadDocumentsAsync(SearchResultsContext context, PageRequest page, CancellationToken token)
        {
            Offsets.Add(page.Offset);
            if (page.Offset == 100)
            {
                if (Hold) { Entered.TrySetResult(); await Release.Task; }
                if (Fail) throw new IOException("Synthetic page failure");
            }
            return new(Enumerable.Range(page.Offset+1,Math.Min(100,237-page.Offset)).Select(id=>new FoundDocument(id,"Synthetic","","",null)).ToArray(),page.Offset+100<237);
        }
        public Task<DocumentDetails?> ReadDetailsAsync(SearchResultsContext context,int id,CancellationToken token) =>
            Task.FromResult<DocumentDetails?>(new(id,"Synthetic","","",null,"",0,null,new(2026,10,1),new(2026,10,1)));
        public Task<SavedQueryPage> ReadQueriesAsync(int employeeId,PageRequest page,CancellationToken token) => Task.FromResult(new SavedQueryPage([],false));
        public Task<SavedQuerySnapshot?> ReadQueryAsync(int employeeId,int queryId,CancellationToken token) => Task.FromResult<SavedQuerySnapshot?>(null);
    }
}
