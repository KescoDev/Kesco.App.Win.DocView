namespace DocView.Imaging;

/// <summary>Stops preview instead of silently omitting legacy annotations or interactive form content.</summary>
public sealed class UnsupportedDocumentFeaturesException() : NotSupportedException("Document requires an unsupported content renderer.");
