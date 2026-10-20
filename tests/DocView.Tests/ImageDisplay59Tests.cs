using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;
using DocView.DataAccess;
using DocView.Persistence.SqlServer;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using System.Data;
using System.Text.Json;
using DocView.Infrastructure;
using DocView.ImagingFixtures;

namespace DocView.Tests;

[Collection("Decoder processes")]
public sealed class ImageDisplay59Tests
{
    [Fact]
    public async Task SelectedImageLeasesShareGenerationAndLastConsumerRetiresOnlyThatImage()
    {
        var source = new Source(3); var renderer = new Renderer();
        var catalog = new DocumentContentCatalog(source, source, renderer, NullLogger<DocumentContentCatalog>.Instance);
        var context = DocumentViewerContentTests.Scope;
        var first = catalog.RetainDisplayImage(context, source.Image);
        var second = catalog.RetainDisplayImage(context, source.Image);
        await catalog.PrepareThumbnailsAsync(context, source.Image, default);
        await catalog.RenderAsync(context, source.Image, 0, 100, 100, 0, default);
        var original = renderer.Requests[^1].Image;
        first.Dispose(); Assert.False(original.SourceLifetime.IsCancellationRequested);
        await catalog.RenderAsync(context, source.Image, 1, 100, 100, 0, default);
        Assert.Equal(original.SourceGeneration, renderer.Requests[^1].Image.SourceGeneration);
        second.Dispose(); Assert.True(original.SourceLifetime.IsCancellationRequested);
        using var third = catalog.RetainDisplayImage(context, source.Image);
        await catalog.PrepareThumbnailsAsync(context, source.Image, default);
        await catalog.RenderAsync(context, source.Image, 0, 100, 100, 0, default);
        Assert.NotEqual(original.SourceGeneration, renderer.Requests[^1].Image.SourceGeneration);
        await catalog.ReleaseDisplayAsync();
    }

