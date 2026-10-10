using DocView.Presentation.Core;

namespace DocView.Tests;

public sealed class ManagementScreenBufferTests
{
    [Fact]
    public void IdenticalSamplesDoNotPaintAndChangedRowsAreClearedPrecisely()
    {
        var buffer = new ManagementScreenBuffer();
        Assert.Equal(3, buffer.Update(["title", "status", "tail"], 10, 3).Count);
        Assert.Empty(buffer.Update(["title", "status", "tail"], 10, 3));
        var updates = buffer.Update(["title", "ok"], 10, 3);
        Assert.Equal(new[] { 1, 2 }, updates.Select(row => row.Row));
        Assert.Equal("ok        ", updates[0].Text); Assert.Equal(new string(' ', 10), updates[1].Text);
        Assert.Empty(buffer.Update(["title", "ok"], 10, 3));
        buffer.Invalidate(); Assert.Equal(3, buffer.Update(["title", "ok"], 10, 3).Count);
    }
    [Fact]
    public void ResizeClipsRowsAndRepaintsOnlyTheBoundedScreen()
    {
        var buffer = new ManagementScreenBuffer(); buffer.Update(["abcdef", "second", "offscreen"], 10, 3);
        var rows = buffer.Update(["abcdef", "second", "offscreen"], 4, 2);
        Assert.Equal(new[] { "abcd", "seco" }, rows.Select(row => row.Text));
        Assert.Empty(buffer.Update(["abcdef", "second", "offscreen"], 4, 2));
    }
}
