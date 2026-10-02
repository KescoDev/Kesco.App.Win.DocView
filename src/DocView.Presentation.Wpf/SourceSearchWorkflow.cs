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
internal sealed class SourceSearchWorkflow(Func<FoundSearchController> controllers, SearchEntryDrafts drafts,
    CatalogBrowser catalog, SearchResultsBrowser results, Func<PreviewViewModel?> previewFactory,
    Func<DocumentReadContext,int,CancellationToken,Task>? openDocument=null,
    Func<PreviewViewModel,DocumentContentSurface>? contentFactory=null,ILogger? logger=null,
    Func<Window,SearchEmployeeChooserRequest,CancellationToken,Task<IReadOnlyList<LookupEntry>?>>? chooseEmployees=null,
    Func<Window,string,CancellationToken,Task<IReadOnlyList<LookupEntry>?>>? choosePersons=null,
    Func<SearchDocumentPickerWindow,SearchDocumentPickerSurface,IAsyncDisposable>? registerPicker=null)
{
    /// <summary>Creates the main or nested source editor with every audited condition family and its owned callbacks.</summary>
    internal SourceSearchWindow CreateEditor(Window owner, int employeeId, string xml, bool reviewOnly = false, FoundSearchController? controller = null, bool savedEdit = false)
    {
        controller ??= controllers(); controller.SetEditorOperator(employeeId);
        var editors = new SourceSearchEditorFactory(catalog, results, employeeId,
            (window, text, token) => ChooseAsync(window, employeeId, text, token),chooseEmployees,choosePersons);
        return new(controller, xml, editors.EditAsync, SourceSearchEditorFactory.SaveAsync, reviewOnly, savedEdit) { Owner = owner };
    }
    /// <summary>Generates the separate FindID entry through the pure XML port, leaving any previous general-search draft intact.</summary>
    internal Task<string> CreateIdDraftAsync() => drafts.ByIdAsync();
    /// <summary>Reuses the reviewed read-only document chooser for folder-rule relation anchors; never mutates Found.</summary>
    internal Task<DocumentDetails?> ChooseFolderRuleDocumentAsync(Window owner, int employeeId, string text, CancellationToken token) =>
        ChooseAsync(owner, employeeId, text, token);
    /// <summary>Runs DocBlock's read-only search, explicit zero/retry decisions and one revalidated choice.</summary>
    private async Task<DocumentDetails?> ChooseAsync(Window owner, int employeeId, string text, CancellationToken token)
    {
        string xml = await drafts.FromTextAsync(text, token);
        while (!token.IsCancellationRequested)
        {
            var editor = CreateEditor(owner, employeeId, xml, reviewOnly: true);
            await editor.ShowAsync(); token.ThrowIfCancellationRequested(); xml = editor.DraftXml;
            if (editor.ReadQuery is not { } query) return null;
            var picker = new SearchDocumentPickerController(results, employeeId, query);
            try
            {
                await picker.LoadPageAsync(token: token); token.ThrowIfCancellationRequested();
                if (picker.Loaded && picker.Documents.Count == 0)
                {
                    if (await new SearchDecisionWindow("Документы не найдены. Изменить запрос и повторить поиск?") { Owner = owner }.AskAsync()) continue;
                    return null;
                }
                var surface = new SearchDocumentPickerSurface(catalog, results, previewFactory());
                var view = new SearchDocumentPickerWindow(picker, surface, editor.SummaryText,openDocument,contentFactory,logger) { Owner = owner };
                try
                {
                    if(registerPicker is not null)view.AttachNotifications(registerPicker(view,surface));
                    await view.ShowAsync(); token.ThrowIfCancellationRequested(); if (view.Retry) continue; return view.SelectedDocument;
                }
                finally { await view.CloseOwnedAsync(); }
            }
            finally { await picker.DisposeAsync(); }
        }
        token.ThrowIfCancellationRequested(); return null;
    }
}
