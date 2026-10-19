using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>Явный допуск реального удаления изображения до совместного подключения исходного RPC, устойчивого намерения и независимого серверного подтверждения.</summary>
/// <remarks>Does not call SQL, stage files, write audit/deleted-table fields or substitute standalone IDs.
/// Known procedure source is insufficient to enable a write without recovery/proof ownership.</remarks>
public sealed class UnavailableNativeImageDeletionBoundary : IDocumentImageDeletionBoundary
{
    /// <inheritdoc />
    public DocumentSaveBackend Backend => DocumentSaveBackend.NativeArchive;
    /// <inheritdoc />
    public bool CanDeleteImages => false;
    /// <inheritdoc />
    public Task<DocumentMergeFacts?> ReadDeletionFactsAsync(DocumentReadContext origin, int documentId, CancellationToken token) =>
        Task.FromException<DocumentMergeFacts?>(new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable));
    /// <inheritdoc />
    public Task<DocumentImageDeletionResult> DeleteImageOnceAsync(DocumentImageDeletionRequest request, CancellationToken token) =>
        Task.FromException<DocumentImageDeletionResult>(new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable));
    /// <inheritdoc />
    public Task<DocumentImageDeletionReceipt?> RecoverImageDeletionAsync(DocumentReadContext origin, Guid operationId, CancellationToken token) =>
        Task.FromException<DocumentImageDeletionReceipt?>(new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable));
}
