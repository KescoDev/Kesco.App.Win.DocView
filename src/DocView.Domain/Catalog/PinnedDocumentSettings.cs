using System.Globalization;

namespace DocView.Domain;

/// <summary>Original owner-scoped pinned setting; canonical new values retain the existing 1000-byte ASCII contract.</summary>
/// <remarks>Legacy integer formatting is accepted on read. Malformed tokens remain in the original snapshot,
/// produce an explicit diagnostic and block edits (DIV-037); valid visible IDs still load. Missing/inaccessible
/// documents are retained until explicit removal. The raw source is preserved for compare-and-swap.</remarks>
public sealed class PinnedDocumentSettings
{
    /// <summary>Exact persisted value, independent of display sorting or directory availability.</summary>
    public string Original {get;}
    /// <summary>Unique positive document identities in stored order; caller cannot mutate this collection.</summary>
    public IReadOnlyList<int> DocumentIds {get;}
    /// <summary>The original contains invalid/nonpositive identities; writes must not silently discard them.</summary>
    public bool HasMalformedTokens {get;}
    /// <summary>Reads positive legacy-formatted identities while preserving any corrupt tokens for explicit diagnosis.</summary>
    public PinnedDocumentSettings(string original)
    {
        if(original is null||original.Length>1000)throw new ArgumentException("Invalid pinned document setting.");
        var ids=new List<int>();foreach(string token in original.Length==0?[]:original.Split(','))
        {
            if(token.Length==0)continue;
            if(!int.TryParse(token,NumberStyles.Integer,CultureInfo.InvariantCulture,out int id)||id<=0){HasMalformedTokens=true;continue;}
            if(!ids.Contains(id))ids.Add(id);
        }
        Original=original;DocumentIds=ids.AsReadOnly();
    }
    /// <summary>Produces an explicit edit; the storage bound is revalidated before any write.</summary>
    public PinnedDocumentSettings With(int documentId,bool present)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(documentId);
        if(HasMalformedTokens)throw new InvalidOperationException("Malformed pinned settings must be diagnosed before editing.");
        if(DocumentIds.Contains(documentId)==present)return this;
        var ids=DocumentIds.Where(x=>present||x!=documentId).ToList();if(present)ids.Add(documentId);return new(string.Join(',',ids));
    }
    /// <summary>Protects Application and direct provider writes: corrupt originals require diagnosis, changed values must be canonical.</summary>
    public static void ValidateEdit(PinnedDocumentSettings value,PinnedDocumentSettings expected)
    {
        ArgumentNullException.ThrowIfNull(value);ArgumentNullException.ThrowIfNull(expected);
        if(value.HasMalformedTokens||expected.HasMalformedTokens||value.Original!=expected.Original&&value.Original!=string.Join(',',value.DocumentIds))
            throw new ArgumentException("Pinned settings cannot be silently repaired or saved with invalid formatting.");
    }
}
