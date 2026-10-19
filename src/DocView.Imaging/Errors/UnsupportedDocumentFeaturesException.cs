namespace DocView.Imaging;

/// <summary>Останавливает просмотр вместо скрытого пропуска прежних аннотаций и содержимого интерактивной формы.</summary>
public sealed class UnsupportedDocumentFeaturesException(DocView.Imaging.Contracts.NativeOutputRefusal reason =
    DocView.Imaging.Contracts.NativeOutputRefusal.Unspecified) : NotSupportedException("Document requires an unsupported content renderer.")
{
    /// <summary>Необязательная типизированная причина допуска вывода без содержимого документа.</summary>
    public DocView.Imaging.Contracts.NativeOutputRefusal Reason { get; } = reason;
    /// <summary>Техническая причина только чтения и отрисовки, независимая от допуска вывода и содержимого источника.</summary>
    public DocView.Imaging.Contracts.PageFailureDiagnostic? Diagnostic { get; init; }
}
