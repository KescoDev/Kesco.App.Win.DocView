using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Одна попытка операции подписи с различением подтверждённого результата и согласования.</summary>
public sealed class SignatureRefreshEventArgs57(DocumentSignatureScope scope, bool committed, bool removal) : EventArgs
{
    public DocumentSignatureScope Scope { get; } = scope;
    public bool Committed { get; } = committed;
    public bool Removal { get; } = removal;
}
