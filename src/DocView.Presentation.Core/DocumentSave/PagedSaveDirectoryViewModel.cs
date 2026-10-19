using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Наблюдения справочников сохранения используют существующие ограниченные порты поиска; не разрешают сохранение.</summary>
public sealed class PagedSaveDirectoryViewModel(CatalogBrowser browser)
{
    /// <summary>Создаёт исходный выбор типа без чтения и выбора строки справочника по умолчанию.</summary>
    public DocumentTypePickerViewModel CreateTypePicker() => new(browser);
    /// <summary>Сохраняет каждый выбранный идентификатор независимо от текущей видимой страницы справочника.</summary>
    public LookupViewModel CreatePersonPicker(ImmutableArray<int> selected) =>
        new(browser, LookupKind.Person, string.Join(',', selected), LookupValueFormat.Ids, multiple: true);
    /// <summary>Создаёт существующее дерево мест хранения с отложенной загрузкой, включая восстановление исходного пути выбранного идентификатора.</summary>
    public StoragePickerViewModel CreateStoragePicker() => new(browser);

    /// <summary>Разрешает только выбранный тип и одну видимую страницу имён лиц; при отсутствии имени сохраняет идентификатор.</summary>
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

    /// <summary>Сохранённый идентификатор явно остаётся неразрешённым, без вымышленной подписи каталога и полномочий.</summary>
    public static LookupEntry Unresolved(int id) => new(id, $"Код {id} (название не загружено)");
}

/// <summary>Только выбранные строки отображения, отдельные от страницы доступных результатов справочника.</summary>
public sealed record SaveDirectoryDisplay(IReadOnlyList<LookupEntry> Types, IReadOnlyList<LookupEntry> Persons);
