using System.Windows;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Собственные окна выбора источника, роли и удаления общей связи; изменения связей выполняют только переносимые команды.</summary>
internal sealed class DocumentLinkInteractions(Func<Window> owner, SourceSearchWorkflow search, Func<int?> actor)
    : IDocumentLinkInteraction, IDocumentLinkCreationInteraction
{
    /// <inheritdoc />
    public async Task<DocumentLinkScope?> ChooseTargetAsync(DocumentLinkScope root, CancellationToken token)
    {
        if (actor() is not { } employee) return null;
        var choice = await search.ChooseScopedAsync(owner(), employee, "", token);
        return choice is null ? null : new(choice.Context, choice.Document.DocumentId);
    }
    /// <inheritdoc />
    public async Task<CatalogLinkDirection?> ChooseDirectionAsync(DocumentPropertySnapshot root, DocumentPropertySnapshot target, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); var window = new DocumentLinkRoleWindow(root, target) { Owner = owner() };
        try { var shown = window.PickAsync(); await OwnedWindowRequest.ObserveAsync(window, shown, token); return await shown; }
        finally { await window.CloseOwnedAsync(); }
    }
    /// <inheritdoc />
    public Task<bool> ConfirmCreateAsync(DocumentLinkReview review, CancellationToken token) => AskAsync(
        $"Создать связь: основание {review.Proposal.ParentId} → вытекающий документ {review.Proposal.ChildId}?", token);
    /// <inheritdoc />
    public Task<bool> ConfirmDeleteAsync(DocumentLinkSnapshot snapshot, CancellationToken token) => AskAsync(
        $"Удалить связь между документами {snapshot.Relation.ParentId} и {snapshot.Relation.ChildId}?", token);
    private async Task<bool> AskAsync(string prompt, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); var window = new SearchDecisionWindow(prompt) { Owner = owner(), Title = "Связи документа" };
        try { var shown = window.AskAsync(); await OwnedWindowRequest.ObserveAsync(window, shown, token); return await shown; }
        finally { await window.CloseOwnedAsync(); }
    }
}