    [Fact]
    public async Task SelectingTheSameVariantRetainsSourceGenerationWithoutExtraSqlOrStaleThumbnails()
    {
        var source = new Source(3); var renderer = new Renderer();
        var catalog = new DocumentContentCatalog(source, source, renderer, NullLogger<DocumentContentCatalog>.Instance);
        await using var view = new PreviewViewModel(catalog);
        await view.SelectContextAsync(DocumentViewerContentTests.Scope, DocumentViewerContentTests.Details());
        await view.LoadThumbnailsAsync([0, 1, 2]);
        var original = renderer.Requests[^1].Image; int reads = source.Reads;
        await view.SelectVariantAsync(source.Image.Key);
        await view.LoadThumbnailsAsync([0, 1, 2]);
        Assert.Equal(reads, source.Reads); Assert.False(original.SourceLifetime.IsCancellationRequested);
        Assert.Equal(original.SourceGeneration, renderer.Requests[^1].Image.SourceGeneration);
        Assert.All(view.Thumbnails!.Visible, item => Assert.NotNull(item.Frame));
        view.Clear(); Assert.True(original.SourceLifetime.IsCancellationRequested);
        await catalog.ReleaseDisplayAsync();
    }
    [Fact]
    public async Task SynchronouslyCompletedPreparationStillRejectsCancelledCallerButKeepsSharedResult()
    {
        var source=new Source(3); using var cancelled=new CancellationTokenSource();
        source.BeforeRotations=_=>{cancelled.Cancel();return Task.CompletedTask;};
        var catalog=new DocumentContentCatalog(source,source,new Renderer(),NullLogger<DocumentContentCatalog>.Instance);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>catalog.PrepareThumbnailsAsync(DocumentViewerContentTests.Scope,source.Image,cancelled.Token));
        int reads=source.Reads;
        var snapshot=await catalog.PrepareThumbnailsAsync(DocumentViewerContentTests.Scope,source.Image,default);
        Assert.Equal(reads,source.Reads); Assert.Equal(0,snapshot.Rotation(2));
        await catalog.ReleaseDisplayAsync();
    }
    [Fact]
    public async Task SessionShutdownCancelsAndDrainsUnfinishedPreparation()
    {
        var source=new Source(3); var renderer=new Renderer();
        var entered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken preparationToken=default;
        source.BeforeRotations=async token=>{preparationToken=token;entered.TrySetResult();await release.Task;};
        var catalog=new DocumentContentCatalog(source,source,renderer,NullLogger<DocumentContentCatalog>.Instance);
        var pending=catalog.PrepareThumbnailsAsync(DocumentViewerContentTests.Scope,source.Image,default);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var shutdown=catalog.ReleaseDisplayAsync().AsTask();
        Assert.True(preparationToken.IsCancellationRequested); Assert.False(shutdown.IsCompleted);
        release.TrySetResult(); await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>pending);
        await shutdown.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Throws<ObjectDisposedException>(()=>{ _=catalog.PrepareThumbnailsAsync(DocumentViewerContentTests.Scope,source.Image,default); });
        Assert.Empty(renderer.Requests);
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FirstConsumerCancellationDoesNotPoisonSharedPreparation(bool compatibility)
    {
        var source=new Source(3); var renderer=new Renderer();
        var entered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        source.BeforeRotations=async token=>{entered.TrySetResult();await release.Task.WaitAsync(token);};
        var catalog=new DocumentContentCatalog(source,source,renderer,NullLogger<DocumentContentCatalog>.Instance);
        var preview=new DocumentPreview(source,renderer,NullLogger<DocumentPreview>.Instance);
        using var firstToken=new CancellationTokenSource();
        async Task Load(CancellationToken token) {
            if(compatibility) await preview.LoadInContextAsync(DocumentViewerContentTests.Scope,1,0,100,100,0,token);
            else await catalog.PrepareThumbnailsAsync(DocumentViewerContentTests.Scope,source.Image,token);
        }
        var first=Load(firstToken.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var second=Load(default); int reads=source.Reads;
        firstToken.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>first);
        release.TrySetResult();
        await second.WaitAsync(TimeSpan.FromSeconds(5)); await Load(default);
        Assert.Equal(reads,source.Reads);
        await catalog.ReleaseDisplayAsync(); preview.InvalidateDisplay(DocumentViewerContentTests.Scope,1); await preview.DrainInvalidatedAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CallerCancellationDuringMetadataDoesNotCancelAnotherConsumer(bool compatibility)
    {
        var source=new Source(3); var renderer=new Renderer();
        var entered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        source.BeforeMetadata=async token=>{entered.TrySetResult();await release.Task.WaitAsync(token);};
        var catalog=new DocumentContentCatalog(source,source,renderer,NullLogger<DocumentContentCatalog>.Instance);
        var preview=new DocumentPreview(source,renderer,NullLogger<DocumentPreview>.Instance);
        using var caller=new CancellationTokenSource();
        async Task Load(CancellationToken token) {
            if(compatibility) await preview.LoadInContextAsync(DocumentViewerContentTests.Scope,1,0,100,100,0,token);
            else await catalog.PrepareThumbnailsAsync(DocumentViewerContentTests.Scope,source.Image,token);
        }
        var first=Load(caller.Token); await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var second=Load(default); caller.Cancel(); await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>first);
        release.TrySetResult(); await second.WaitAsync(TimeSpan.FromSeconds(5));
        int reads=source.Reads; await Load(default); Assert.Equal(reads,source.Reads);
        await catalog.ReleaseDisplayAsync(); preview.InvalidateDisplay(DocumentViewerContentTests.Scope,1); await preview.DrainInvalidatedAsync();
    }

    [Fact]
    public async Task CallerCancellationDuringStampArtworkKeepsOneSharedRead()
    {
        var source=new Source(3); var stamps=new Stamps();
        var entered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        stamps.Before=async token=>{entered.TrySetResult();await release.Task.WaitAsync(token);};
        var service=new DocumentStampOverlayService(stamps,null!,NullLogger<DocumentStampOverlayService>.Instance,new Compositor(),null!);
        var catalog=new DocumentContentCatalog(source,source,new Renderer(),NullLogger<DocumentContentCatalog>.Instance,
            overlays:new DocumentStampPageComposer(source,null!,service,NullLogger<DocumentStampPageComposer>.Instance));
        using var caller=new CancellationTokenSource();
        var first=catalog.PrepareThumbnailsAsync(DocumentViewerContentTests.Scope,source.Image,caller.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var second=catalog.PrepareThumbnailsAsync(DocumentViewerContentTests.Scope,source.Image,default);
        caller.Cancel(); await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>first);
        release.TrySetResult(); var loaded=await second.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Same(loaded,await catalog.PrepareThumbnailsAsync(DocumentViewerContentTests.Scope,source.Image,default));
        Assert.Equal(1,stamps.ImageReads); Assert.Equal(3,source.Reads); await catalog.ReleaseDisplayAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NewPageOrReturnToImageDuringFirstPreparationUsesTheSameSnapshot(bool switchImage)
    {
        var source=new Source(3); var renderer=new Renderer();
        var entered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        source.BeforeRotations=async token=>{entered.TrySetResult();await release.Task.WaitAsync(token);};
        var catalog=new DocumentContentCatalog(source,source,renderer,NullLogger<DocumentContentCatalog>.Instance);
        await using var viewer=new PreviewViewModel(catalog);
        var first=viewer.SelectContextAsync(DocumentViewerContentTests.Scope,DocumentViewerContentTests.Details());
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Task latest;
        if(switchImage) {
            var other=viewer.SelectVariantAsync(source.Other.Key);
            latest=viewer.SelectVariantAsync(source.Image.Key);
            release.TrySetResult(); await other.WaitAsync(TimeSpan.FromSeconds(5));
        } else { latest=viewer.GoToPageAsync("2"); release.TrySetResult(); }
        await Task.WhenAll(first,latest).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.NotNull(viewer.Frame); Assert.Equal(switchImage?0:1,viewer.PageIndex);
        int reads=source.Reads;
        await viewer.GoToPageAsync("3"); Assert.NotNull(viewer.Frame); Assert.Equal(reads,source.Reads);
        await catalog.ReleaseDisplayAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InvalidationDrainsPreparationAndRejectsLateMetadata(bool compatibility)
    {
        var source=new Source(3); var renderer=new Renderer();
        var entered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        source.BeforeRotations=async _=>{entered.TrySetResult();await release.Task;};
        var catalog=new DocumentContentCatalog(source,source,renderer,NullLogger<DocumentContentCatalog>.Instance);
        var preview=new DocumentPreview(source,renderer,NullLogger<DocumentPreview>.Instance);
        async Task Load() {
            if(compatibility) await preview.LoadInContextAsync(DocumentViewerContentTests.Scope,1,0,100,100,0,default);
            else await catalog.PrepareThumbnailsAsync(DocumentViewerContentTests.Scope,source.Image,default);
        }
        var pending=Load(); await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Task drain;
        if(compatibility) {preview.InvalidateDisplay(DocumentViewerContentTests.Scope,1);drain=preview.DrainInvalidatedAsync();}
        else {catalog.InvalidateDisplay(DocumentViewerContentTests.Scope,1,"TestRevocation");drain=catalog.ReleaseDisplayAsync().AsTask();}
        Assert.False(drain.IsCompleted); release.TrySetResult();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>pending);
        await drain.WaitAsync(TimeSpan.FromSeconds(5)); Assert.Empty(renderer.Requests);
        if(compatibility) await catalog.ReleaseDisplayAsync();
    }
    [Fact]
    public async Task FocusAfterActualMainImageNotificationDoesNotReloadTheRefreshedContext()
    {
        var source=new Source(3); var catalog=new DocumentContentCatalog(source,source,new Renderer(),NullLogger<DocumentContentCatalog>.Instance);
        await using var viewer=new PreviewViewModel(catalog);
        await viewer.SelectContextAsync(DocumentViewerContentTests.Scope,DocumentViewerContentTests.Details());
        source.MainImageId=11;
        var details=DocumentViewerContentTests.Details() with{MainImageId=11};
        await viewer.RefreshContextAsync(DocumentViewerContentTests.Scope,details);
        int reads=source.Reads;
        await viewer.SelectContextAsync(DocumentViewerContentTests.Scope,details);
        await viewer.GoToPageAsync("3");
        Assert.NotNull(viewer.Frame); Assert.Equal(reads,source.Reads); await catalog.ReleaseDisplayAsync();
    }
    [Theory]
    [InlineData("TIF")]
    [InlineData("PDF")]
    public async Task OwnedActualWorkerRendersThreeDistinctPagesWithoutMoreSql(string format)
    {
        string root=Path.Combine(Path.GetTempPath(),"docview-a59-worker-"+Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try {
            string path=Path.Combine(root,"synthetic."+format.ToLowerInvariant());
            if(format=="PDF") FixtureCorpus.WritePdf(path); else FixtureCorpus.WriteTiff(path,96,128,3);
            var sql=new SqlRecorder(3,format,new FileInfo(path).Length,false);
            var reader=new SqlDocumentContentReader(sql,"fixture");
            await using var renderer=new PrivateRenderer(path);
            var overlays=new DocumentStampOverlayService(new SqlDocumentStampOverlayReader(sql),null!,NullLogger<DocumentStampOverlayService>.Instance,null!,null!);
            var catalog=new DocumentContentCatalog(reader,reader,renderer,NullLogger<DocumentContentCatalog>.Instance,
                overlays:new DocumentStampPageComposer(reader,null!,overlays,NullLogger<DocumentStampPageComposer>.Instance));
            await using var viewer=new PreviewViewModel(catalog);
            await viewer.SelectContextAsync(DocumentViewerContentTests.Scope,DocumentViewerContentTests.Details());
            Assert.NotNull(viewer.Frame); var first=viewer.Frame!.Pixels.ToArray();
            await viewer.GoToPageAsync("2"); Assert.NotNull(viewer.Frame); Assert.NotEqual(first,viewer.Frame!.Pixels);
            await viewer.GoToPageAsync("3"); Assert.NotNull(viewer.Frame);
            await viewer.GoToPageAsync("2"); await viewer.RotateAsync(); await viewer.GoToPageAsync("1");
            Assert.Equal(0,viewer.QuarterTurns); await viewer.LoadThumbnailsAsync([0,1,2]);
            Assert.All(viewer.Thumbnails!.Visible,x=>Assert.NotNull(x.Frame)); Assert.Equal(5,sql.Operations.Count);
            await catalog.ReleaseDisplayAsync();
        } finally { Directory.Delete(root,true); }
    }
    private sealed class PrivateRenderer(string path) : IImagePageRenderer,IThumbnailImagePageRenderer
    {
        private readonly ProcessPageRenderer worker=new(Path.Combine(AppContext.BaseDirectory,"Worker","DocView.Imaging.Worker.exe"),NullLogger<ProcessPageRenderer>.Instance);
        public Task<PageFrame> RenderAsync(DocumentImage image,int page,int width,int height,int rotation,CancellationToken token)
            => worker.RenderPrivateAsync(new(path,page,width,height,rotation,ExpectedBytes:image.DeclaredBytes,ExpectedFormat:image.Format,ExpectedPages:image.DeclaredPages),token);
        public Task<PageFrame> RenderThumbnailAsync(DocumentImage image,int page,int width,int height,int rotation,CancellationToken token)
            => worker.RenderPrivateAsync(new(path,page,width,height,rotation,ExpectedBytes:image.DeclaredBytes,ExpectedFormat:image.Format,ExpectedPages:image.DeclaredPages,Purpose:PageRenderPurpose.Thumbnail),token);
        public ValueTask DisposeAsync()=>worker.DisposeAsync();
    }
    [Theory]
    [InlineData(3,false,"TIF")]
    [InlineData(1000,true,"PDF")]
    public async Task ActualSqlAdaptersReadFiveBatchesOnceAndZeroBatchesForNeverVisitedPages(int pages,bool cache,string format)
    {
        var sql=new SqlRecorder(pages,format);
        var reader=new SqlDocumentContentReader(sql,"fixture"); var renderer=new Renderer();
        var overlayReader=new SqlDocumentStampOverlayReader(sql);
        var overlays=new DocumentStampOverlayService(overlayReader,null!,NullLogger<DocumentStampOverlayService>.Instance,new Compositor(),null!);
        var composer=new DocumentStampPageComposer(reader,null!,overlays,NullLogger<DocumentStampPageComposer>.Instance);
        await using var registry=new DocumentSessionRegistry(reader,reader,()=>renderer,NullLogger<DocumentContentCatalog>.Instance,
            overlays:composer,fullPageCacheOptions:new(Enabled:cache));
        await using var viewer=new PreviewViewModel(registry);
        await viewer.SelectContextAsync(DocumentViewerContentTests.Scope,DocumentViewerContentTests.Details());
        Assert.NotNull(viewer.Frame);
        Assert.Equal(new[]{"Content.Catalog","Content.ImagePage","Content.Copies","Content.ImageRotations","Stamp.DisplayImage"},sql.Operations);
        foreach(var page in new[]{2,3,1,pages,2}) {
            await viewer.GoToPageAsync(page.ToString()); Assert.NotNull(viewer.Frame); Assert.Equal(5,sql.Operations.Count);
        }
        await viewer.RotateAsync(); await viewer.RotateLeftAsync(); await viewer.ZoomAsync(1);
        await viewer.LoadThumbnailsAsync([0,1,pages-1]);
        await viewer.SelectContextAsync(DocumentViewerContentTests.Scope,DocumentViewerContentTests.Details());
        Assert.Equal(5,sql.Operations.Count); Assert.All(viewer.Thumbnails!.Visible,x=>Assert.NotNull(x.Frame));
        await viewer.RefreshContextAsync(DocumentViewerContentTests.Scope,DocumentViewerContentTests.Details());
        Assert.Equal(10,sql.Operations.Count); Assert.Equal(91,viewer.Frame!.Pixels[0]);
    }

    private sealed class SqlRecorder(int pages,string format,long bytes=1000,bool stamps=true) : IDatabaseExecutor
    {
        internal readonly List<string> Operations=[];
        public Task<IReadOnlyList<T>> QueryAsync<T>(string operation,string sql,object? parameters,CancellationToken token,CommandType type=CommandType.Text)
        {
            token.ThrowIfCancellationRequested(); Operations.Add(operation);
            new TSql100Parser(true).Parse(new StringReader(sql),out var errors); Assert.Empty(errors);
            var values=Assert.IsType<Dictionary<string,object?>>(parameters); Assert.Equal(1,values["DocumentId"]);
            object row=operation switch {
                "Content.Catalog" or "Content.ImagePage" => new {DocumentId=1,MainImageId=10,HasElectronicData=false,ImageId=10,SavedAt=new DateTime(2026,1,1),SavedBy=1,ModifiedAt=new DateTime(2026,1,1),ModifiedBy=1,OriginalStorageId=0,StorageModifiedAt=new DateTime(2026,1,1),StorageModifiedBy=1,Format=format,Pages=pages,Bytes=bytes,PrintedFormId=(int?)null,PrintedFormName="",Rotation=0},
                "Content.Copies" => new { ImageId=10,ArchiveId=1,Name="fixture",Root="fixture://source",IsLocal=true },
                "Content.ImageRotations" => new {ImageId=10,PageNumber=2,Degrees=270},
                "Stamp.DisplayImage" => new {Id=91,ImageId=10,ActorId=1,EmployeeForId=1,SignedAt=new DateTime(2026,1,1),Kind=(byte)100,StampId=9,Page=2,X=0,Y=0,Zoom=100,Rotation=0,ImageBytes=3L,Encoded=new byte[]{1,2,3}},
                _=>throw new InvalidOperationException("Unexpected display SQL: "+operation)
            };
            if(operation=="Stamp.DisplayImage") { SqlTokenAssert.Contains("SUM",sql); Assert.Equal(DocumentStampOverlayService.MaximumDisplayImageBytes,values["MaximumImageBytes"]); }
            if(operation=="Stamp.DisplayImage" && !stamps) row=new{Id=(int?)null};
            return Task.FromResult<IReadOnlyList<T>>([JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(row))!]);
        }
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LoadedImageHasZeroReadsOnFirstVisitsRotationReturnFocusAndThumbnails(bool cache)
    {
        var source = new Source(1000); var renderer = new Renderer();
        await using var registry = new DocumentSessionRegistry(source,source,()=>renderer,NullLogger<DocumentContentCatalog>.Instance,
            fullPageCacheOptions:new(Enabled:cache));
        await using var viewer = new PreviewViewModel(registry);
        await viewer.SelectContextAsync(DocumentViewerContentTests.Scope,DocumentViewerContentTests.Details());
        Assert.NotNull(viewer.Frame); int initial = source.Reads;
        Assert.Equal(4,initial); // catalog, source, copies, complete image rotations
        foreach(string page in new[]{"2","3","4","1","1000","1"}) {
            await viewer.GoToPageAsync(page); Assert.NotNull(viewer.Frame); Assert.Equal(initial,source.Reads);
        }
        await viewer.RotateAsync(); await viewer.RotateLeftAsync();
        await viewer.ZoomAsync(1); await viewer.SelectContextAsync(DocumentViewerContentTests.Scope,DocumentViewerContentTests.Details());
        await viewer.LoadThumbnailsAsync([0,10,999]);
        Assert.Equal(initial,source.Reads); Assert.All(viewer.Thumbnails!.Visible,x=>Assert.NotNull(x.Frame));
        Assert.All(renderer.Requests,x=>Assert.Equal(10,x.Image.ImageId));
    }

    [Fact]
    public async Task PerPageRotationDoesNotLeakAcrossPagesVariantsRevisionsOrWindows()
    {
        var source = new Source(3); source.Rotations[1]=3; var renderer = new Renderer();
        await using var registry = new DocumentSessionRegistry(source,source,()=>renderer,NullLogger<DocumentContentCatalog>.Instance);
        await using var first = new PreviewViewModel(registry); await using var second = new PreviewViewModel(registry);
        await first.SelectContextAsync(DocumentViewerContentTests.Scope,DocumentViewerContentTests.Details());
        await second.SelectContextAsync(DocumentViewerContentTests.Scope,DocumentViewerContentTests.Details());
        await first.GoToPageAsync("2"); Assert.Equal(3,renderer.Requests[^1].Rotation);
        await first.RotateAsync(); Assert.Equal(0,renderer.Requests[^1].Rotation); Assert.Equal(1,first.QuarterTurns);
        await first.GoToPageAsync("3"); Assert.Equal(0,first.QuarterTurns); Assert.Equal(0,renderer.Requests[^1].Rotation);
        await first.GoToPageAsync("1"); Assert.Equal(0,first.QuarterTurns);
        await first.GoToPageAsync("2"); Assert.Equal(1,first.QuarterTurns);
        await second.GoToPageAsync("2"); Assert.Equal(0,second.QuarterTurns); Assert.Equal(3,renderer.Requests[^1].Rotation);
        await first.RotateLeftAsync(); Assert.Equal(0,first.QuarterTurns);
        for(int i=0;i<4;i++) await first.RotateAsync(); Assert.Equal(0,first.QuarterTurns);
        await first.RotateAsync(); await first.SelectVariantAsync(source.Other.Key); Assert.Equal(0,first.QuarterTurns);
        await first.SelectVariantAsync(source.Image.Key); Assert.Equal(1,first.QuarterTurns);
        source.Image=source.Image with{ModifiedAt=source.Image.ModifiedAt.AddMinutes(1)};
        await first.RefreshContextAsync(DocumentViewerContentTests.Scope,DocumentViewerContentTests.Details());
        Assert.Equal(0,first.QuarterTurns); Assert.Equal(3,renderer.Requests[^1].Rotation);
    }

    [Fact]
    public async Task StampArtworkForUnvisitedPageIsLoadedOnceAndFullSignatureModelIsNeverRead()
    {
        var source=new Source(3); var renderer=new Renderer(); var stamps=new Stamps(); var compositor=new Compositor();
        var service=new DocumentStampOverlayService(stamps,null!,NullLogger<DocumentStampOverlayService>.Instance,compositor,null!);
        var composer=new DocumentStampPageComposer(source,null!,service,NullLogger<DocumentStampPageComposer>.Instance);
        var catalog=new DocumentContentCatalog(source,source,renderer,NullLogger<DocumentContentCatalog>.Instance,overlays:composer);
        await using var viewer=new PreviewViewModel(catalog);
        await viewer.SelectContextAsync(DocumentViewerContentTests.Scope,DocumentViewerContentTests.Details());
        int reads=source.Reads; Assert.Equal(1,stamps.ImageReads);
        await viewer.GoToPageAsync("2"); Assert.Equal(91,viewer.Frame!.Pixels[0]);
        await viewer.GoToPageAsync("3"); Assert.Equal(2,viewer.Frame!.Pixels[0]);
        await viewer.GoToPageAsync("2"); await viewer.RotateAsync();
        Assert.Equal(1,stamps.ImageReads); Assert.Equal(reads,source.Reads); Assert.Equal(3,compositor.Calls);
        await viewer.LoadThumbnailsAsync([0,1,2]); Assert.All(viewer.Thumbnails!.Visible,x=>Assert.Equal((byte)x.PageIndex,x.Frame!.Pixels[0]));
        stamps.Rows=[]; Assert.True(await viewer.RefreshOverlaysAsync(new(DocumentViewerContentTests.Scope,1,10)));
        Assert.Equal(2,stamps.ImageReads); Assert.Equal(1,viewer.Frame!.Pixels[0]); Assert.Equal(1,viewer.PageIndex);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnnulmentIsImageWideAndRefreshesWithoutPageSqlOrThumbnailOverlay(bool withStamps)
    {
        var source = new Source(3); var renderer = new Renderer(); var stamps = new Stamps { Annulled = true };
        if (!withStamps) stamps.Rows = [];
        var service = new DocumentStampOverlayService(stamps, null!, NullLogger<DocumentStampOverlayService>.Instance, new Compositor(), null!);
        var composer = new DocumentStampPageComposer(source, null!, service, NullLogger<DocumentStampPageComposer>.Instance);
        var catalog = new DocumentContentCatalog(source, source, renderer, NullLogger<DocumentContentCatalog>.Instance, overlays: composer);
        await using var viewer = new PreviewViewModel(catalog);
        await viewer.SelectContextAsync(DocumentViewerContentTests.Scope, DocumentViewerContentTests.Details());
        Assert.True(viewer.Frame!.IsAnnulled);
        int reads = source.Reads;
        await viewer.GoToPageAsync("2"); Assert.True(viewer.Frame!.IsAnnulled);
        await viewer.GoToPageAsync("3"); Assert.True(viewer.Frame!.IsAnnulled);
        await viewer.RotateAsync(); Assert.True(viewer.Frame!.IsAnnulled);
        await viewer.LoadThumbnailsAsync([0, 1, 2]);
        Assert.All(viewer.Thumbnails!.Visible, item => Assert.False(item.Frame!.IsAnnulled));
        Assert.Equal(1, stamps.ImageReads); Assert.Equal(reads, source.Reads);
        stamps.Annulled = false;
        Assert.True(await viewer.RefreshOverlaysAsync(new(DocumentViewerContentTests.Scope, 1, 10)));
        Assert.False(viewer.Frame!.IsAnnulled); Assert.Equal(2, stamps.ImageReads);
        await viewer.GoToPageAsync("1"); Assert.False(viewer.Frame!.IsAnnulled);
        stamps.Annulled = true;
        Assert.True(await viewer.RefreshOverlaysAsync(new(DocumentViewerContentTests.Scope, 1, 10)));
        Assert.True(viewer.Frame!.IsAnnulled); Assert.Equal(3, stamps.ImageReads);
    }

    [Fact]
    public async Task InvalidationRejectsLateSourceEvenWhenRendererIgnoresCancellationAndClickCannotReload()
    {
        var source=new Source(3); var renderer=new Renderer(); var catalog=new DocumentContentCatalog(source,source,renderer,NullLogger<DocumentContentCatalog>.Instance);
        await catalog.PrepareThumbnailsAsync(DocumentViewerContentTests.Scope,source.Image,default);
        var entered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        renderer.Before=async _=>{entered.TrySetResult();await release.Task;};
        var pending=catalog.RenderAsync(DocumentViewerContentTests.Scope,source.Image,1,100,100,0,default);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5)); int reads=source.Reads;
        catalog.InvalidateDisplay(DocumentViewerContentTests.Scope,1,"ObservedRevocation"); release.SetResult();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>pending);
        await Assert.ThrowsAsync<DocumentContentException>(()=>catalog.RenderAsync(DocumentViewerContentTests.Scope,source.Image,2,100,100,0,default));
        Assert.Equal(reads,source.Reads);
        source.Denied=true;
        await Assert.ThrowsAsync<DocumentContentException>(()=>catalog.PrepareThumbnailsAsync(DocumentViewerContentTests.Scope,source.Image,default));
        int failed=source.Reads;
        await Assert.ThrowsAsync<DocumentContentException>(()=>catalog.PrepareThumbnailsAsync(DocumentViewerContentTests.Scope,source.Image,default));
        Assert.Equal(failed,source.Reads); await catalog.ReleaseDisplayAsync();
    }

    [Fact]
    public async Task ConcurrentViewsShareCompleteSnapshotAndScopeNeverCrossesOrigins()
    {
        var source=new Source(3); var renderer=new Renderer(); var catalog=new DocumentContentCatalog(source,source,renderer,NullLogger<DocumentContentCatalog>.Instance);
        var entered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        source.BeforeRotations=async token=>{entered.TrySetResult();await release.Task.WaitAsync(token);};
        var first=catalog.PrepareThumbnailsAsync(DocumentViewerContentTests.Scope,source.Image,default);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var second=catalog.PrepareThumbnailsAsync(DocumentViewerContentTests.Scope,source.Image,default);
        release.SetResult(); Assert.Same(await first,await second); Assert.Equal(3,source.Reads);
        await Assert.ThrowsAsync<DocumentContentException>(()=>catalog.RenderAsync(new DocumentNodeContext(1),source.Image,0,100,100,0,default));
        Assert.Equal(3,source.Reads); await catalog.ReleaseDisplayAsync();
    }

    [Fact]
    public async Task EditorReadNavigationIsZeroSqlAndStoredRotationUsesStablePhysicalIdentityAfterReorder()
    {
        var fixture=new EditingFixture(); fixture.Content.SetRotation(10,1,3);
        await using var owner=await fixture.OpenAsync(); var initial=await EditingFixture.State(owner);
        fixture.Properties.Denied=true; // No notification yet: read display retains its loaded snapshot.
        foreach(var page in initial.Pages) {
            var rendered=await owner.ExecuteAsync(new RenderEditingPage(page.Id,initial.Revision,100,100),default);
            Assert.Equal(EditingRequestOutcome.Unchanged,rendered.Outcome); Assert.NotNull(rendered.Rendered);
        }
        Assert.Equal(3,fixture.LastRenderedPage!.Transform.QuarterTurns);
        Assert.Equal(EditingRequestOutcome.Unavailable,(await owner.ExecuteAsync(new RotateEditingPages([initial.Pages[0].Id],1),default)).Outcome);
        Assert.Equal(EditingRequestOutcome.Unavailable,(await owner.ExecuteAsync(new RenderEditingPage(initial.Pages[0].Id,initial.Revision,100,100),default)).Outcome);
    }

    private sealed class Source(int pages) : IDocumentContentReader,IArchiveLocationProvider,IDocumentImageRotationReader,IDocumentImageCatalog
    {
        internal DocumentImageMetadata Image=DocumentViewerContentTests.Image(pages:pages);
        internal DocumentImageMetadata Other=DocumentViewerContentTests.Image(11,pages:pages,days:-1);
        internal readonly Dictionary<int,int> Rotations=[];
        internal int Reads; internal bool Denied; internal Func<CancellationToken,Task>? BeforeRotations,BeforeMetadata;
        internal int MainImageId=10;
        public Task<DocumentImage?> FindMainImageAsync(WorkFolderKey folder,int document,int page,CancellationToken token)
            => FindMainImageInContextAsync(new WorkDocumentContext(folder),document,page,token);
        public async Task<DocumentImage?> FindMainImageInContextAsync(DocumentReadContext context,int document,int page,CancellationToken token)
        {token.ThrowIfCancellationRequested();Reads++;if(BeforeMetadata is not null)await BeforeMetadata(token);token.ThrowIfCancellationRequested();return new(10,document,"TIF",pages,["fixture"],Rotations.GetValueOrDefault(page));}
        public async Task<IReadOnlyDictionary<int,int>> ReadMainImageRotationsAsync(DocumentReadContext context,DocumentImage image,CancellationToken token)
        {Reads++;if(BeforeRotations is not null)await BeforeRotations(token);token.ThrowIfCancellationRequested();return new Dictionary<int,int>(Rotations);}
        public Task<DocumentContentSnapshot?> ReadAsync(DocumentReadContext context,int document,CancellationToken token)
        {token.ThrowIfCancellationRequested();Reads++;return Task.FromResult<DocumentContentSnapshot?>(Denied?null:new(1,MainImageId,false,[Image,Other]));}
        public async Task<DocumentImagePage?> ReadPageAsync(DocumentReadContext context,int document,int image,int page,CancellationToken token)
        {token.ThrowIfCancellationRequested();Reads++;if(BeforeMetadata is not null)await BeforeMetadata(token);token.ThrowIfCancellationRequested();return Denied?null:new(image==10?Image:Other,image==10?Rotations.GetValueOrDefault(page):0);}
        Task<IReadOnlyList<ArchiveImageLocation>?> IArchiveLocationProvider.ReadAsync(DocumentReadContext context,int document,int image,CancellationToken token)
        {token.ThrowIfCancellationRequested();Reads++;return Task.FromResult<IReadOnlyList<ArchiveImageLocation>?>(Denied?null:[new(1,"fixture","fixture://source",true)]);}
        public async Task<IReadOnlyDictionary<int,int>> ReadImageRotationsAsync(DocumentReadContext context,DocumentImageMetadata image,CancellationToken token)
        {Reads++;if(BeforeRotations is not null)await BeforeRotations(token);token.ThrowIfCancellationRequested();return image.ImageId==10?new Dictionary<int,int>(Rotations):new Dictionary<int,int>();}
    }
    private sealed class Renderer : IImagePageRenderer,IThumbnailImagePageRenderer
    {
        internal List<(DocumentImage Image,int Page,int Rotation)> Requests=[];
        internal Func<CancellationToken,Task>? Before;
        public async Task<PageFrame> RenderAsync(DocumentImage image,int page,int width,int height,int rotation,CancellationToken token)
        {Requests.Add((image,page,rotation));if(Before is not null)await Before(token);return new(image.DeclaredPages,1,1,[(byte)page,0,0,255],0){StampView=new(new(1,1,96,96),new(1,0,0,1,0,0),page,rotation)};}
        public async Task<PageFrame> RenderThumbnailAsync(DocumentImage image,int page,int width,int height,int rotation,CancellationToken token)
        =>(await RenderAsync(image,page,width,height,rotation,token))with{Purpose=PageRenderPurpose.Thumbnail};
        public ValueTask DisposeAsync()=>ValueTask.CompletedTask;
    }
    private sealed class Stamps : IDocumentStampOverlayReader,IDocumentImageStampReader
    {
        internal bool Annulled;
        public async Task<DocumentImageDisplayOverlays?> ReadImageDisplayStateAsync(DocumentSignatureScope scope, CancellationToken token)
            => new((await ReadImageDisplayAsync(scope, token))!, Annulled);
        internal int ImageReads;
        internal Func<CancellationToken,Task>? Before;
        internal IReadOnlyList<DocumentStampOverlaySource> Rows=[new(new(new(91,10,1,1,new(2026,1,1),100,9,2,0,0,100,0),3),[1,2,3])];
        public async Task<IReadOnlyList<DocumentStampOverlaySource>?> ReadImageDisplayAsync(DocumentSignatureScope scope,CancellationToken token)
        {token.ThrowIfCancellationRequested();ImageReads++;if(Before is not null)await Before(token);token.ThrowIfCancellationRequested();return Rows;}
        public Task<DocumentStampPageSource?> ReadPageAsync(DocumentSignatureScope scope,int page,CancellationToken token)=>throw new InvalidOperationException("Page selection must not read stamps.");
        public Task<DocumentStampOverlaySource?> ReadAppearanceAsync(DocumentSignatureScope scope,int page,int signature,CancellationToken token)=>throw new InvalidOperationException("Unvisited page must already have its artwork.");
    }
    private sealed class Compositor : IStampPageCompositor
    {
        internal int Calls;
        public async Task<PageFrame> ComposeStampsAsync(PageFrame frame,StampPageSpace page,AnnotationRasterTransform transform,int count,IAsyncEnumerable<EncodedStampLayer> layers,CancellationToken token)
        {int actual=0;await foreach(var layer in layers.WithCancellation(token)){Assert.Equal(new byte[]{1,2,3},layer.Encoded.ToArray());actual++;}Assert.Equal(count,actual);Calls++;return frame with{Pixels=[91,0,0,255],SourceEvidence=null};}
    }
}
