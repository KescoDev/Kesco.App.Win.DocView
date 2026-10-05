namespace DocView.Imaging.Contracts;

/// <summary>Independent native PDF/TIFF reopen facts; private digest is integrity evidence, never a saved-document permission.</summary>
public sealed record StoredDocumentInspection(string Format, int Pages, long Bytes, string Sha256)
{
    /// <summary>Excludes the private file digest from accidental diagnostic formatting.</summary>
    public override string ToString() => nameof(StoredDocumentInspection);
}
