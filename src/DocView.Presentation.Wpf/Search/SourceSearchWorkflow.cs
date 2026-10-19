using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Владеет порядком исходных окон поиска, редактора и выбора; все условия и чтения данных остаются за интерфейсами Application.</summary>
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
    /// <summary>Создаёт основной или вложенный исходный редактор со всеми проверенными семействами условий и собственными обработчиками.</summary>
    internal SourceSearchWindow CreateEditor(Window owner, int employeeId, string xml, bool reviewOnly = false, FoundSearchViewModel? controller = null, bool savedEdit = false)
    {
        controller ??= controllers(); controller.SetEditorOperator(employeeId);
        var editors = new SourceSearchEditorFactory(catalog, results, employeeId,
            (window, text, token) => ChooseAsync(window, employeeId, text, token), chooseEmployees, choosePersons);
        return new(controller, xml, editors.EditAsync, SourceSearchEditorFactory.SaveAsync, reviewOnly, savedEdit) { Owner = owner };
    }
    /// <summary>Создаёт отдельный вход FindID через чистый интерфейс XML, сохраняя прежний черновик общего поиска.</summary>
    internal Task<string> CreateIdDraftAsync() => drafts.ByIdAsync();
    /// <summary>Повторно использует проверенный выбор документа только для чтения для опор связей правил папки; Found не меняет.</summary>
    internal Task<DocumentDetails?> ChooseFolderRuleDocumentAsync(Window owner, int employeeId, string text, CancellationToken token) =>
        ChooseAsync(owner, employeeId, text, token);
    /// <summary>Выполняет поиск DocBlock только чтением, явные решения нулевого результата и повтора и один перепроверенный выбор.</summary>
    private async Task<DocumentDetails?> ChooseAsync(Window owner, int employeeId, string text, CancellationToken token) =>
        (await ChooseScopedAsync(owner, employeeId, text, token))?.Document;
    /// <summary>Фиксирует принятый исходный запрос вместе с карточкой, чтобы изменения свойств независимо перепроверяли тот же источник.</summary>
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

/// <summary>Одна заново принятая карточка запроса и точный источник; отображаемые названия не дают полномочий изменения.</summary>
internal sealed record ScopedDocumentChoice(DocumentReadContext Context, DocumentDetails Document);
