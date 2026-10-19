using System.Globalization;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Независимое условие места хранения, сохраняющее импортированное значение и дочерние узлы до явной правки.</summary>
/// <remarks>Source Хранилище constructor makes subnode selection available for both positive and negative criteria.
/// Lookup failure cannot replace the original ID with zero. SelectArchiveDialog returns authoritative HasChildren.</remarks>
public sealed class SearchStorageDraft
{
    private readonly string original;
    private readonly bool originalSubnodes;
    private StorageDirectoryEntry? chosen;
    /// <summary>Положительное значение Int32 для необязательного разрешения имени или пути; недопустимый исходный ввод остаётся в черновике.</summary>
    public int? Id => chosen?.Id ?? (int.TryParse(original, NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) && id > 0 ? id : null);
    /// <summary>Видимое запасное обозначение сохраняет недоступный идентификатор вместо показа вымышленной подписи справочника.</summary>
    public string Caption => chosen?.Caption ?? (original.Length == 0 || original == "0" ? "Не выбрано" : $"Код {original}");
    /// <summary>Включать вложенные места хранения; выбор родителя или листа задаёт значение по данным справочника, а не созданным дочерним элементам интерфейса.</summary>
    public bool Subnodes { get; set; }
    /// <summary>Копирует исходный ввод без его переписывания при открытии.</summary>
    public SearchStorageDraft(SearchEditorOption option)
    {
        if (option.Name is not ("Image.Хранилище" or "Image.НеВХранилище")) throw new ArgumentException("Expected a storage condition.");
        original = option.Attributes.GetValueOrDefault("value") ?? "";
        originalSubnodes = Subnodes = string.Equals(option.Attributes.GetValueOrDefault("subnodes"), "true", StringComparison.OrdinalIgnoreCase);
    }
    /// <summary>Принимает явный результат выбора; не даёт полномочий на операции с документами этого места хранения.</summary>
    public void Choose(StorageDirectoryEntry entry)
    {
        if (entry.Id <= 0 || string.IsNullOrEmpty(entry.Caption)) throw new ArgumentException("Invalid storage choice.");
        chosen = entry; Subnodes = entry.HasChildren;
    }
    /// <summary>Возвращает точное нетронутое значение либо явно выбранный идентификатор с изменённым флагом потомков.</summary>
    public IReadOnlyDictionary<string, string> Attributes()
    {
        var result = new Dictionary<string, string> { ["value"] = chosen is null ? original : chosen.Id.ToString(CultureInfo.InvariantCulture) };
        if (Subnodes != originalSubnodes) result["subnodes"] = Subnodes ? "true" : "false";
        return result;
    }
}
