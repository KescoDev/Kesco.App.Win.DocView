using System.Collections.Immutable;
using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

internal sealed partial class NativeDocumentSaveDesktop
{
    /// <summary>Восстанавливает изменение по точному записанному идентификатору операции без чтения текущего выбора и повторения последствий.</summary>
    internal async Task<Window> CreateArchiveMutationRecoveryWindowAsync(Window owner, Guid operationId, CancellationToken token)
    {
        owner.Dispatcher.VerifyAccess(); ObjectDisposedException.ThrowIf(disposed || queueStopped, this); await ReadActorAsync(token);
        var request = await archiveMutations!.ReadRetainedRequestAsync(operationId, token) ?? throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
        var result = await archiveMutations.RecoverAsync(operationId, token) ?? throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
        var kind = request.Kind == NativeArchiveMutationKind.Merge ? DocumentArchiveReviewKind.Merge : request.Kind == NativeArchiveMutationKind.DocumentDelete ?
            DocumentArchiveReviewKind.DocumentDelete : DocumentArchiveReviewKind.ElectronicFormDelete;
        DocumentArchiveReviewWindow? view = null;
        var model = new DocumentArchiveReviewViewModel(kind, request.First, request.Second, null, new NativeMutationInteraction(() => view ?? owner), logging, archiveMutations);
        try
        {
            model.RestoreNativeOperation(request, result); view = new(model, logging) { Owner = owner }; mutationWindows.Add(view);
            view.Closed += (_, _) => mutationWindows.Remove(view); return view;
        }
        catch { await model.DisposeAsync(); throw; }
    }
    /// <summary>Создаёт собственную реальную проверку объединения и удаления по идентификаторам вызывающей стороны и свежим полным сведениям.</summary>
    internal async Task<Window> CreateArchiveMutationWindowAsync(Window owner, DocumentArchiveReviewKind kind,
        DocumentReadContext origin, int firstDocumentId, int? secondDocumentId, CancellationToken token)
    {
        owner.Dispatcher.VerifyAccess(); ObjectDisposedException.ThrowIf(disposed || queueStopped, this);
        if ((kind == DocumentArchiveReviewKind.Merge) != (secondDocumentId is not null)) throw new ArgumentException("Unexpected merge identity.");
        await ReadActorAsync(token);
        var first = await archiveMutations!.ReadAsync(origin, firstDocumentId, token) ?? throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        var second = secondDocumentId is { } id ? await archiveMutations.ReadAsync(origin, id, token)
            ?? throw new DocumentSaveOperationException(DocumentSaveIssue.Denied) : null;
        DocumentArchiveReviewWindow? view = null;
        var model = new DocumentArchiveReviewViewModel(kind, first, second, null, new NativeMutationInteraction(() => view ?? owner), logging, archiveMutations);
        try { view = new(model, logging) { Owner = owner }; mutationWindows.Add(view); view.Closed += (_, _) => mutationWindows.Remove(view); return view; }
        catch { await model.DisposeAsync(); throw; }
    }
    private sealed class NativeMutationInteraction(Func<Window> owner) : IDocumentArchiveReviewInteraction
    {
        public Task<bool> ConfirmAsync(ImmutableArray<DocumentMergeWarning> warnings, CancellationToken token) => AskAsync("Объединение документов",
            string.Join("\n", warnings.Select(warning => warning == DocumentMergeWarning.BothElectronicForms ? "В обоих документах есть электронная форма." :
                "Электронная форма удаляемого документа имеет другой тип.")) + "\nПодтвердить этот выбор?", token);
        public Task<bool> ConfirmDeletionAsync(DocumentArchiveReviewKind kind, DocumentMergeFacts target, CancellationToken token) => AskAsync(
            kind == DocumentArchiveReviewKind.DocumentDelete ? "Удаление документа" : "Удаление электронной формы",
            $"Документ {target.Properties.DocumentId}.\n" + (kind == DocumentArchiveReviewKind.DocumentDelete ?
                "Будет удалён весь документ, включая его содержимое и серверные зависимости. Продолжить?" : "Удалить электронную форму этого документа?"), token);
        private async Task<bool> AskAsync(string title, string text, CancellationToken token)
        {
            var prompt = new DocumentSaveStandDesktop.ArchiveConfirmationWindow(title, text) { Owner = owner() };
            try { await OwnedWindowRequest.ObserveAsync(prompt, prompt.ShowAsync(), token); return prompt.Accepted; }
            finally { await prompt.CloseOwnedAsync(); }
        }
    }
}
