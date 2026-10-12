namespace DocView.Application;

/// <summary>Content-free validation facts retained independently of the sanitized user-facing exception.</summary>
public sealed record DocumentStampReadDiagnostic(string Stage, string Reason, int? SignatureId = null,
    long? Expected = null, long? Actual = null)
{
    /// <summary>Primary exception (including its original inner chain) is retained privately; never serialized to logs.</summary>
    public const string PrimaryFailureKey = "DocView.Stamp.PrimaryFailure";
    /// <summary>Stable typed diagnostic entry on both primary and presentation exceptions.</summary>
    public const string DiagnosticKey = "DocView.Stamp.Diagnostic";
    internal static InvalidDataException Invalid(string stage, string reason, int? signature = null, long? expected = null, long? actual = null)
    {
        var error = new InvalidDataException("Stamp validation: " + reason);
        error.Data[DiagnosticKey] = new DocumentStampReadDiagnostic(stage, reason, signature, expected, actual);
        return error;
    }
    internal static DocumentContentException Preserve(string message, Exception primary, string operation)
    {
        var error = new DocumentContentException(message);
        error.Data[PrimaryFailureKey] = primary;
        error.Data[DiagnosticKey] = primary.Data[DiagnosticKey] as DocumentStampReadDiagnostic ?? new(operation, primary.GetType().Name);
        return error;
    }
}
