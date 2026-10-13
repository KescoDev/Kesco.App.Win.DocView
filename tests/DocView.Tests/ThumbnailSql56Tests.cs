using System.Data;
using System.Collections.Immutable;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Persistence.SqlServer;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class ThumbnailSql56Tests
{
    private sealed class Reader : IDocumentContentReader, IArchiveLocationProvider, IDocumentPageRotationReader, IDocumentImageRotationReader
    {
        internal int Loads, Copies, Batches;
        internal int[] Last = [];
        internal Func<CancellationToken, Task>? BeforeBatch;
        internal readonly Dictionary<int, int> Rotations = [];
        internal DocumentImageMetadata Image = DocumentViewerContentTests.Image(pages: 1000);
        public async Task<IReadOnlyDictionary<int,int>> ReadImageRotationsAsync(DocumentReadContext context,DocumentImageMetadata image,CancellationToken token)
        { Batches++; if(BeforeBatch is not null) await BeforeBatch(token); token.ThrowIfCancellationRequested(); return new Dictionary<int,int>(Rotations); }
        public Task<DocumentContentSnapshot?> ReadAsync(DocumentReadContext context, int document, CancellationToken token)
            => Task.FromResult<DocumentContentSnapshot?>(new(1, Image.ImageId, false, [Image]));
        public Task<DocumentImagePage?> ReadPageAsync(DocumentReadContext context, int document, int image, int page, CancellationToken token)
        { token.ThrowIfCancellationRequested(); Loads++; return Task.FromResult<DocumentImagePage?>(new(Image, Rotations.GetValueOrDefault(page))); }
        Task<IReadOnlyList<ArchiveImageLocation>?> IArchiveLocationProvider.ReadAsync(DocumentReadContext context, int document, int image, CancellationToken token)
        { token.ThrowIfCancellationRequested(); Copies++; return Task.FromResult<IReadOnlyList<ArchiveImageLocation>?>([new(1, "fixture", "fixture://source", true)]); }
        public async Task<IReadOnlyDictionary<int, int>> ReadRotationsAsync(int image, IReadOnlyList<int> pages, CancellationToken token)
        { Batches++; Last = pages.ToArray(); if (BeforeBatch is not null) await BeforeBatch(token); token.ThrowIfCancellationRequested(); return pages.Where(Rotations.ContainsKey).ToDictionary(x => x, x => Rotations[x]); }
        internal DocumentContentCatalog Catalog(DocumentViewerContentTests.Renderer render) => new(this, this, render, NullLogger<DocumentContentCatalog>.Instance);
    }

    [Fact]
    public async Task ViewerLoadOnceBatchMissingAndCacheHitOrResizeDoNoSqlOrDecode()
    {
        var reader = new Reader(); reader.Rotations[8] = 3; var renderer = new DocumentViewerContentTests.Renderer();
        await using var viewer = new ViewportThumbnailViewModel(reader.Catalog(renderer));
        await viewer.PrepareImageAsync(DocumentViewerContentTests.Scope, reader.Image, default);
        Assert.Equal((1, 1, 1), (reader.Loads, reader.Copies, reader.Batches));
        await viewer.SetViewportAsync(DocumentViewerContentTests.Scope, reader.Image, [8, 9, 10]);
        Assert.Equal((1, 1, 1), (reader.Loads, reader.Copies, reader.Batches)); Assert.Empty(reader.Last);
        Assert.Equal(3, renderer.Requests[0].Rotation);
        var frames = viewer.Visible.Select(x => x.Frame).ToArray();
        await viewer.SetViewportAsync(DocumentViewerContentTests.Scope, reader.Image, [8, 9, 10]);
        Assert.Equal(3, renderer.Requests.Count); Assert.Equal(1, reader.Batches);
        Assert.All(Enumerable.Range(0, 3), i => Assert.Same(frames[i], viewer.Visible[i].Frame));
        await viewer.SetViewportAsync(DocumentViewerContentTests.Scope, reader.Image, [9, 10, 11, 12]);
        Assert.Equal(1, reader.Batches); Assert.Equal(5, renderer.Requests.Count);
        await viewer.SetViewportAsync(DocumentViewerContentTests.Scope, reader.Image, [8]);
        Assert.Equal(1, reader.Batches); Assert.Equal(5, renderer.Requests.Count); Assert.Same(frames[0], viewer.Visible[0].Frame);
    }

    [Fact]
    public async Task OverlapSharesInflightBatchAndNewPagesUseOnlyMissingRotations()
    {
        var reader = new Reader(); var renderer = new DocumentViewerContentTests.Renderer();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        reader.BeforeBatch = _ => { entered.TrySetResult(); return release.Task; };
        await using var viewer = new ViewportThumbnailViewModel(reader.Catalog(renderer));
        var first = viewer.SetViewportAsync(DocumentViewerContentTests.Scope, reader.Image, [5, 6]); await entered.Task;
        var second = viewer.SetViewportAsync(DocumentViewerContentTests.Scope, reader.Image, [5, 6, 7]);
        release.SetResult(); await Task.WhenAll(first, second);
        Assert.Equal(1, reader.Batches); Assert.Equal(3, renderer.Requests.Count);
    }

    [Fact]
    public async Task ErrorOrCancellationDoesNotInstallZeroOrPartialRotationResults()
    {
        var reader = new Reader(); var renderer = new DocumentViewerContentTests.Renderer(); var catalog = reader.Catalog(renderer);
        reader.BeforeBatch = _ => throw new IOException("controlled batch failure");
        await Assert.ThrowsAsync<IOException>(() => catalog.PrepareThumbnailsAsync(DocumentViewerContentTests.Scope,reader.Image,default));
        await Assert.ThrowsAsync<IOException>(() => catalog.PrepareThumbnailsAsync(DocumentViewerContentTests.Scope,reader.Image,default));
        Assert.Equal(1,reader.Batches); catalog.InvalidateDisplay(DocumentViewerContentTests.Scope,1,"ExplicitRetry");
        using var cancel = new CancellationTokenSource(); reader.BeforeBatch = _ => { cancel.Cancel(); return Task.CompletedTask; };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => catalog.PrepareThumbnailsAsync(DocumentViewerContentTests.Scope,reader.Image,cancel.Token));
        catalog.InvalidateDisplay(DocumentViewerContentTests.Scope,1,"ExplicitRetry");
        reader.BeforeBatch = null; var loaded=await catalog.PrepareThumbnailsAsync(DocumentViewerContentTests.Scope,reader.Image,default);
        Assert.Equal(0, loaded.Rotation(5)); Assert.Equal(0, loaded.Rotation(6));
    }

    [Theory]
    [InlineData(4)]
    [InlineData(5)]
    public async Task SourceSwitchDuringBatchCannotPublishOldPixels(int nextPage)
    {
        var reader = new Reader(); var renderer = new DocumentViewerContentTests.Renderer();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        reader.BeforeBatch = _ => { entered.TrySetResult(); return release.Task; };
        await using var viewer = new ViewportThumbnailViewModel(reader.Catalog(renderer));
        var first = viewer.SetViewportAsync(DocumentViewerContentTests.Scope, reader.Image, [4]); await entered.Task;
        var old = viewer.Visible[0]; reader.Image = reader.Image with { ImageId = 11 }; reader.BeforeBatch = null;
        Assert.Null(old.Frame);
        var next = viewer.SetViewportAsync(DocumentViewerContentTests.Scope, reader.Image, [nextPage]);
        Assert.Null(old.Frame);
        Assert.NotSame(old, viewer.Visible[0]);
        release.SetResult(); await Task.WhenAll(first, next);
        Assert.Null(old.Frame); Assert.NotNull(viewer.Visible[0].Frame); Assert.Equal(11, Assert.Single(renderer.Requests).Image.ImageId);
        Assert.Equal(nextPage, Assert.Single(renderer.Requests).Page);
        Assert.Equal(2, reader.Loads);
    }

    [Fact]
    public async Task ClearDuringImagePreparationDoesNotRestartOldDemand()
    {
        var reader = new Reader(); var renderer = new DocumentViewerContentTests.Renderer();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        reader.BeforeBatch = _ => { entered.TrySetResult(); return release.Task; };
        var catalog = reader.Catalog(renderer);
        await using var viewer = new ViewportThumbnailViewModel(catalog);
        var pending = viewer.SetViewportAsync(DocumentViewerContentTests.Scope, reader.Image, [4]);
        await entered.Task;
        var old = viewer.Visible[0];
        try
        {
            viewer.Clear();
            Assert.Empty(viewer.Visible);
            Assert.Null(old.Frame);
            Assert.Empty(renderer.Requests);
            Assert.Equal(1, reader.Loads);
        }
        finally { release.TrySetResult(); }
        await pending.WaitAsync(TimeSpan.FromSeconds(5));
        await catalog.ReleaseDisplayAsync();
        Assert.Empty(viewer.Visible);
        Assert.Null(old.Frame);
        Assert.Empty(renderer.Requests);
        Assert.Equal(1, reader.Loads);
    }

    [Fact]
    public async Task EditorBatchIsPhysicalAcrossReorderAndRotateWithoutThumbnailAuthorityPolling()
    {
        var fixture = new EditingFixture { CacheSourceCurrent = true }; fixture.Content.SetRotation(10, 1, 3);
        await using var editor = await fixture.OpenAsync(); var state = await EditingFixture.State(editor); var ids = state.Pages.Select(x => x.Id).ToImmutableArray();
        var prepared = await editor.ExecuteAsync(new PrepareEditingThumbnails(ids, state.Revision), default); Assert.Equal(EditingRequestOutcome.Unchanged, prepared.Outcome);
        var second = await editor.ExecuteAsync(new RenderEditingPage(ids[1], state.Revision, 240, 320, Purpose: DocumentRenderPurpose.Thumbnail), default);
        Assert.Equal(3, fixture.LastRenderedPage!.Transform.QuarterTurns);
        fixture.Properties.Denied = true;
        var cached = await editor.ExecuteAsync(new RenderEditingPage(ids[1], state.Revision, 240, 320, Purpose: DocumentRenderPurpose.Thumbnail), default);
        Assert.Same(second.Rendered!.Frame, cached.Rendered!.Frame);
        Assert.Equal(prepared.StateVersion, cached.StateVersion); // Passive pixels do not manufacture UI state publications.
        Assert.Equal(EditingRequestOutcome.Unavailable, (await editor.ExecuteAsync(new RotateEditingPages([ids[1]], 1), default)).Outcome);
    }

    [Fact]
    public async Task EditorOwnTransformAndReorderKeepStoredRotationOnPhysicalSourceAndRefreshChangesOnlyPreparedKnowledge()
    {
        var fixture = new EditingFixture { CacheSourceCurrent = true }; fixture.Content.SetRotation(10, 1, 3);
        await using var editor = await fixture.OpenAsync(); var state = await EditingFixture.State(editor); var first = state.Pages[0].Id; var second = state.Pages[1].Id;
        async Task<EditingRequestResult> Render(Guid id)
        { var current = await EditingFixture.State(editor); return await editor.ExecuteAsync(new RenderEditingPage(id, current.Revision, 240, 320, Purpose: DocumentRenderPurpose.Thumbnail), default); }
        var stable = (await Render(second)).Rendered!.Frame;
        await editor.ExecuteAsync(new ShiftEditingPage(first, 1), default);
        Assert.Same(stable, (await Render(second)).Rendered!.Frame);
        await editor.ExecuteAsync(new RotateEditingPages([second], 1), default);
        var rotated = await Render(second); Assert.Equal(1, fixture.LastRenderedPage!.SourcePageIndex); Assert.Equal(0, fixture.LastRenderedPage.Transform.QuarterTurns);
        Assert.Equal(400, rotated.Rendered!.Geometry.Width); Assert.Equal(700, rotated.Rendered.Geometry.Height);
        fixture.Content.SetRotation(10, 1, 2); await Render(second); Assert.Equal(0, fixture.LastRenderedPage.Transform.QuarterTurns);
        var current = await EditingFixture.State(editor);
        await editor.ExecuteAsync(new RevalidateEditing(), default);
        var refreshed = await Render(second); Assert.NotSame(stable, refreshed.Rendered!.Frame);
        Assert.Equal(700, refreshed.Rendered.Geometry.Width); Assert.Equal(400, refreshed.Rendered.Geometry.Height);
    }

    [Fact]
    public async Task ClosingViewerCancelsAndDrainsOwnedRotationRead()
    {
        var reader = new Reader(); var renderer = new DocumentViewerContentTests.Renderer();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        reader.BeforeBatch = async token => { entered.TrySetResult(); await Task.Delay(Timeout.Infinite, token); };
        var viewer = new ViewportThumbnailViewModel(reader.Catalog(renderer));
        var loading = viewer.SetViewportAsync(DocumentViewerContentTests.Scope, reader.Image, [5]); await entered.Task;
        await viewer.DisposeAsync(); await loading; Assert.Empty(viewer.Visible); Assert.Empty(renderer.Requests);
    }

    [Fact]
    public async Task FailedRotationGroupSettlesOnceWithoutPerPageRetriesAndKeepsHealthyPixels()
    {
        var reader = new Reader(); var renderer = new DocumentViewerContentTests.Renderer();
        await using var viewer = new ViewportThumbnailViewModel(reader.Catalog(renderer));
        await viewer.SetViewportAsync(DocumentViewerContentTests.Scope, reader.Image, [0]); var healthy = viewer.Visible[0].Frame;
        reader.BeforeBatch = _ => throw new IOException("controlled batch failure");
        await viewer.SetViewportAsync(DocumentViewerContentTests.Scope, reader.Image, [0, 4, 5, 6]);
        Assert.Equal(1, reader.Batches); Assert.Same(healthy, viewer.Visible[0].Frame);
        Assert.All(viewer.Visible.Skip(1), row => Assert.NotNull(row.Frame));
        await viewer.SetViewportAsync(DocumentViewerContentTests.Scope, reader.Image, [0, 4, 5, 6]);
        Assert.Equal(1, reader.Batches); Assert.Equal(4,renderer.Requests.Count);
    }

    [Fact]
    public async Task FullViewStillChecksAuthorityBeforeAndAfterDecodeAndReadsCopies()
    {
        var reader = new Reader(); var renderer = new DocumentViewerContentTests.Renderer();
        var catalog=reader.Catalog(renderer); await catalog.PrepareThumbnailsAsync(DocumentViewerContentTests.Scope,reader.Image,default);
        await catalog.RenderAsync(DocumentViewerContentTests.Scope, reader.Image, 5, 800, 800, 0, default);
        Assert.Equal((1, 1, 1), (reader.Loads, reader.Copies, reader.Batches));
    }

    [Fact]
    public async Task MessageOnlyRevalidationRetainsBaseCacheButDocumentRefreshReloadsRotations()
    {
        var fixture = new EditingFixture { CacheSourceCurrent = true };
        await using var editor = await fixture.OpenAsync(); var state = await EditingFixture.State(editor); var page = state.Pages[1].Id;
        var request = new RenderEditingPage(page, state.Revision, 240, 320, Purpose: DocumentRenderPurpose.Thumbnail);
        var initial = (await editor.ExecuteAsync(request, default)).Rendered!.Frame;
        fixture.Content.SetRotation(10, 1, 1);
        await editor.ExecuteAsync(new RevalidateEditing { RefreshThumbnails = false }, default);
        Assert.Same(initial, (await editor.ExecuteAsync(request, default)).Rendered!.Frame); Assert.Equal(1, fixture.RenderCalls);
        await editor.ExecuteAsync(new RevalidateEditing(), default);
        Assert.NotSame(initial, (await editor.ExecuteAsync(request, default)).Rendered!.Frame); Assert.Equal(1, fixture.LastRenderedPage!.Transform.QuarterTurns);
    }

    [Fact]
    public async Task SqlRotationBatchIsOneParameterizedSetSelectAndValidatesBeforeExecution()
    {
        var database = new Executor(); var reader = new SqlDocumentContentReader(database, "fixture");
        var result = await reader.ReadRotationsAsync(10, [8, 9, 8], default);
        Assert.Empty(result); Assert.Equal(1, database.Calls);
        Assert.Contains("IN (@Page0,@Page1)", database.Sql); Assert.DoesNotContain("Content.ImagePage", database.Sql);
        Assert.DoesNotContain("vwДокументы ", database.Sql); Assert.DoesNotContain("Архив", database.Sql);
        var values = Assert.IsType<Dictionary<string, object?>>(database.Values); Assert.Equal(9, values["Page0"]); Assert.Equal(10, values["Page1"]);
        await Assert.ThrowsAsync<ArgumentException>(() => reader.ReadRotationsAsync(10, [-1], default));
        await Assert.ThrowsAsync<ArgumentException>(() => reader.ReadRotationsAsync(10, Enumerable.Range(0, 129).ToArray(), default));
        Assert.Equal(1, database.Calls);
    }
    private sealed class Executor : IDatabaseExecutor
    {
        internal int Calls; internal string Sql = ""; internal object? Values;
        public Task<IReadOnlyList<T>> QueryAsync<T>(string operation, string sql, object? parameters, CancellationToken token, CommandType type = CommandType.Text)
        { Calls++; Sql = sql; Values = parameters; return Task.FromResult<IReadOnlyList<T>>([]); }
    }
}
