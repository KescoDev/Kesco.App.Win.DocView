using System.Collections.Immutable;
using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Адаптеры собственных окон WPF для зафиксированных предупреждений свойств, выбора справочников, Similar и подтверждения истории.</summary>
/// <remarks>All input remains immutable portable values. Application services own authorization/validation and
/// persistence. This adapter dispatches asynchronously even when history runs off the UI context, dismisses owned
/// prompts on caller cancellation, and waits actual closure. Production external person pages remain deferred;
/// the explicit local directory chooser is the development capability, not claimed as the external-page baseline.</remarks>
internal sealed class DocumentPropertyInteractions(Func<Window> owner, CatalogBrowser catalog, DocumentRightsService rights,
    Func<DocumentReadContext, int, CancellationToken, Task> openDocument, ILoggerFactory logging) :
    IDocumentPropertyInteraction, IDocumentSimilarityInteraction, IDocumentPropertySelectionInteraction, IDocumentHistoryConfirmation
{
    /// <inheritdoc />
    public Task<DocumentPropertyChoice> ConfirmAsync(DocumentPropertyReview review, DocumentPropertyIssue issue, CancellationToken token) =>
        OnUi(async () =>
        {
            token.ThrowIfCancellationRequested(); var window = new DocumentPropertyDecisionWindow(issue) { Owner = owner() };
            var shown = window.AskAsync(); await OwnedWindowRequest.ObserveAsync(window, shown, token); return await shown;
        });
    /// <inheritdoc />
    public Task<SimilarDocumentDecision> ChooseAsync(SimilarDocumentsViewModel viewModel, CancellationToken token) => OnUi(async () =>
    {
        bool Current(int id) => !token.IsCancellationRequested && viewModel.Loaded &&
            !viewModel.LoadCommand.IsRunning && viewModel.Page?.Items.Any(row => row.DocumentId == id) == true;
        var actions = new CandidateMenuActions60(Current,
            id => Current(id) ? OpenDocumentAsync(new DocumentNodeContext(id), id, token) : Task.CompletedTask,
            id => Current(id) ? ShowRightsAsync(new DocumentNodeContext(id), id, token) : Task.CompletedTask);
        token.ThrowIfCancellationRequested(); var window = new SimilarDocumentsWindow(viewModel, actions) { Owner = owner() };
        var shown = window.PickAsync(); await OwnedWindowRequest.ObserveAsync(window, shown, token); return await shown;
    });
    /// <inheritdoc />
    public Task<LookupEntry?> ChooseTypeAsync(int typeId, CancellationToken token) => OnUi(async () =>
    {
        token.ThrowIfCancellationRequested(); var window = new DocumentTypePickerWindow(new(catalog), showSearchOptions: false) { Owner = owner() };
        var shown = window.PickAsync(); await OwnedWindowRequest.ObserveAsync(window, shown, token); return (await shown)?.Entry;
    });
    /// <inheritdoc />
    public Task<ImmutableArray<int>?> ChoosePersonsAsync(ImmutableArray<int> currentIds, CancellationToken token) => OnUi<ImmutableArray<int>?>(async () =>
    {
        token.ThrowIfCancellationRequested(); var selection = new LookupViewModel(catalog, LookupKind.Person, string.Join(',', currentIds), LookupValueFormat.Ids, true);
        var window = new LookupWindow(selection) { Owner = owner() }; var shown = window.PickAsync();
        await OwnedWindowRequest.ObserveAsync(window, shown, token);
        return await shown is null ? null : selection.Selected.Where(x => x.Id is > 0).Select(x => x.Id!.Value).Distinct().ToImmutableArray();
    });
    /// <inheritdoc />
    public async Task ShowRightsAsync(DocumentReadContext context, int documentId, CancellationToken token) => await OnUi(async () =>
    {
        token.ThrowIfCancellationRequested(); var window = new DocumentRightsWindow(new(rights, context, documentId, logging.CreateLogger<DocumentRightsViewModel>())) { Owner = owner() };
        var shown = window.ShowOwnedAsync(); await OwnedWindowRequest.ObserveAsync(window, shown, token); return true;
    });
    /// <inheritdoc />
    public Task OpenDocumentAsync(DocumentReadContext context, int documentId, CancellationToken token) => openDocument(context, documentId, token);
    /// <inheritdoc />
    public Task<bool> ShowAuditAsync(DocumentPropertyAuditCard card, CancellationToken token) => OnUi(async () =>
    {
        token.ThrowIfCancellationRequested(); var window = new DocumentPropertyAuditWindow(card) { Owner = owner() };
        var shown = window.ShowOwnedAsync(); await OwnedWindowRequest.ObserveAsync(window, shown, token); return true;
    });
    /// <inheritdoc />
    public async Task<DocumentPropertyLabels> ReadLabelsAsync(DocumentPropertySnapshot original, int typeId, CancellationToken token)
    {
        var type = catalog.TypeNamesAsync([typeId], token);
        var employees = catalog.SearchEmployeeNamesAsync(new[] { original.SavedBy, original.ModifiedBy }.Where(x => x > 0).Distinct().ToArray(), token);
        await Task.WhenAll(type, employees);
        var names = await employees;
        return new((await type).SingleOrDefault()?.Caption ?? $"#{typeId}",
            names.FirstOrDefault(x => x.Id == original.SavedBy)?.Caption ?? $"#{original.SavedBy}",
            names.FirstOrDefault(x => x.Id == original.ModifiedBy)?.Caption ?? $"#{original.ModifiedBy}");
    }
    /// <inheritdoc />
    public async Task<ImmutableArray<DocumentPropertyIssue>?> ConfirmAsync(DocumentPropertyReview review, CancellationToken token)
    {
        var approved = ImmutableArray.CreateBuilder<DocumentPropertyIssue>();
        foreach (var issue in review.Validation.Confirmations)
        {
            var choice = await ConfirmAsync(review, issue, token).ConfigureAwait(false);
            if (choice != DocumentPropertyChoice.Accept) return null;
            approved.Add(issue);
        }
        return approved.ToImmutable();
    }
    private async Task<T> OnUi<T>(Func<Task<T>> action)
    {
        var dispatcher = owner().Dispatcher;
        if (dispatcher.CheckAccess()) return await action();
        return await (await dispatcher.InvokeAsync(action)).ConfigureAwait(false);
    }
}
