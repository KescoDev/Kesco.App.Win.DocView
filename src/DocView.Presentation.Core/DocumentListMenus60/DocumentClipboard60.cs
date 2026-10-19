using System.Globalization;
using System.Net;
using System.Text;

namespace DocView.Presentation.Core;

/// <summary>Чистое построение данных буфера обмена без разрешения адресов и сериализации прежних объектов CLR.</summary>
public static class DocumentClipboard60
{
    public static string Codes(IReadOnlyList<int> ids)
    {
        if (ids.Count == 0 || ids.Any(id => id <= 0)) throw new ArgumentException("Positive document identities required.");
        return string.Join(",", ids.Select(id => id.ToString(CultureInfo.InvariantCulture)));
    }

    public static string HtmlLink(string address, string caption)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
            throw new ArgumentException("HTTP document address required.");
        const string header = "Version:0.9\r\nStartHTML:{0:D10}\r\nEndHTML:{1:D10}\r\nStartFragment:{2:D10}\r\nEndFragment:{3:D10}\r\n";
        const string prefix = "<html><body><!--StartFragment-->";
        const string suffix = "<!--EndFragment--></body></html>";
        // Framework WinForms reads CF_HTML using the system ANSI encoding. ASCII
        // entities retain Unicode text there as well as in UTF-8-aware consumers.
        string fragment = "<a href=\"" + EncodeHtmlAscii(address) + "\">" + EncodeHtmlAscii(caption) + "</a>";
        int start = Encoding.UTF8.GetByteCount(string.Format(CultureInfo.InvariantCulture, header, 0, 0, 0, 0));
        int from = start + Encoding.UTF8.GetByteCount(prefix), to = from + Encoding.UTF8.GetByteCount(fragment);
        return string.Format(CultureInfo.InvariantCulture, header, start, to + Encoding.UTF8.GetByteCount(suffix), from, to) + prefix + fragment + suffix;
    }

    private static string EncodeHtmlAscii(string value)
    {
        var result = new StringBuilder();
        foreach (var rune in WebUtility.HtmlEncode(value).EnumerateRunes())
            if (rune.IsAscii) result.Append((char)rune.Value);
            else result.Append("&#").Append(rune.Value.ToString(CultureInfo.InvariantCulture)).Append(';');
        return result.ToString();
    }
}
