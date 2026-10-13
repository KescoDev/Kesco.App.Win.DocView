using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>One attempted signature operation, distinguishing a confirmed receipt from reconciliation.</summary>
public sealed class SignatureRefreshEventArgs57(DocumentSignatureScope scope, bool committed, bool removal) : EventArgs
{
    public DocumentSignatureScope Scope { get; } = scope;
    public bool Committed { get; } = committed;
    public bool Removal { get; } = removal;
}
