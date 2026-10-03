using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Owns source-shaped search/editor/picker window sequencing; all predicates and data reads remain behind Application ports.</summary>
/// <remarks>Composition supplies fresh controllers and exclusively owned preview state. Nested selection never
/// executes a Found mutation. Cancel/owner close drains each displayed child; zero results and Edit reopen the same
/// detached XML, without dropping confirmation requirements. Caller owns and awaits each modeless workflow Task.</remarks>
internal sealed class SourceSearchWorkflow(Func<FoundSearchViewModel> controllers, SearchEntryDrafts drafts,
    CatalogBrowser catalog, SearchResultsBrowser results, Func<PreviewViewModel?> previewFactory,
    Func<DocumentReadContext, int, CancellationToken, Task>? openDocument = null,
    Func<PreviewViewModel, DocumentContentSurface>? contentFactory = null, ILogger? logger = null,
    Func<Window, SearchEmployeeChooserRequest, CancellationToken, Task<IReadOnlyList<LookupEntry>?>>? chooseEmployees = null,
    Func<Window, string, CancellationToken, Task<IReadOnlyList<LookupEntry>?>>? choosePersons = null,
    Func<SearchDocumentPickerWindow, SearchDocumentPickerSurface, IAsyncDisposable>? registerPicker = null)
{
    /// <summary>Creates the main or nested source editor with every audited condition family and its owned callbacks.</summary>
    internal SourceSearchWindow CreateEditor(Window owner, int employeeId, string xml, bool reviewOnly = false, FoundSearchViewModel? controller = null, bool savedEdit = false)
    {
        controller ??= controllers(); controller.SetEditorOperator(employeeId);
        var editors = new SourceSearchEditorFactory(catalog, results, employeeId,
            (window, text, token) => ChooseAsync(window, employeeId, text, token), chooseEmployees, choosePersons);
        return new(controller, xml, editors.EditAsync, SourceSearchEditorFactory.SaveAsync, reviewOnly, savedEdit) { Owner = owner };
    }
    /// <summary>Generates the separate FindID entry through the pure XML port, leaving any previous general-search draft intact.</summary>
    internal Task<string> CreateIdDraftAsync() => drafts.ByIdAsync();
    /// <summary>Reuses the reviewed read-only document chooser for folder-rule relation anchors; never mutates Found.</summary>
    internal Task<DocumentDetails?> ChooseFolderRuleDocumentAsync(Window owner, int employeeId, string text, CancellationToken token) =>
        ChooseAsync(owner, employeeId, text, token);
    /// <summary>Runs DocBlock's read-only search, explicit zero/retry decisions and one revalidated choice.</summary>
    private async Task<DocumentDetails?> ChooseAsync(Window owner, int employeeId, string text, CancellationToken token) =>
        (await ChooseScopedAsync(owner, employeeId, text, token))?.Document;
    /// <summary>Captures the accepted source query with its card so B11 mutations independently recheck the same origin.</summary>
    internal Task<ScopedDocumentChoice?> ChooseScopedAsync(Window owner, int employeeId, string text, CancellationToken token)
        => ChooseScopedCoreAsync(owner, employeeId, text, token);
    private async Task<ScopedDocumentChoice?> ChooseScopedCoreAsync(Window owner, int employeeId, string text, CancellationToken token)
    {
        var views = new DocumentSelectionViews(async (employee, xml, cancellation) =>
        {
            var editor = CreateEditor(owner, employee, xml, reviewOnly: true);
            try { await OwnedWindowRequest.ObserveAsync(editor, editor.ShowAsync(), cancellation); return editor.ReadQuery is { } query ? new ReviewedDocumentSelection(editor.DraftXml, query, editor.SummaryText) : null; }
            finally { await editor.CloseOwnedAsync(); }
        }, async cancellation =>
        {
            var decision = new SearchDecisionWindow("Документы не найдены. Изменить запрос и повторить поиск?") { Owner = owner };
            try { var choice = decision.AskAsync(); await OwnedWindowRequest.ObserveAsync(decision, choice, cancellation); return await choice; }
            finally { await decision.CloseOwnedAsync(); }
        }, async (picker, summary, cancellation) =>
        {
            var surface = new SearchDocumentPickerSurface(catalog, results, previewFactory());
            var view = new SearchDocumentPickerWindow(picker, surface, summary, openDocument, contentFactory, logger) { Owner = owner };
            try
            {
                if (registerPicker is not null) view.AttachNotifications(registerPicker(view, surface));
                await OwnedWindowRequest.ObserveAsync(view, view.ShowAsync(), cancellation); return new DocumentSelectionDecision(view.Retry, view.SelectedDocument);
            }
            finally { await view.CloseOwnedAsync(); }
        });
        var model = new SourceDocumentSelectionViewModel(drafts, results, views, logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance);
        var selected = await model.ChooseAsync(employeeId, text, token);
        return selected is not null && model.SelectedContext is { } context ? new(context, selected) : null;
    }
}

/// <summary>One freshly accepted query card and its exact origin; display labels never confer mutation authority.</summary>
internal sealed record ScopedDocumentChoice(DocumentReadContext Context, DocumentDetails Document);
