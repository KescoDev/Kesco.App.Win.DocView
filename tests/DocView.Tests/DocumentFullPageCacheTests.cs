using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Infrastructure;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class DocumentFullPageCacheTests
{
    private static DocumentReadContext Scope => DocumentViewerContentTests.Scope;
    private static DocumentImageMetadata Image => DocumentViewerContentTests.Image();
    private static PageFrame Frame(byte value = 0) => new(3, 1, 1, [value, 0, 0, 255], 0,
        new(Guid.Parse("fa821958-57a5-4aee-b599-a73ff476d55b"), new(1000, 1, 1)));
    private sealed class Renderer : IImagePageRenderer, IImagePageCacheValidator, IThumbnailImagePageRenderer
    {
        internal int Renders, Probes;
        internal bool SourceCurrent = true, EvidenceAvailable = true;
        internal Func<Task>? BeforeReturn, BeforeProbe;
        public async Task<PageFrame> RenderAsync(DocumentImage image, int page, int width, int height, int rotation, CancellationToken token)
        {
            Renders++; if (BeforeReturn is not null) await BeforeReturn(); token.ThrowIfCancellationRequested();
            var frame = Frame((byte)(page + rotation)); return EvidenceAvailable ? frame : frame with { SourceEvidence = null };
        }
        public async Task<bool> IsSourceCurrentAsync(DocumentImage image, PageFrame cached, CancellationToken token)
        { Probes++; if (BeforeProbe is not null) await BeforeProbe(); token.ThrowIfCancellationRequested(); return SourceCurrent; }
        public async Task<PageFrame> RenderThumbnailAsync(DocumentImage image, int page, int width, int height, int rotation, CancellationToken token)
            => (await RenderAsync(image, page, width, height, rotation, token)) with { Purpose = PageRenderPurpose.Thumbnail };
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
    private sealed class Fixture
    {
        internal bool Authorized = true;
        internal int Reads;
        internal readonly Renderer Render = new();
        internal readonly SimulatedDocumentContent Store;
        internal readonly DocumentFullPageCache Cache;
        internal readonly DocumentContentCatalog Content;
        internal Fixture(bool enabled = true)
        {
            Cache = new(new(Enabled: enabled));
            Store = new((_, _, token) => { token.ThrowIfCancellationRequested(); Reads++; return Task.FromResult(Authorized); });
            Store.Set(new(1, 10, false, [Image])); Content = new(Store, Store, Render, NullLogger<DocumentContentCatalog>.Instance, Cache);
        }
        internal async Task<PageFrame> Page(int page = 0, int rotation = 0, int width = 800, CancellationToken token = default,
            DocumentRenderPurpose purpose = DocumentRenderPurpose.Page)
            { await Content.PrepareThumbnailsAsync(Scope, Image, token); return await Content.RenderAsync(Scope, Image, page, width, 800, rotation, token, purpose); }
    }
    [Fact]
    public async Task EnabledRepeatBorrowsSameFrameWithZeroSqlAndFreshPhysicalProbe()
    {
        var fixture = new Fixture(); var first = await fixture.Page(); int priorReads = fixture.Reads;
        var second = await fixture.Page(); Assert.Same(first, second); Assert.Equal(1, fixture.Render.Renders);
        Assert.Equal(1, fixture.Render.Probes); Assert.Equal(priorReads, fixture.Reads); Assert.Equal(4, fixture.Cache.Bytes);
    }
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task DisabledCacheOrUnknownEvidenceAlwaysDecodes(bool enabled, bool evidence)
    {
        var fixture = new Fixture(enabled); fixture.Render.EvidenceAvailable = evidence;
        var first = await fixture.Page(); var second = await fixture.Page(); Assert.NotSame(first, second);
        Assert.Equal(2, fixture.Render.Renders); Assert.Equal(0, fixture.Render.Probes); Assert.Equal(0, fixture.Cache.Count);
    }
    [Fact]
    public async Task ChangedPhysicalEvidenceRejectsOldFrameAndDecodesAgain()
    {
        var fixture = new Fixture(); var first = await fixture.Page(); fixture.Render.SourceCurrent = false;
        Assert.NotSame(first, await fixture.Page()); Assert.Equal(2, fixture.Render.Renders); Assert.Equal(1, fixture.Render.Probes);
        Assert.Equal(1, fixture.Cache.Count);
    }
    [Fact]
    public async Task DifferentPageSizeAndEffectiveStoredRotationCannotBorrowOtherRendition()
    {
        var fixture = new Fixture(); var first = await fixture.Page();
        Assert.NotSame(first, await fixture.Page(page: 1)); Assert.NotSame(first, await fixture.Page(width: 1600));
        fixture.Store.SetRotation(10, 0, 1); fixture.Content.InvalidateDisplay(Scope,1,"ActualRotationNotification"); var rotated = await fixture.Page(); Assert.Equal(1, rotated.Pixels[0]);
        Assert.Equal(4, fixture.Render.Renders); Assert.Equal(0, fixture.Render.Probes);
    }
    [Fact]
    public async Task RevocationBeforeHitNeverReturnsOrProbesCachedPixels()
    {
        var fixture = new Fixture(); await fixture.Page(); fixture.Authorized = false; fixture.Content.InvalidateDisplay(Scope,1,"ActualRevocationNotification");
        await Assert.ThrowsAsync<DocumentContentException>(() => fixture.Page()); Assert.Equal(0, fixture.Render.Probes); Assert.Equal(1, fixture.Render.Renders);
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RevocationOrRevisionChangeDuringSourceProbeRejectsLateHit(bool revision)
    {
        var fixture = new Fixture(); await fixture.Page();
        fixture.Render.BeforeProbe = () =>
        {
            if (revision) fixture.Store.Set(new(1, 10, false, [Image with { Bytes = 1001 }])); else fixture.Authorized = false; fixture.Content.InvalidateDisplay(Scope,1,"ActualChangeNotification");
            return Task.CompletedTask;
        };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fixture.Page()); Assert.Equal(1, fixture.Render.Probes); Assert.Equal(1, fixture.Render.Renders);
    }
    [Fact]
    public async Task ThumbnailRequestsNeverPopulateTheSeparateFullPageCache()
    {
        var fixture = new Fixture(); await fixture.Page(purpose: DocumentRenderPurpose.Thumbnail); await fixture.Page(purpose: DocumentRenderPurpose.Thumbnail);
        Assert.Equal(2, fixture.Render.Renders); Assert.Equal(0, fixture.Cache.Count); Assert.Equal(0, fixture.Render.Probes);
    }
    [Fact]
    public async Task RetiredGenerationCannotBeRepopulatedByAnAlreadyRunningDecode()
    {
        var fixture = new Fixture(); var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Render.BeforeReturn = async () => { entered.TrySetResult(); await finish.Task; };
        var pending = fixture.Page(); await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        fixture.Cache.Remove(Scope, 1); finish.TrySetResult(); await pending.WaitAsync(TimeSpan.FromSeconds(2)); Assert.Equal(0, fixture.Cache.Count);
    }
    [Fact]
    public void LruBoundsAndScopeEvictionReleaseOnlyMatchingCacheReferences()
    {
        var cache = new DocumentFullPageCache(new(Enabled: true, MaximumBytes: 8, MaximumEntries: 2));
        DocumentRenditionKey Key(int page) => new(Scope, Image, page, 800, 800, 0);
        long generation = cache.Generation; cache.Put(Key(0), Frame(), generation); cache.Put(Key(1), Frame(), generation);
        Assert.True(cache.TryGet(Key(0), generation, out _)); cache.Put(Key(2), Frame(), generation);
        Assert.False(cache.TryGet(Key(1), generation, out _)); Assert.Equal(8, cache.Bytes);
        cache.Remove(Scope, 1); Assert.Equal(0, cache.Bytes); Assert.False(cache.TryGet(Key(0), generation, out _));
        cache.Put(Key(0), Frame(), generation); Assert.Equal(0, cache.Count);
    }
    [Fact]
    public async Task CancellationDuringDecodeDoesNotPopulateCache()
    {
        var fixture = new Fixture(); using var cancelled = new CancellationTokenSource();
        fixture.Render.BeforeReturn = () => { cancelled.Cancel(); return Task.CompletedTask; };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fixture.Page(token: cancelled.Token)); Assert.Equal(0, fixture.Cache.Count);
    }
    [Theory]
    [InlineData("true", true)]
    [InlineData("false", false)]
    [InlineData("invalid", false)]
    public void InternalEnvironmentFlagControlsStartupPolicy(string flag, bool expected)
    {
        string absent = Path.Combine(Path.GetTempPath(), "docview-absent-" + Guid.NewGuid().ToString("N"), "appsettings.json");
        var options = DocumentViewRuntimeOptions.Load(absent, name => name == "DOCVIEW_FULL_PAGE_CACHE_ENABLED" ? flag : null);
        Assert.Equal(expected, options.FullPageCacheEnabled); Assert.Equal(flag == "invalid", options.Issues.Count > 0);
        Assert.False(DocumentViewRuntimeOptions.Load(absent, _ => null).FullPageCacheEnabled);
        Assert.False(new DocumentFullPageCacheOptions().Enabled);
        Assert.False(new DocumentFullPageCache().Enabled);
    }
    [Theory]
    [InlineData("{\"DocumentView\":{\"FullPageCacheEnabled\":false}}", false, false)]
    [InlineData("{\"DocumentView\":{\"FullPageCacheEnabled\":true}}", true, false)]
    [InlineData("{\"DocumentView\":{\"FullPageCacheEnabled\":\"false\"}}", false, true)]
    [InlineData("{\"DocumentView\":{\"FullPageCacheEnabled\":true,\"FullPageCacheEnabled\":false}}", false, true)]
    public void InternalJsonBooleanAndInvalidFallbackAreDeterministic(string json, bool enabled, bool issue)
    {
        string file = Path.Combine(Path.GetTempPath(), "docview-config-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(file, json); var options = DocumentViewRuntimeOptions.Load(file, _ => null);
            Assert.Equal(enabled, options.FullPageCacheEnabled); Assert.Equal(issue, options.Issues.Count > 0);
            Assert.False(DocumentViewRuntimeOptions.Load(file, _ => "false").FullPageCacheEnabled);
        }
        finally { File.Delete(file); }
    }
}
