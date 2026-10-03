using DocView.Domain;

namespace DocView.Application;

/// <summary>Private confirmed-preview facts that the provider must recheck atomically before inserting a DB stamp.</summary>
/// <remarks>Regular definition bytes/caption are exact immutable captured values, never logged. Internal marks
/// have neither. StoredPageRotation is independent of temporary viewport rotation. This record does not prove
/// that an editing session was saved; Application must supply a clean source or actual B13 save receipt.</remarks>
public sealed record DocumentStampWriteGuard(int StoredPageRotation, ReadOnlyMemory<byte> DefinitionBytes, string? DefinitionCaption);

/// <summary>Single-transaction existing-image stamp insertion with exact selected-artwork and page-coordinate guards.</summary>
/// <remarks>Caller owns the task and immutable input through completion. Provider independently rechecks all
/// B11 source/authority/signature facts and guards under locks, preserves server triggers, and returns actual
/// actor/identity/time/angle. No automatic retry: an uncertain receipt must be reconciled. No file save is performed.</remarks>
public interface IDocumentStampPlacementStore
{
    /// <summary>Inserts one ordinary/DSP stamp for the actual actor; rejected guards cause no mutation.</summary>
    Task<DocumentSignatureReceipt> AddStampAsync(DocumentSignatureSnapshot expected, DocumentSignatureIntent intent,
        DocumentStampWriteGuard guard, CancellationToken token);
}
