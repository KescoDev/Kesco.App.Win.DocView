using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Save directory observations use existing bounded lookup ports; they never authorize a save.</summary>
public sealed class PagedSaveDirectoryViewModel(CatalogBrowser browser)
{
    /// <summary>Creates the original type chooser, without reading or choosing a default directory row.</summary>
    public DocumentTypePickerViewModel CreateTypePicker() => new(browser);
    /// <summary>Preserves every selected identity independently of the currently visible directory page.</summary>
    public LookupViewModel CreatePersonPicker(ImmutableArray<int> selected) =>
        new(browser, LookupKind.Person, string.Join(',', selected), LookupValueFormat.Ids, multiple: true);
    /// <summary>Creates a bounded recent-person interaction; only explicit accepted choices write recent history.</summary>
    public SearchPersonEditorViewModel CreatePersonEditor() =>
        new(new SearchEditorOption(0, "ЛицаКонтрагенты", new Dictionary<string, string>(), false), browser);
    /// <summary>Creates the existing lazy storage tree, including original selected-ID route restoration.</summary>
    public StoragePickerViewModel CreateStoragePicker() => new(browser);

    /// <summary>Resolves only the selected type and one visible page of person names. Missing names retain IDs.</summary>
    /// <remarks>Never walks directory pages. Additional selected identities remain explicit and removable;
    /// absence from this observation neither drops them nor proves that they have been deleted.</remarks>
    public async Task<SaveDirectoryDisplay> ResolveSelectedAsync(int typeId, ImmutableArray<int> persons, CancellationToken token)
    {
        var type = typeId > 0 ? await browser.TypeNamesAsync([typeId], token) : [];
        var visible = persons.Distinct().Take(100).ToArray();
        var names = visible.Length == 0 ? [] : await browser.SearchPersonNamesAsync(visible, token);
        token.ThrowIfCancellationRequested();
        return new(typeId > 0 ? [type.SingleOrDefault() ?? Unresolved(typeId)] : [],
            [.. persons.Distinct().Select(id => names.FirstOrDefault(row => row.Id == id) ?? Unresolved(id))]);
    }

    /// <summary>A preserved identity is visibly unresolved, never a fabricated catalog caption or authority.</summary>
    public static LookupEntry Unresolved(int id) => new(id, $"Код {id} (название не загружено)");
}

/// <summary>Only selected display rows, distinct from a page of selectable directory results.</summary>
public sealed record SaveDirectoryDisplay(IReadOnlyList<LookupEntry> Types, IReadOnlyList<LookupEntry> Persons);
