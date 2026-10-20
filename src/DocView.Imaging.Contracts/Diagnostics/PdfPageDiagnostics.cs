namespace DocView.Imaging.Contracts;

/// <summary>Successful PDFium request counters/timings only; source access and transport time are separate.</summary>
public sealed record PdfPageDiagnostics(int DocumentOpens, double DocumentOpenMilliseconds, double PageOpenMilliseconds, double RasterMilliseconds)
{
    /// <summary>Rejects unbounded/nonfinite transport counters independently of the image payload.</summary>
    public void Validate()
    {
        if (DocumentOpens is < 0 or > 1 || new[] { DocumentOpenMilliseconds, PageOpenMilliseconds, RasterMilliseconds }
            .Any(value => !double.IsFinite(value) || value < 0 || value > 120000))
            throw new InvalidDataException("Invalid PDF page diagnostics.");
    }
}
