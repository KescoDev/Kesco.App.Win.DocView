namespace DocView.Imaging.Contracts;

/// <summary>Successful PDFium request counters/timings only; source access and transport time are separate.</summary>
public sealed record PdfPageDiagnostics(int DocumentOpens, double DocumentOpenMilliseconds, double PageOpenMilliseconds, double RasterMilliseconds)
{
    /// <summary>Request-local readonly section mapping, before PDFium is entered; null from older workers.</summary>
    public double? SourceViewMilliseconds { get; init; }
    /// <summary>Bounded source-header validation before PDFium is entered; null from older workers.</summary>
    public double? SourceValidationMilliseconds { get; init; }
    /// <summary>Decoder entry through successful frame construction, excluding transport and source-view disposal.</summary>
    public double? WorkerRenderMilliseconds { get; init; }
    /// <summary>Actual custom-reader callback calls/bytes in this request; null for the path/memory PDF APIs.</summary>
    public long? SourceReadCalls { get; init; }
    /// <summary>Bytes copied by PDFium's custom reader, including overlapping requested ranges.</summary>
    public long? SourceReadBytes { get; init; }
    /// <summary>Rejects unbounded/nonfinite transport counters independently of the image payload.</summary>
    public void Validate()
    {
        if (DocumentOpens is < 0 or > 1 || new[] { DocumentOpenMilliseconds, PageOpenMilliseconds, RasterMilliseconds }
            .Any(value => !double.IsFinite(value) || value < 0 || value > 120000))
            throw new InvalidDataException("Invalid PDF page diagnostics.");
        foreach (var value in new[] { SourceViewMilliseconds, SourceValidationMilliseconds, WorkerRenderMilliseconds })
            if (value is { } milliseconds && (!double.IsFinite(milliseconds) || milliseconds < 0 || milliseconds > 120000))
                throw new InvalidDataException("Invalid PDF source timing.");
        if (SourceReadCalls is < 0 || SourceReadBytes is < 0 || SourceReadCalls.HasValue != SourceReadBytes.HasValue)
            throw new InvalidDataException("Invalid PDF reader counters.");
    }
}
