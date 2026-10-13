using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class PreviewNavigation57Tests
{
    private static readonly DocumentDetails Details = new(10, "Synthetic", "PDF", "1", null, "", 0, 1, default, default);
    private sealed class Catalog : IDocumentImageCatalog
    {
        public Task<DocumentImage?> FindMainImageAsync(WorkFolderKey folder, int document, int page, CancellationToken token)
            => Task.FromResult<DocumentImage?>(new(1, document, "PDF", 12, ["fixture://source"], 0));
    }
    private sealed class Renderer : IImagePageRenderer
    {
        internal readonly List<int> Calls = [];
        internal TaskCompletionSource<PageFrame>? Pending;
        public Task<PageFrame> RenderAsync(DocumentImage image, int page, int width, int height, int turns, CancellationToken token)
        { Calls.Add(page); return Pending?.Task ?? Task.FromResult(Frame(page)); }
        internal static PageFrame Frame(int page) => new(12, 1, 1, [(byte)page, 0, 0, 255], 0);
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
    [Fact]
    public async Task RepeatWhileProviderIgnoresCancellationKeepsFinalIntentAndBoundsWork()
    {
        var renderer = new Renderer();
        await using var model = new PreviewViewModel(new DocumentPreview(new Catalog(), renderer, NullLogger<DocumentPreview>.Instance));
        await model.SelectDocumentAsync(new(1), Details);
        var old = model.Frame;
        renderer.Pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = model.ChangePageAsync(1);
        Assert.True(model.IsBusy);
        var repeat = Enumerable.Range(0, 6).Select(_ => model.ChangePageAsync(1)).ToArray();
        Assert.Same(old, model.Frame); Assert.Equal(0, model.PageIndex);
        renderer.Pending.SetResult(Renderer.Frame(1)); renderer.Pending = null;
        await Task.WhenAll(repeat.Append(first)).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(7, model.PageIndex);
        Assert.Equal(new[] { 0, 1, 7 }, renderer.Calls);
        Assert.False(model.IsBusy);
    }
    [Fact]
    public async Task NumberAndBoundarySupersedePendingThumbnailAndSourceClearRejectsLateCompletion()
    {
        var renderer = new Renderer();
        await using var model = new PreviewViewModel(new DocumentPreview(new Catalog(), renderer, NullLogger<DocumentPreview>.Instance));
        await model.SelectDocumentAsync(new(1), Details);
        renderer.Pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = model.GoToPageAsync("6");
        var end = model.GoToBoundaryAsync(true);
        var number = model.GoToPageAsync("4");
        renderer.Pending.SetResult(Renderer.Frame(5)); renderer.Pending = null;
        await Task.WhenAll(first, end, number).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(3, model.PageIndex);
        Assert.Equal(new[] { 0, 5, 3 }, renderer.Calls);
        renderer.Pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var late = model.GoToPageAsync("9"); model.Clear();
        renderer.Pending.SetResult(Renderer.Frame(8)); await late;
        Assert.Null(model.Frame); Assert.Equal(0, model.PageIndex); Assert.False(model.IsBusy);
    }
}
