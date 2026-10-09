using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

internal sealed partial class NativeDocumentSaveDesktop
{
    /// <summary>Creates a real owned deletion view from full fresh facts; constructing/showing never deletes.</summary>
    internal async Task<Window> CreateImageDeletionWindowAsync(Window owner, DocumentReadContext origin,
        DocumentImageMetadata capturedImage, CancellationToken token)
    {
        owner.Dispatcher.VerifyAccess(); ObjectDisposedException.ThrowIf(disposed || queueStopped, this);
        await ReadActorAsync(token);
        var facts = await imageDeletion!.ReadAsync(origin, capturedImage.DocumentId, token);
        if (facts is null) throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        if (facts.Images.SingleOrDefault(image => image.ImageId == capturedImage.ImageId) != capturedImage)
            throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
        DocumentImageDeletionWindow? window = null;
        var model = new DocumentImageDeletionViewModel(imageDeletion, new(Guid.NewGuid(), facts, capturedImage.ImageId),
            new NativeDeletionInteraction(() => window ?? owner), logging.CreateLogger<DocumentImageDeletionViewModel>());
        try
        {
            window = new(model, logging, false) { Owner = owner }; deletionWindows.Add(window);
            window.Closed += (_, _) => deletionWindows.Remove(window); return window;
        }
        catch { await model.DisposeAsync(); throw; }
    }
    private sealed class NativeDeletionInteraction(Func<Window> parent) : IDocumentImageDeletionInteraction
    {
        public async Task<bool> ConfirmAsync(DocumentImageDeletionRequest request, CancellationToken token)
        {
            var prompt = new DocumentImageWorkflowConfirmationWindow(request.Original, request.ImageId, true) { Owner = parent() };
            try { await OwnedWindowRequest.ObserveAsync(prompt, prompt.ReviewAsync(), token); return prompt.Accepted; }
            finally { await prompt.CloseOwnedAsync(); }
            // An open editor is preserved. The actual shared editing registry refuses its write reservation;
            // this view never discards a draft or closes another owner's window implicitly.
        }
    }
}
