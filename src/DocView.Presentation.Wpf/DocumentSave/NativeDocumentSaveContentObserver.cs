using System.Windows.Threading;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Retires confirmed native pixels on every live view before scheduling the existing owned refresh queue.</summary>
/// <remarks>This hook performs only RAM invalidation and notification publication. Metadata reads belong to
/// the normal root/child reconciliation queue; editor checkpoint authority belongs to the separate completion hook.</remarks>
internal sealed class NativeDocumentSaveContentObserver(DocumentSessionRegistry sessions, Dispatcher dispatcher,
    Func<IReadOnlyList<PreviewViewModel>> views, Action<int> publish) : IDocumentSaveContentObserver
{
    public async Task InvalidateAsync(DocumentSaveContentChange change, CancellationToken token)
    {
        if (change.Backend != DocumentSaveBackend.NativeArchive) return;
        change.Identities.Validate();
        var previous = change.ReplacedPrintedImageIds.IsDefault ? [] : change.ReplacedPrintedImageIds;
        int[] images = previous.Append(change.Identities.ImageId).Distinct().ToArray();
        // Registry owns native document sessions in this composition; every captured origin is retired independently.
        await sessions.InvalidateDocumentAsync(change.Identities.DocumentId, images, token).ConfigureAwait(false);
        if (dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished) throw new OperationCanceledException(token);
        await dispatcher.InvokeAsync(() =>
        {
            token.ThrowIfCancellationRequested();
            foreach (var view in views()) view.ClearSavedContent(change.Identities.DocumentId, images,
                sharedCatalogAlreadyInvalidated: true);
            publish(change.Identities.DocumentId);
        }, DispatcherPriority.Normal, token).Task.ConfigureAwait(false);
    }
}
