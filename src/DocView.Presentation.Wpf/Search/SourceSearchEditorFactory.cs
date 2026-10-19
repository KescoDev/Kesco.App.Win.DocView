using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Сопоставляет проверенные восемнадцать семейств прежних редакторов собственным представлениям C# WPF в исходной компоновке.</summary>
/// <remarks>Only composition lives here. Each View owns its detached draft/async lifetime and returns a patch to
/// SourceSearchWindow's exact XML edit session. Database access uses Application services; external web selectors
/// are optional adapters deferred by the user, never replaced by an unrelated generic picker or production URL.</remarks>
internal sealed class SourceSearchEditorFactory(
    CatalogBrowser catalog, SearchResultsBrowser results, int employeeId,
    Func<Window, string, CancellationToken, Task<DocumentDetails?>> chooseDocument,
    Func<Window, SearchEmployeeChooserRequest, CancellationToken, Task<IReadOnlyList<LookupEntry>?>>? chooseEmployees = null,
    Func<Window, string, CancellationToken, Task<IReadOnlyList<LookupEntry>?>>? choosePersons = null,
    Func<int, CancellationToken, Task>? openPerson = null, TimeProvider? clock = null)
{
    /// <summary>Открывает точное проверенное исходное семейство; null означает отмену и не меняет XML родителя.</summary>
    internal Task<IReadOnlyDictionary<string, string>?> EditAsync(Window owner, SearchCriterionEditSession session)
    {
        var option = session.Option;
        if (option.Fixed) return Task.FromResult<IReadOnlyDictionary<string, string>?>(null);
        string value = option.Attributes.GetValueOrDefault("value") ?? "";
        return SearchSourceCatalog.Find(option.Name)?.LegacyEditor switch
        {
            "NumericIntervalSearchForm" or "DateIntervalSearchForm" => new SearchIntervalWindow(option, (clock ?? TimeProvider.System).GetLocalNow().Date) { Owner = owner }.EditAsync(),
            "TextSearchForm" or "Text0SearchForm" => new SearchTextWindow(option) { Owner = owner }.EditAsync(),
            "КодДокументаSearchForm" => new SearchDocumentIdsWindow(value) { Owner = owner }.EditAsync(),
            "НомерSearchForm" => new SearchNumberWindow(option) { Owner = owner }.EditAsync(),
            "TextListSearchForm" => new SearchDescriptionWindow(option) { Owner = owner }.EditAsync(),
            "ТипФайлаИзображенияSearchForm" or "SpreadOutHowSearchForm" => new SearchChoiceWindow(option) { Owner = owner }.EditAsync(),
            "ТипДокументаSearchForm" => PickTypesAsync(owner, value),
            "БухгалтерииSearchForm" => new SearchSingleCatalogWindow(new(catalog, LookupKind.Accounting, value, multiple: false)) { Owner = owner }.EditAsync(),
            "ТипыФиноперацийSearchForm" => new SearchSingleCatalogWindow(new(catalog, LookupKind.FinancialType, value, multiple: false)) { Owner = owner }.EditAsync(),
            "ТипПечатнойФормыSearchForm" => new SearchPrintedFormsWindow(option, catalog) { Owner = owner }.EditAsync(),
            "ХранилищеSearchForm" => new SearchStorageWindow(option, catalog) { Owner = owner }.EditAsync(),
            "EmployeeListSearchForm" or "TwoEmployeesListsSearchForm" => new SearchEmployeesWindow(option, catalog,
                chooseEmployees ?? ((_, _, _) => Task.FromException<IReadOnlyList<LookupEntry>?>(new NotSupportedException("External employee selector deferred."))))
            { Owner = owner }.EditAsync(),
            "PersonListNewSearchForm" => new SearchPersonsWindow(option, catalog,
                choosePersons ?? ((_, _, _) => Task.FromException<IReadOnlyList<LookupEntry>?>(new NotSupportedException("External person selector deferred."))),
                openPerson ?? ((_, _) => Task.FromException(new NotSupportedException("External person card deferred."))))
            { Owner = owner }.EditAsync(),
            "LinkedDokumentSearchForm" => new SearchLinkedDocumentWindow(option, results, employeeId, chooseDocument) { Owner = owner }.EditAsync(),
            null => Task.FromResult<IReadOnlyDictionary<string, string>?>(null),
            _ => throw new InvalidOperationException("An audited source editor has no View mapping.")
        };
    }
    /// <summary>Переводит исходное кодирование значения выбора списка типов в один отделённый атрибут XML.</summary>
    private async Task<IReadOnlyDictionary<string, string>?> PickTypesAsync(Window owner, string value)
    {
        var chosen = await new TypeSelectionWindow(new(catalog, LookupKind.DocumentType, value, LookupValueFormat.Types)) { Owner = owner }.PickAsync();
        return chosen is null ? null : new Dictionary<string, string> { ["value"] = chosen };
    }
    /// <summary>Исходный SaveAs разделяет очередь контроллера-владельца и состояние подтверждения и изоляции неопределённого результата.</summary>
    internal static Task<bool> SaveAsync(Window owner, FoundSearchViewModel controller)
        => new SearchSaveAsWindow(controller) { Owner = owner }.SaveAsAsync();
}
