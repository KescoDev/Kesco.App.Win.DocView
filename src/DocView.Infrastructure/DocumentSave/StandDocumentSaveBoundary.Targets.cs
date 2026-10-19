using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

public sealed partial class StandDocumentSaveBoundary : IDocumentSaveTargetCatalog
{
    /// <inheritdoc />
    public async Task<DocumentSaveTargetPage> ReadPageAsync(DocumentReadContext origin, int offset, CancellationToken token)
    {
        if (origin is not SimulatorDocumentContext stand || offset < 0 || offset > 256 || offset % 32 != 0)
            throw new ArgumentException("Invalid standalone target page.");
        // Существующий строгий частный каталог ограничен 256 документами; без отдельного хранилища списков и чтения файла.
        var documents = await ReadDocumentsAsync(stand, token).ConfigureAwait(false);
        return new(documents.Skip(offset).Take(32).ToImmutableArray(), offset, documents.Length > offset + 32);
    }

    /// <inheritdoc />
    public Task<DocumentMergeFacts?> ReadTargetAsync(DocumentReadContext origin, int documentId, CancellationToken token) =>
        ReadDeletionFactsAsync(origin, documentId, token);
}
