namespace DocView.Imaging;

/// <summary>The selected archive copy contradicts authorized database size/format/pages metadata; do not disguise it as a missing file.</summary>
/// <remarks>Only the isolated worker sees this exception. It emits a stable safe code, without file paths or codec content.</remarks>
public sealed class FileMetadataMismatchException:Exception
{
    /// <summary>Creates a content-integrity error without sensitive filesystem diagnostics.</summary>
    public FileMetadataMismatchException():base("Image file does not match its metadata."){}
    /// <summary>Read/render mismatch facts from the protected source handle, without its path.</summary>
    public DocView.Imaging.Contracts.PageFailureDiagnostic? Diagnostic { get; init; }
}
