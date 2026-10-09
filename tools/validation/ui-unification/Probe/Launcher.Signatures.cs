using System.Reflection;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.UiUnification.Probe;

internal static partial class Launcher
{
    private static async Task SignatureDialogs(string caption)
    {
        var at = new DateTime(2026, 10, 8, 12, 0, 0, DateTimeKind.Utc);
        var date = new DateOnly(2026, 10, 8);
        var properties = new DocumentPropertySnapshot(1, 1, new(10, "Синтетический", "123", date, false, ""),
            at, 1, 1, at, at, [], [], false, true, 0, DocumentPropertyFields.All);
        var snapshot = new DocumentSignatureSnapshot(new(new DocumentNodeContext(1), 1, 10), properties,
            "synthetic-content", "synthetic-financial", 0, [], [new(1, "Сотрудник"), new(2, caption)], 2);
        var preferences = new SignaturePreferencesService(new ReadOnlyPreferences(), NullLogger<SignaturePreferencesService>.Instance);
        await using var choice = new SignatureEmployeeChoiceViewModel(snapshot, DocumentSignatureKind.Primary, false, preferences, NullLogger<SignatureEmployeeChoiceViewModel>.Instance);
        await Display("SignatureEmployeeChoiceWindow", choice);
        await Display("DocumentSignatureRemovalWindow", snapshot with { Scope = snapshot.Scope with { ImageId = null }, ConfirmationTransactionCount = 2 },
            new DocumentSignatureRow(1, 2, 2, at, DocumentSignatureKind.Final, "Подпись", caption, caption, true));
        var signatures = new DocumentSignatureService(new ReadOnlySignatures(snapshot), NullLogger<DocumentSignatureService>.Instance);
        var catalog = new DocumentStampCatalogService(signatures, new EmptyStamps(), NullLogger<DocumentStampCatalogService>.Instance);
        var placement = new DocumentStampPlacementService(catalog, signatures,
            DispatchProxy.Create<IStampBitmapDecoder, UnexpectedPort>(), DispatchProxy.Create<IInternalMarkArtwork, UnexpectedPort>(),
            NullLogger<DocumentStampPlacementService>.Instance);
        await using var stamp = new DocumentStampChoiceViewModel(snapshot, catalog, placement, NullLogger<DocumentStampChoiceViewModel>.Instance);
        await Display("DocumentStampChoiceWindow", stamp, NullLogger.Instance);
    }

    private sealed class ReadOnlyPreferences : ISignaturePreferencesStore
    {
        public Task<bool> ReadMessageOnEndSignAsync(CancellationToken token) => Task.FromResult(false);
        public Task WriteMessageOnEndSignAsync(bool value, CancellationToken token) => throw new InvalidOperationException("Unexpected write.");
    }

    private sealed class ReadOnlySignatures(DocumentSignatureSnapshot snapshot) : IDocumentSignatureStore
    {
        public Task<DocumentSignatureSnapshot?> ReadAsync(DocumentSignatureScope scope, CancellationToken token) => Task.FromResult<DocumentSignatureSnapshot?>(snapshot);
        public Task<string?> ReadMessageTextAsync(DocumentSignatureScope scope, DocumentSignatureKind kind, CancellationToken token) => Task.FromResult<string?>(null);
        public Task<DocumentSignatureReceipt> AddAsync(DocumentSignatureSnapshot expected, DocumentSignatureIntent intent, CancellationToken token) => throw new InvalidOperationException("Unexpected write.");
        public Task<DocumentSignatureReceipt> RemoveAsync(DocumentSignatureSnapshot expected, int id, bool transactions, CancellationToken token) => throw new InvalidOperationException("Unexpected write.");
    }

    private sealed class EmptyStamps : IDocumentStampCatalogReader
    {
        public Task<IReadOnlyList<DocumentStampDefinition>> ReadDefinitionsAsync(DocumentSignatureScope scope, CancellationToken token) => Task.FromResult<IReadOnlyList<DocumentStampDefinition>>([]);
        public Task<DocumentStampAppearanceSource?> ReadAppearanceAsync(DocumentSignatureScope scope, int id, CancellationToken token) => throw new InvalidOperationException("Unexpected decode.");
    }

    // Public port proxies deliberately fail if an empty catalog tries to decode or obtain artwork.
    public class UnexpectedPort : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? method, object?[]? arguments) => throw new InvalidOperationException("Unexpected native port.");
    }
}
