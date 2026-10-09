namespace DocView.Application;

/// <summary>Finished PDF prepared under the original Print authority, layout and audit contract.</summary>
/// <remarks>The producer owns the stream and holds until release; the consumer must not reopen a source path.
/// All selected pages, crop, annotations and physical layout are already rendered into these exact PDF bytes.</remarks>
public interface IPreparedPdf24Print : IPreparedPrint
{
    /// <summary>Read-only position-zero finished PDF borrow.</summary>
    Stream Pdf { get; }
    /// <summary>Verified exact prepared length, bounded by the consumer.</summary>
    long PdfLength { get; }
}
