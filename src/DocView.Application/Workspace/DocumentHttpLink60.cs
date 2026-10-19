using System.Globalization;

namespace DocView.Application;

/// <summary>Original Documents URL configuration; admitted independently of menu rendering.</summary>
public interface IDocumentHttpLinkReader
{
    /// <summary>Returns the configured template, or null when no address is configured.</summary>
    Task<string?> ReadTemplateAsync(CancellationToken token);
}

/// <summary>Builds a document link from an already admitted legacy URL without database work.</summary>
public static class DocumentHttpLink60
{
    /// <summary>Preserves unrelated query values and fragments; unavailable configuration remains unavailable.</summary>
    public static string? Build(string? template, int documentId, int? imageId = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(documentId);
        if (imageId.HasValue) ArgumentOutOfRangeException.ThrowIfNegativeOrZero(imageId.Value);
        template = template?.Trim();
        if (!Uri.TryCreate(template, UriKind.Absolute, out var address) ||
            address.Scheme is not ("http" or "https")) return null;
        int fragmentAt = template!.IndexOf('#');
        string fragment = fragmentAt < 0 ? "" : template[fragmentAt..];
        string main = fragmentAt < 0 ? template : template[..fragmentAt];
        int queryAt = main.IndexOf('?');
        string path = queryAt < 0 ? main : main[..queryAt];
        var parts = queryAt < 0 ? new List<string>() : main[(queryAt + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries).ToList();
        void Set(string key, int value)
        {
            string term = key + "=" + value.ToString(CultureInfo.InvariantCulture);
            int first = -1;
            for (int i = 0; i < parts.Count; i++)
            {
                int equals = parts[i].IndexOf('=');
                string name = equals < 0 ? parts[i] : parts[i][..equals];
                if (!name.Equals(key, StringComparison.OrdinalIgnoreCase)) continue;
                if (first < 0) { first = i; parts[i] = term; }
                else { parts.RemoveAt(i); i--; }
            }
            if (first < 0) parts.Add(term);
        }
        Set("docid", documentId);
        if (imageId.HasValue) Set("imageID", imageId.Value);
        return path + "?" + string.Join('&', parts) + fragment;
    }
}
