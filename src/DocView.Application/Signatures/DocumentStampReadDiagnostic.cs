namespace DocView.Application;

/// <summary>Проверочные сведения без содержимого, удерживаемые отдельно от безопасного пользовательского исключения.</summary>
public sealed record DocumentStampReadDiagnostic(string Stage, string Reason, int? SignatureId = null,
    long? Expected = null, long? Actual = null)
{
    /// <summary>Основное исключение с исходной цепочкой вложенных причин удерживается закрыто; в журналы не сериализуется.</summary>
    public const string PrimaryFailureKey = "DocView.Stamp.PrimaryFailure";
    /// <summary>Постоянная типизированная диагностическая запись основного и пользовательского исключений.</summary>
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
