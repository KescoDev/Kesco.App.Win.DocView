using System.Globalization;
using System.Net;
using System.Text;

namespace DocView.Presentation.Core;

/// <summary>Pure clipboard payload construction; never resolves addresses or serializes legacy CLR objects.</summary>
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
        string fragment = "<a href=\"" + WebUtility.HtmlEncode(address) + "\">" + WebUtility.HtmlEncode(caption) + "</a>";
        int start = Encoding.UTF8.GetByteCount(string.Format(CultureInfo.InvariantCulture, header, 0, 0, 0, 0));
        int from = start + Encoding.UTF8.GetByteCount(prefix), to = from + Encoding.UTF8.GetByteCount(fragment);
        return string.Format(CultureInfo.InvariantCulture, header, start, to + Encoding.UTF8.GetByteCount(suffix), from, to) + prefix + fragment + suffix;
    }
}
