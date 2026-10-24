using DocView.Domain;

namespace DocView.Tests.Mail;

public sealed class MailInlineResourceTests
{
    [Theory]
    [InlineData("<p>Use cid:example as an identifier</p>")]
    [InlineData("<p title='cid:example'>text</p>")]
    [InlineData("<!-- <img src='cid:example'> -->")]
    [InlineData("<script>var example=\"<img src='cid:example'>\";</script>")]
    [InlineData("<img title=\"src='cid:example'\" src='https://example.invalid/image.png'>")]
    public void CidLookingTextIsNotAnInlineResource(string html) => Assert.True(MailInlineResource.Validate(html, []));

    [Theory]
    [InlineData("<img src='cid:fixture.image'>")]
    [InlineData("<IMG alt='quoted > character' SRC=\"CID:fixture.image\">")]
    [InlineData("<img src=cid:fixture.image>")]
    [InlineData("<img src='cid:fixture&#46;image'>")]
    public void ActualImageReferencesRequireExactResources(string html)
    {
        Assert.False(MailInlineResource.Validate(html, []));
        Assert.True(MailInlineResource.Validate(html, [new("fixture.image", "image/png", [1])]));
        Assert.False(MailInlineResource.Validate(html, [new("other", "image/png", [1])]));
    }

    [Fact]
    public void CaptureRemovesDeletedImagesWithoutMutatingResourcesRetainedForUndo()
    {
        System.Collections.Immutable.ImmutableArray<MailInlineResource> resources = [new("one", "image/png", [1]), new("two", "image/png", [2])];
        var captured = MailInlineResource.Capture("<p>cid:two was deleted<img src='cid:one'></p>", resources);
        Assert.Single(captured); Assert.Equal("one", captured[0].ContentId); Assert.Equal(2, resources.Length);
        Assert.True(MailInlineResource.Validate("<img src='cid:one'>", captured));
    }
}
