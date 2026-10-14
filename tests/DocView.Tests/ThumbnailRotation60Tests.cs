using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class ThumbnailRotation60Tests
{
    [Theory]
    [InlineData("TIF")]
    [InlineData("PDF")]
    public async Task ThousandPagesReturnWithoutAnotherDecodeOrSqlRead(string format)
    {
        var source = new Source(format: "TIF", stored: 0);
        source.Image = source.Image with { Pages = 1000, Format = format };
        var renderer = new FullSizedRenderer();
        var catalog = new DocumentContentCatalog(source, source, renderer, NullLogger<DocumentContentCatalog>.Instance);
        await using var lane = new ViewportThumbnailViewModel(catalog);
        for (int start = 0; start < 1000; start += 20)
            await lane.SetViewportAsync(DocumentViewerContentTests.Scope, source.Image, Enumerable.Range(start, 20).ToArray());
        Assert.Equal(1000, renderer.Decodes);
        int reads = source.Reads;
        for (int start = 980; start >= 0; start -= 20)
        {
            await lane.SetViewportAsync(DocumentViewerContentTests.Scope, source.Image, Enumerable.Range(start, 20).ToArray());
            Assert.All(lane.Visible, row => Assert.Equal((110, 110), (row.Frame!.Width, row.Frame.Height)));
        }
        Assert.Equal(1000, renderer.Decodes);
        Assert.Equal(reads, source.Reads);
        Assert.Equal(1000L * 110 * 110 * 4, lane.CachedBytes);
        lane.Clear(); Assert.Equal(0, lane.CachedBytes);
        await catalog.ReleaseDisplayAsync();
    }
    private sealed class FullSizedRenderer : IImagePageRenderer, IThumbnailImagePageRenderer
    {
        internal int Decodes;
        public Task<PageFrame> RenderAsync(DocumentImage image,int page,int width,int height,int angle,CancellationToken token)
            => RenderThumbnailAsync(image,page,width,height,angle,token);
        public Task<PageFrame> RenderThumbnailAsync(DocumentImage image,int page,int width,int height,int angle,CancellationToken token)
        {
            Decodes++; token.ThrowIfCancellationRequested();
            var pixels=new byte[width*height*4];
            for(int y=0;y<height;y++)for(int x=0;x<width;x++)
            {int i=(y*width+x)*4;pixels[i]=(byte)x;pixels[i+1]=(byte)y;pixels[i+2]=(byte)(x^y);pixels[i+3]=255;}
            return Task.FromResult(new PageFrame(image.DeclaredPages,width,height,pixels,0){Purpose=PageRenderPurpose.Thumbnail,SourceGeometry=new(240,320,image.Format=="PDF"?"PdfPoints":"Pixels",page,angle)});
        }
        public ValueTask DisposeAsync()=>ValueTask.CompletedTask;
    }
    [Theory]
    [InlineData("TIF",0)] [InlineData("TIF",1)] [InlineData("TIF",2)] [InlineData("TIF",3)]
    [InlineData("PDF",0)] [InlineData("PDF",1)] [InlineData("PDF",2)] [InlineData("PDF",3)]
    public async Task FullSizedRasterReturnsLosslesslyAfterFourTurns(string format,int stored)
    {
        var source=new Source(format,stored);source.Image=source.Image with{Pages=128};var renderer=new FullSizedRenderer();
        var catalog=new DocumentContentCatalog(source,source,renderer,NullLogger<DocumentContentCatalog>.Instance);
        await using var lane=new ViewportThumbnailViewModel(catalog);
        await lane.SetViewportAsync(DocumentViewerContentTests.Scope,source.Image,Enumerable.Range(0,128).ToArray());
        Assert.All(lane.Visible,row=>Assert.NotNull(row.Frame));
        var original=lane.Visible[0].Frame!;var neighbor=lane.Visible[1].Frame;int reads=source.Reads,decodes=renderer.Decodes;
        for(int offset=1;offset<=4;offset++)
        {
            await lane.SetPageRotationAsync(DocumentViewerContentTests.Scope,source.Image,0,offset%4);
            Assert.Equal((stored+offset)%4,lane.Visible[0].Frame!.SourceGeometry!.QuarterTurns);
        }
        Assert.Equal((110,110),(lane.Visible[0].Frame!.Width,lane.Visible[0].Frame!.Height));
        Assert.Equal(original.Pixels,lane.Visible[0].Frame!.Pixels);
        await lane.SetPageRotationAsync(DocumentViewerContentTests.Scope,source.Image,0,1);
        await lane.SetPageRotationAsync(DocumentViewerContentTests.Scope,source.Image,0,0);
        Assert.Equal(original.Pixels,lane.Visible[0].Frame!.Pixels);Assert.Same(neighbor,lane.Visible[1].Frame);
        Assert.Equal(reads,source.Reads);Assert.InRange(renderer.Decodes-decodes,0,1);Assert.True(lane.CachedBytes<=ThumbnailProfile.CacheBytes);
        await catalog.ReleaseDisplayAsync();
    }
    [Fact]
    public async Task MissingCanonicalRasterDecodesOnlyTargetOnceWithoutReusingReducedPixels()
    {
        var source=new Source("TIF",2);source.Image=source.Image with{Pages=1200};var renderer=new FullSizedRenderer();
        var catalog=new DocumentContentCatalog(source,source,renderer,NullLogger<DocumentContentCatalog>.Instance);
        await using var lane=new ViewportThumbnailViewModel(catalog);
        await lane.SetViewportAsync(DocumentViewerContentTests.Scope,source.Image,Enumerable.Range(0,128).ToArray());
        var original=lane.Visible[0].Frame!;
        await lane.SetPageRotationAsync(DocumentViewerContentTests.Scope,source.Image,0,1);
        await lane.SetViewportAsync(DocumentViewerContentTests.Scope,source.Image,new[]{0}.Concat(Enumerable.Range(128,127)).ToArray(),
            pageViewRotations:new Dictionary<int,int>{{0,1}});
        // Evict the rotated row's canonical raster with more than the new 1024-entry budget.
        for (int start=255; start<1200; start+=127)
            await lane.SetViewportAsync(DocumentViewerContentTests.Scope,source.Image,
                new[]{0}.Concat(Enumerable.Range(start,Math.Min(127,1200-start))).ToArray(),
                pageViewRotations:new Dictionary<int,int>{{0,1}});
        var neighbor=lane.Visible[1].Frame;int decodes=renderer.Decodes,reads=source.Reads;
        await lane.SetPageRotationAsync(DocumentViewerContentTests.Scope,source.Image,0,2);
        await lane.SetPageRotationAsync(DocumentViewerContentTests.Scope,source.Image,0,0);
        Assert.Equal(decodes+1,renderer.Decodes);Assert.Equal(reads,source.Reads);
        Assert.Equal((110,110),(lane.Visible[0].Frame!.Width,lane.Visible[0].Frame!.Height));
        Assert.Equal(original.Pixels,lane.Visible[0].Frame!.Pixels);Assert.Same(neighbor,lane.Visible[1].Frame);
        Assert.True(lane.CachedBytes<=ThumbnailProfile.CacheBytes);
        await catalog.ReleaseDisplayAsync();
    }
    private sealed class Source(string format, int stored) : IDocumentContentReader, IArchiveLocationProvider, IDocumentImageRotationReader
    {
        internal int Reads;
        internal DocumentImageMetadata Image = DocumentViewerContentTests.Image(pages:3) with { Format = format };
        public Task<DocumentContentSnapshot?> ReadAsync(DocumentReadContext context,int document,CancellationToken token)
        { Reads++; return Task.FromResult<DocumentContentSnapshot?>(new(1,Image.ImageId,false,[Image])); }
        public Task<DocumentImagePage?> ReadPageAsync(DocumentReadContext context,int document,int image,int page,CancellationToken token)
        { Reads++; return Task.FromResult<DocumentImagePage?>(new(Image,stored)); }
        Task<IReadOnlyList<ArchiveImageLocation>?> IArchiveLocationProvider.ReadAsync(DocumentReadContext context,int document,int image,CancellationToken token)
        { Reads++; return Task.FromResult<IReadOnlyList<ArchiveImageLocation>?>([new(1,"fixture","fixture://a60",true)]); }
        public Task<IReadOnlyDictionary<int,int>> ReadImageRotationsAsync(DocumentReadContext context,DocumentImageMetadata image,CancellationToken token)
        { Reads++; return Task.FromResult<IReadOnlyDictionary<int,int>>(Enumerable.Range(0,3).ToDictionary(page=>page,_=>stored)); }
    }
    private sealed class Renderer : IImagePageRenderer, IThumbnailImagePageRenderer
    {
        internal readonly List<(int Page,int Angle,bool Thumbnail)> Calls=[];
        internal Func<CancellationToken,Task>? BeforeThumbnail;
        public Task<PageFrame> RenderAsync(DocumentImage image,int page,int width,int height,int angle,CancellationToken token)
        { Calls.Add((page,angle,false)); return Task.FromResult(Frame(image,page,angle,false)); }
        public async Task<PageFrame> RenderThumbnailAsync(DocumentImage image,int page,int width,int height,int angle,CancellationToken token)
        { Calls.Add((page,angle,true)); if(BeforeThumbnail is {} wait) await wait(token); return Frame(image,page,angle,true); }
        private static PageFrame Frame(DocumentImage image,int page,int angle,bool thumbnail)
        {
            // Asymmetric source markers make pixel orientation, rather than a counter alone, observable.
            int[][] samples=[[1,2,3,4,5,6],[5,3,1,6,4,2],[6,5,4,3,2,1],[2,4,6,1,3,5]];
            int w=angle%2==0?2:3, h=angle%2==0?3:2;
            byte[] pixels=samples[angle].SelectMany(value=>new byte[]{(byte)value,0,0,255}).ToArray();
            return new(image.DeclaredPages,w,h,pixels,0) { Purpose=thumbnail?PageRenderPurpose.Thumbnail:PageRenderPurpose.Page,
                SourceGeometry=new(2,3,image.Format=="PDF"?"PdfPoints":"Pixels",page,angle) };
        }
        public ValueTask DisposeAsync()=>ValueTask.CompletedTask;
    }
    [Theory]
    [InlineData("TIF",0)] [InlineData("TIF",1)] [InlineData("TIF",2)] [InlineData("TIF",3)]
    [InlineData("PDF",0)] [InlineData("PDF",1)] [InlineData("PDF",2)] [InlineData("PDF",3)]
    public async Task PageAngleMatchesFullFrameWithoutSqlOrOtherThumbnailDecode(string format,int stored)
    {
        var source=new Source(format,stored); var render=new Renderer();
        await using var preview=new PreviewViewModel(new DocumentContentCatalog(source,source,render,NullLogger<DocumentContentCatalog>.Instance));
        await preview.SelectContextAsync(DocumentViewerContentTests.Scope,DocumentViewerContentTests.Details());
        await preview.LoadThumbnailsAsync([0,1,2]);
        var original=preview.Thumbnails!.Visible.Select(row=>row.Frame!).ToArray();
        int reads=source.Reads, decodes=render.Calls.Count(call=>call.Thumbnail);
        await preview.RotateAsync();
        Assert.Equal((stored+1)%4,preview.Frame!.SourceGeometry!.QuarterTurns);
        Assert.Equal(preview.Frame.Pixels,preview.Thumbnails.Visible[0].Frame!.Pixels);
        Assert.Same(original[1],preview.Thumbnails.Visible[1].Frame); Assert.Same(original[2],preview.Thumbnails.Visible[2].Frame);
        await preview.GoToPageAsync("2"); await preview.RotateLeftAsync();
        Assert.Equal((stored+3)%4,preview.Frame!.SourceGeometry!.QuarterTurns);
        Assert.Equal(preview.Frame.Pixels,preview.Thumbnails.Visible[1].Frame!.Pixels);
        await preview.GoToPageAsync("1");
        Assert.Equal((stored+1)%4,preview.Frame!.SourceGeometry!.QuarterTurns);
        for(int i=0;i<3;i++) await preview.RotateAsync();
        Assert.Same(original[0],preview.Thumbnails.Visible[0].Frame);
        await preview.LoadThumbnailsAsync([2]); await preview.LoadThumbnailsAsync([0,1]);
        Assert.Same(original[0],preview.Thumbnails.Visible[0].Frame);
        Assert.Equal((stored+3)%4,preview.Thumbnails.Visible[1].Frame!.SourceGeometry!.QuarterTurns);
        Assert.Equal(reads,source.Reads); Assert.Equal(decodes,render.Calls.Count(call=>call.Thumbnail));
    }
    [Fact]
    public async Task RealizedThumbnailSurvivingLruEvictionRotatesWithoutDecode()
    {
        var source=new Source("TIF",0);source.Image=source.Image with { Pages=128 };
        var renderer=new Renderer();var catalog=new DocumentContentCatalog(source,source,renderer,NullLogger<DocumentContentCatalog>.Instance);
        await using var lane=new ViewportThumbnailViewModel(catalog);
        await lane.SetViewportAsync(DocumentViewerContentTests.Scope,source.Image,Enumerable.Range(0,128).ToArray());
        var neighbor=lane.Visible[1].Frame;int calls=renderer.Calls.Count;
        await lane.SetPageRotationAsync(DocumentViewerContentTests.Scope,source.Image,0,1);
        Assert.Equal(1,lane.Visible[0].Frame!.SourceGeometry!.QuarterTurns);
        Assert.Equal(new byte[]{5,3,1,6,4,2},lane.Visible[0].Frame!.Pixels.Where((_,index)=>index%4==0).ToArray());
        Assert.Equal(calls,renderer.Calls.Count);Assert.Same(neighbor,lane.Visible[1].Frame);Assert.Equal(3,source.Reads);
        await catalog.ReleaseDisplayAsync();
    }
    [Fact]
    public async Task IndependentWindowsShareAdmissionButNotPageRotationOrPixels()
    {
        var source=new Source("PDF",1); var renderer=new Renderer();
        var catalog=new DocumentContentCatalog(source,source,renderer,NullLogger<DocumentContentCatalog>.Instance);
        await using var first=new PreviewViewModel(catalog);await using var second=new PreviewViewModel(catalog);
        await first.SelectContextAsync(DocumentViewerContentTests.Scope,DocumentViewerContentTests.Details());
        await second.SelectContextAsync(DocumentViewerContentTests.Scope,DocumentViewerContentTests.Details());
        await first.LoadThumbnailsAsync([0,1]);await second.LoadThumbnailsAsync([0,1]);
        var original=second.Thumbnails!.Visible[0].Frame;int reads=source.Reads;
        await first.RotateLeftAsync();
        Assert.Equal(0,first.Frame!.SourceGeometry!.QuarterTurns);Assert.Equal(1,second.Frame!.SourceGeometry!.QuarterTurns);
        Assert.Equal(first.Frame.Pixels,first.Thumbnails!.Visible[0].Frame!.Pixels);
        Assert.Same(original,second.Thumbnails.Visible[0].Frame);Assert.Equal(reads,source.Reads);
    }
    [Fact]
    public async Task ExplicitRevisionRefreshRetiresOldThumbnailAngleAndRaster()
    {
        var source=new Source("TIF",0);var renderer=new Renderer();
        await using var preview=new PreviewViewModel(new DocumentContentCatalog(source,source,renderer,NullLogger<DocumentContentCatalog>.Instance));
        await preview.SelectContextAsync(DocumentViewerContentTests.Scope,DocumentViewerContentTests.Details());await preview.LoadThumbnailsAsync([0]);
        await preview.RotateAsync();var old=preview.Thumbnails!.Visible[0].Frame;
        source.Image=source.Image with { ModifiedAt=source.Image.ModifiedAt.AddSeconds(1) };
        await preview.RefreshContextAsync(DocumentViewerContentTests.Scope,DocumentViewerContentTests.Details());await preview.LoadThumbnailsAsync([0]);
        Assert.Equal(0,preview.Frame!.SourceGeometry!.QuarterTurns);
        Assert.Equal(0,preview.Thumbnails!.Visible[0].Frame!.SourceGeometry!.QuarterTurns);Assert.NotSame(old,preview.Thumbnails.Visible[0].Frame);
        int reads=source.Reads;await preview.RotateAsync();Assert.Equal(reads,source.Reads);
    }
    [Fact]
    public async Task CancelIgnoringOldDecodeCannotPublishOldAngle()
    {
        var source=new Source("TIF",0); var renderer=new Renderer();
        var catalog=new DocumentContentCatalog(source,source,renderer,NullLogger<DocumentContentCatalog>.Instance);
        await using var lane=new ViewportThumbnailViewModel(catalog);
        await lane.PrepareImageLoadAsync(DocumentViewerContentTests.Scope,source.Image,default);
        var entered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        renderer.BeforeThumbnail=_=>{entered.TrySetResult();return release.Task;};
        var initial=lane.SetViewportAsync(DocumentViewerContentTests.Scope,source.Image,[0]); await entered.Task;
        renderer.BeforeThumbnail=null;
        var rotated=lane.SetPageRotationAsync(DocumentViewerContentTests.Scope,source.Image,0,3);
        release.TrySetResult(); await Task.WhenAll(initial,rotated).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(3,lane.Visible[0].Frame!.SourceGeometry!.QuarterTurns);
        Assert.Equal(3,source.Reads);
        await catalog.ReleaseDisplayAsync();
    }
}
