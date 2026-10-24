using System.Collections.Immutable;
using System.Net;
using System.Text.RegularExpressions;

namespace DocView.Domain;

/// <summary>Bounded immutable inline image owned by a captured compose intent, never a remote URL or file path.</summary>
public sealed record MailInlineResource(string ContentId, string ContentType, ImmutableArray<byte> Bytes)
{
    /// <summary>Private image identifiers and bytes must not appear in incidental diagnostics.</summary>
    public override string ToString() => nameof(MailInlineResource);

    /// <summary>Captures only resources still referenced after edits; the editor retains originals for undo.</summary>
    public static ImmutableArray<MailInlineResource> Capture(string html, ImmutableArray<MailInlineResource> resources)
    {
        if (html is null || html.Length > 2 * 1024 * 1024 || resources.IsDefault) return resources;
        var references = References(html);
        return [.. resources.Where(x => x is null || references.Contains(x.ContentId))];
    }

    private static HashSet<string> References(string html)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal); string? hidden = null;
        // Tokenize complete attributes so CID-looking prose, comments and quoted titles are not resources.
        foreach (Match tag in Regex.Matches(html, @"<!--[\s\S]*?-->|<(?<end>/?)(?<tag>[A-Za-z][A-Za-z0-9:-]*)\b(?<attrs>(?:[^>""']|""[^""]*""|'[^']*')*)>", RegexOptions.NonBacktracking))
        {
            string name = tag.Groups["tag"].Value.ToLowerInvariant(); bool end = tag.Groups["end"].Value == "/";
            if (hidden is not null) { if (end && name == hidden) hidden = null; continue; }
            if (!end && name is "script" or "style" or "textarea") { hidden = name; continue; }
            if (end || name != "img") continue;
            foreach (Match attribute in Regex.Matches(tag.Groups["attrs"].Value, @"(?<name>[A-Za-z_:][A-Za-z0-9_:.-]*)\s*=\s*(?:""(?<value>[^""]*)""|'(?<value>[^']*)'|(?<value>[^\s>]+))", RegexOptions.NonBacktracking))
            {
                if (!attribute.Groups["name"].Value.Equals("src", StringComparison.OrdinalIgnoreCase)) continue;
                string source = WebUtility.HtmlDecode(attribute.Groups["value"].Value);
                if (source.StartsWith("cid:", StringComparison.OrdinalIgnoreCase)) ids.Add(source[4..]);
            }
        }
        return ids;
    }

    /// <summary>Requires unique bounded resources and resolves every CID in the actual captured HTML.</summary>
    public static bool Validate(string html, ImmutableArray<MailInlineResource> resources)
    {
        if (resources.IsDefault || resources.Length > 32 || resources.Any(x => x is null ||
            x.ContentId is not { Length: > 0 and <= 128 } || x.ContentId.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not '.' and not '_' and not '-' and not '@') ||
            x.ContentType is not ("image/png" or "image/jpeg" or "image/gif" or "image/bmp") || x.Bytes.IsDefaultOrEmpty || x.Bytes.Length > 2 * 1024 * 1024) ||
            resources.Sum(x => (long)x.Bytes.Length) > 8 * 1024 * 1024 ||
            resources.Select(x => x.ContentId).Distinct(StringComparer.Ordinal).Count() != resources.Length) return false;
        var referenced = References(html);
        return referenced.SetEquals(resources.Select(x => x.ContentId));
    }
}
