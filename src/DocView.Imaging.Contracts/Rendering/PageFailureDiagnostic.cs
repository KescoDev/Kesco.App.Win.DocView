namespace DocView.Imaging.Contracts;

/// <summary>Bounded technical refusal facts. No source path, annotation text, font name or codec message.</summary>
public sealed record PageFailureDiagnostic(string Stage, string Reason, string? Feature = null,
    long? Expected = null, long? Actual = null, int? MarkOrdinal = null, uint? MarkKind = null,
    int? CodePage = null, int? Orientation = null, int? BitsPerSample = null, uint? Compression = null,
    string? ExpectedFormat = null, string? ActualFormat = null)
{
    /// <summary>Private exception carrier used by read/render stages before crossing the worker boundary.</summary>
    public const string ExceptionDataKey = "DocView.Page.ReadFailure";
    /// <summary>Compiled backend label retained even when its DLL cannot be loaded.</summary>
    public string? Backend { get; init; }
    /// <summary>Numeric failure identity, including Windows sharing violations, without an unsafe OS message.</summary>
    public int? HResult { get; init; }
    /// <summary>Exact checked framing invariant, not annotation contents.</summary>
    public WangBoundsDiagnostic? WangBounds { get; init; }
    /// <summary>Explicit profile provenance; Unknown means no encoding was inferred.</summary>
    public string? CodePageSource { get; init; }
    /// <summary>Bounded encoded field length; does not contain its text.</summary>
    public int? EncodedFieldBytes { get; init; }
    /// <summary>Closed structural field identifier (FontFace, OiGroup, OiIndex or OiAnText).</summary>
    public string? EncodingField { get; init; }
    /// <summary>Wang framing identity, distinct from a failed length invariant.</summary>
    public uint? WangHeader { get; init; }
    /// <summary>Actual integer-width marker.</summary>
    public uint? WangIntegerWidth { get; init; }
    /// <summary>Known filesystem kind on a failed open; Unknown means metadata access also failed.</summary>
    public string? SourceObjectKind { get; init; }
    /// <summary>Validates even diagnostics before logging a private-worker response.</summary>
    public void Validate()
    {
        if (!Code(Stage) || !Code(Reason) || Feature is not null && !Code(Feature) ||
            ExpectedFormat is not null && !NativeSourceFormat.IsSupported(ExpectedFormat) ||
            ActualFormat is not null && ActualFormat != "Unknown" && !NativeSourceFormat.IsSupported(ActualFormat) ||
            MarkOrdinal is < 0 || CodePage is < 0 || BitsPerSample is < 0 ||
            Backend is not (null or "Managed" or "Native" or "Unknown"))
            throw new InvalidDataException("Invalid page failure diagnostic.");
        if (CodePageSource is not (null or "ExplicitArchiveProfile" or "Unknown") || EncodedFieldBytes is < 0 or > 64000 ||
            EncodingField is not (null or "FontFace" or "OiGroup" or "OiIndex" or "OiAnText"))
            throw new InvalidDataException("Invalid encoding diagnostic.");
        if (SourceObjectKind is not (null or "File" or "Directory" or "Missing" or "Unknown")) throw new InvalidDataException("Invalid source kind.");
    }
    private static bool Code(string? value) => value is { Length: > 0 and <= 96 } &&
        value.All(c => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '.' or '_');
}
