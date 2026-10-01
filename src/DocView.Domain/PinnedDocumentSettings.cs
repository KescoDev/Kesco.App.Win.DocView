using System.Globalization;

namespace DocView.Domain;

/// <summary>Original owner-scoped pinned document setting, with a strict 1000-byte ASCII storage contract.</summary>
/// <remarks>Missing/inaccessible documents remain in the snapshot until explicit removal. Parsing never silently
/// discards a malformed token. The raw source is preserved for compare-and-swap against another window's edits.</remarks>
public sealed class PinnedDocumentSettings
{
    /// <summary>Exact persisted value, independent of display sorting or directory availability.</summary>
    public string Original {get;}
    /// <summary>Unique positive document identities in stored order; caller cannot mutate this collection.</summary>
    public IReadOnlyList<int> DocumentIds {get;}
    /// <summary>Validates existing comma-separated IDs without replacing corrupt data by an empty setting.</summary>
    public PinnedDocumentSettings(string original)
    {
        if(original is null||original.Length>1000||original.Any(c=>c>127))throw new ArgumentException("Invalid pinned document setting.");
        var ids=new List<int>();foreach(string token in original.Length==0?[]:original.Split(','))
        {if(!int.TryParse(token,NumberStyles.None,CultureInfo.InvariantCulture,out int id)||id<=0)throw new ArgumentException("Invalid pinned document identity.");if(!ids.Contains(id))ids.Add(id);}
        Original=original;DocumentIds=ids.AsReadOnly();
    }
    /// <summary>Produces an explicit edit; the storage bound is revalidated before any write.</summary>
    public PinnedDocumentSettings With(int documentId,bool present)
    {ArgumentOutOfRangeException.ThrowIfNegativeOrZero(documentId);var ids=DocumentIds.Where(x=>present||x!=documentId).ToList();if(present&&!ids.Contains(documentId))ids.Add(documentId);return new(string.Join(',',ids));}
}
