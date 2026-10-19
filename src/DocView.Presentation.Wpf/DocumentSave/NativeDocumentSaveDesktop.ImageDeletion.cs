using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

internal sealed partial class NativeDocumentSaveDesktop
{
    /// <summary>Восстанавливает точное историческое удаление изображения после перезапуска; представление предлагает восстановление, а не новое удаление.</summary>
    internal async Task<Window> CreateImageDeletionRecoveryWindowAsync(Window owner, Guid operationId, CancellationToken token)
    {
        owner.Dispatcher.VerifyAccess(); ObjectDisposedException.ThrowIf(disposed || queueStopped, this); await ReadActorAsync(token);
        var request = await nativeImageDeletion!.ReadRetainedRequestAsync(operationId, token) ?? throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
        var previous = await imageDeletion!.RecoverAsync(request.Original.Origin, operationId, request.Original.Properties.DocumentId, request.ImageId, token);
        DocumentImageDeletionWindow? view = null;
        var model = new DocumentImageDeletionViewModel(imageDeletion, request, new NativeDeletionInteraction(() => view ?? owner),
            logging.CreateLogger<DocumentImageDeletionViewModel>(), previous);
        try { view = new(model, logging, false) { Owner = owner }; deletionWindows.Add(view); view.Closed += (_, _) => deletionWindows.Remove(view); return view; }
        catch { await model.DisposeAsync(); throw; }
    }
    /// <summary>Создаёт реальное собственное представление удаления по полным свежим сведениям; создание и показ не удаляют.</summary>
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
            // Открытый редактор сохраняется. Фактический общий реестр редактирования отказывает в резервировании записи;
            // это представление никогда не отбрасывает черновик и не закрывает окно другого владельца неявно.
        }
    }
}
