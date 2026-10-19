namespace DocView.Imaging;

/// <summary>Stops preview instead of silently omitting legacy annotations or interactive form content.</summary>
public sealed class UnsupportedDocumentFeaturesException(DocView.Imaging.Contracts.NativeOutputRefusal reason =
    DocView.Imaging.Contracts.NativeOutputRefusal.Unspecified) : NotSupportedException("Document requires an unsupported content renderer.")
{
    /// <summary>Optional typed output admission reason, without document content.</summary>
    public DocView.Imaging.Contracts.NativeOutputRefusal Reason { get; } = reason;
    /// <summary>Read/render-only technical reason, independent of output admission and source contents.</summary>
    public DocView.Imaging.Contracts.PageFailureDiagnostic? Diagnostic { get; init; }
}
