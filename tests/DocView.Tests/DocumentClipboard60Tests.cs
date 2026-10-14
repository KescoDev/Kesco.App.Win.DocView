using System.Text;
using System.Text.RegularExpressions;
using DocView.Presentation.Core;

namespace DocView.Tests;

public sealed class DocumentClipboard60Tests
{
    [Fact]
    public void HtmlOffsetsUseUtf8BytesAndEncodeCaptionAndAddress()
    {
        const string caption = "Письмо <№1> & ответ 😀";
        string html = DocumentClipboard60.HtmlLink("https://example.test/doc?docid=123&imageID=4", caption);
        byte[] bytes = Encoding.UTF8.GetBytes(html);
        int Offset(string name) => int.Parse(Regex.Match(html, name + @":(\d+)").Groups[1].Value);
        int start = Offset("StartFragment"), end = Offset("EndFragment");
        string fragment = Encoding.UTF8.GetString(bytes[start..end]);
        Assert.StartsWith("<a href=", fragment);
        Assert.EndsWith("</a>", fragment);
        Assert.Contains("&amp;imageID=4", fragment);
        Assert.Contains("&lt;", fragment);
        Assert.All(html, character => Assert.True(char.IsAscii(character)));
        Assert.Equal(caption, System.Net.WebUtility.HtmlDecode(fragment[(fragment.IndexOf('>') + 1)..^4]));
        Assert.Equal(bytes.Length, Offset("EndHTML"));
        Assert.StartsWith("<html>", Encoding.UTF8.GetString(bytes[Offset("StartHTML")..]));
    }

    [Fact]
    public void CodesPreserveCapturedSelectionOrderAndRejectNonDocumentIds()
    {
        Assert.Equal("8,2,17", DocumentClipboard60.Codes([8, 2, 17]));
        Assert.Throws<ArgumentException>(() => DocumentClipboard60.Codes([0]));
        Assert.Throws<ArgumentException>(() => DocumentClipboard60.HtmlLink("javascript:alert(1)", "test"));
    }
}
