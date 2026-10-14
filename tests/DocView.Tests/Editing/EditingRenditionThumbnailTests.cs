using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using System.Reflection;

namespace DocView.Tests;

public sealed class EditingRenditionThumbnailTests
{
    [Fact]
    public void ThousandLegacySizedThumbnailsSurviveReverseTraversalWithFullPageCacheOff()
    {
        var type = typeof(DocumentEditingSession).Assembly.GetType("DocView.Application.EditingRenditionCache", true)!;
        var cache = Activator.CreateInstance(type, BindingFlags.NonPublic | BindingFlags.Instance, null, [null], null)!;
        object? Call(string name, params object?[] args) => type.GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(cache, args);
        var owner = Guid.NewGuid();
        var keys = new List<object>();
        var changedPage = Page();
        for (int i = 0; i < 1000; i++)
        {
            var page = i == 0 ? changedPage : Page();
            var request = new RenderEditingPage(page.Id, 1, ThumbnailProfile.Width, ThumbnailProfile.Height, Purpose: DocumentRenderPurpose.Thumbnail);
            var key = Call("Capture", owner, request, new EditingAnnotationView(), page)!;
            keys.Add(key);
            Call("Put", key, new PageFrame(1000, 110, 110, new byte[110 * 110 * 4], 0) { Purpose = PageRenderPurpose.Thumbnail });
        }
        // Replacing the same page repeatedly must not evict unrelated pages.
        for (int i = 0; i < 100; i++)
        {
            changedPage = changedPage with { ArtifactId = Guid.NewGuid() };
            var request = new RenderEditingPage(changedPage.Id, i + 2, 110, 110, Purpose: DocumentRenderPurpose.Thumbnail);
            keys[0] = Call("Capture", owner, request, new EditingAnnotationView(), changedPage)!;
            Call("Put", keys[0], new PageFrame(1000, 110, 110, new byte[110 * 110 * 4], 0) { Purpose = PageRenderPurpose.Thumbnail });
        }
        Call("RemoveFullPages", owner);
        foreach (var key in keys.AsEnumerable().Reverse())
        {
            object?[] args = [key, null];
            Assert.True((bool)Call("TryGet", args)!);
            Assert.NotNull(args[1]);
        }
        Assert.Equal((1000L * 110 * 110 * 4, 1000), Call("Stats", DocumentRenderPurpose.Thumbnail));
        Call("RemoveOwner", owner);
        Assert.Equal((0L, 0), Call("Stats", DocumentRenderPurpose.Thumbnail));
    }
    private static EditingPage Page() => new(Guid.NewGuid(), Guid.NewGuid(), 0, new(100, 200, 96, 96, EditingCoordinateSpace.Pixels), new(0), new(0, 0, 100, 200));
    [Fact]
    public void ThumbnailCacheIgnoresRevisionViewAndOutputLayersButKeepsEveryPhysicalIdentity()
    {
        var type = typeof(DocumentEditingSession).Assembly.GetType("DocView.Application.EditingRenditionCache", true)!;
        var cache = Activator.CreateInstance(type, BindingFlags.NonPublic | BindingFlags.Instance, null, [null], null)!;
        var page = Page(); var owner = Guid.NewGuid();
        object? Call(string name, params object?[] args) => type.GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(cache, args);
        object? Capture(RenderEditingPage r, EditingPage p, Guid? o = null) => Call("Capture", o ?? owner, r, new EditingAnnotationView(), p);
        bool Hit(object key, out object? frame) { object?[] args = [key, null]; bool hit = (bool)Call("TryGet", args)!; frame = args[1]; return hit; }
        var request = new RenderEditingPage(page.Id, 1, 240, 320, Purpose: DocumentRenderPurpose.Thumbnail);
        var key = Capture(request, page)!;
        var frame = new PageFrame(1, 1, 1, [0, 0, 0, 255], 0) { Purpose = PageRenderPurpose.Thumbnail };
        Call("Put", key, frame);
        Assert.Null(Capture(request with { Purpose = DocumentRenderPurpose.Page }, page)); // Full cache stays OFF.
        Assert.Equal(key, Capture(request with { ExpectedRevision = 200 }, page with { AnnotationOutput = EditingAnnotationOutput.Burn }));
        Call("RemoveFullPages", owner); Assert.True(Hit(key, out var retained)); Assert.Same(frame, retained);
        EditingPage[] physical = [page with { ArtifactId = Guid.NewGuid() }, page with { SourcePageIndex = 1 },
            page with { Transform = new(1) }, page with { Transform = new(0, true) }, page with { Transform = new(0, false, true) },
            page with { Crop = new(1, 1, 99, 199) }, page with { Color = EditingColorMode.Grayscale }, page with { IsIncluded = false },
            page with { Geometry = new(100, 200, 300, 300, EditingCoordinateSpace.Pixels) }];
        foreach (var changed in physical) { var other = Capture(request, changed)!; Assert.NotEqual(key, other); Assert.False(Hit(other, out _)); }
        Assert.NotEqual(key, Capture(request, page, Guid.NewGuid()));
        Assert.NotEqual(key, Capture(request with { MaxWidth = 120 }, page));
        Assert.IsType<InvalidDataException>(Assert.Throws<TargetInvocationException>(() => { Call("Put", key, frame with { Purpose = PageRenderPurpose.Page }); }).InnerException);
        Call("RemoveOwner", owner); Assert.False(Hit(key, out _)); Assert.Equal((0L, 0), Call("Stats", DocumentRenderPurpose.Thumbnail));
    }
}
