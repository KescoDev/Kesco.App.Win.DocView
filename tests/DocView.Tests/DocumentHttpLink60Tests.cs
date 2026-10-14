using DocView.Application;
using Xunit;

namespace DocView.Tests;

public sealed class DocumentHttpLink60Tests
{
    [Theory]
    [InlineData("https://archive.test/view", "https://archive.test/view?docid=119")]
    [InlineData("https://archive.test/view?", "https://archive.test/view?docid=119")]
    [InlineData("https://archive.test/view?mode=a%20b&DocID=#page", "https://archive.test/view?mode=a%20b&docid=119#page")]
    [InlineData("https://archive.test/view?docid=4&docid=7&mode=x", "https://archive.test/view?docid=119&mode=x")]
    public void UsesCapturedIdentityAndPreservesUnrelatedParameters(string template, string expected)
        => Assert.Equal(expected, DocumentHttpLink60.Build(template, 119));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("/view")]
    [InlineData("file:///C:/view")]
    public void MissingHttpConfigurationDoesNotInventAddress(string? template)
        => Assert.Null(DocumentHttpLink60.Build(template, 119));

    [Fact]
    public void ImageIdentityPrecedesFragmentAndReplacesOldValue()
        => Assert.Equal("https://archive.test/?imageID=8&docid=119#page",
            DocumentHttpLink60.Build("https://archive.test/?imageID=2#page", 119, 8));
}
