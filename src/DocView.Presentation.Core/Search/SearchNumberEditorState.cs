using DocView.Application;

namespace DocView.Presentation.Core;

/// <summary>Detached source number field and No number checkbox with the approved explicit-position contract.</summary>
/// <remarks>Existing legacy mode/value pairs are retained when the checkbox is unchanged. A changed checkbox
/// uses DIV-030 position to express missing/nonmissing unambiguously without erasing the original number.
/// Source visual composition has no extra mode selector; the descriptive label reflects the stored position.</remarks>
public sealed class SearchNumberEditorState
{
    private readonly bool initialMissing;
    private readonly string? position;
    /// <summary>Original literal number; never trimmed or converted for SQL in presentation.</summary>
    public string Value { get; set; }
    /// <summary>Source checkbox, independent of retained disabled text.</summary>
    public bool Missing { get; set; }
    /// <summary>Explains the active explicit/default rule in the source form's explanatory-label area.</summary>
    public string Description => Missing && initialMissing && position is null && Value.Length > 0 ?
        "В сохранённом условии указан номер: поиск выполняется по его началу или концу. Чтобы искать без номера, создайте новое условие." :
        Missing ? "Поиск документов без номера. Введённый текст сохраняется в условии." : position switch
    {
        "contains" or "missing" => "Поиск указанного фрагмента в любой части номера. Специальные символы ищутся буквально.",
        "prefix" => "Поиск с начала номера. Специальные символы ищутся буквально.",
        null or "" or "edges" => "Поиск по началу или концу номера, как в исходном условии. Специальные символы ищутся буквально.",
        _ => "Сохранённый режим номера не распознан. Перед выполнением поиска потребуется проверка условия."
    };
    /// <summary>Reads the source checkbox contract without repairing or serializing imported XML.</summary>
    public SearchNumberEditorState(SearchEditorOption option)
    {
        if (option.Name != "Номер") throw new ArgumentException("Expected the document number condition.");
        Value = option.Attributes.GetValueOrDefault("value") ?? ""; position = option.Attributes.GetValueOrDefault("position");
        Missing = position == "missing" || position is null && string.Equals(option.Attributes.GetValueOrDefault("mode"), "no", StringComparison.OrdinalIgnoreCase);
        initialMissing = Missing;
    }
    /// <summary>Changes only the literal value and any explicitly changed missing state; unrelated legacy attributes survive.</summary>
    public IReadOnlyDictionary<string, string> Attributes()
    {
        var result = new Dictionary<string, string> { ["value"] = Value };
        if (Missing != initialMissing) result["position"] = Missing ? "missing" : position is null ? "edges" :
            position == "missing" ? "contains" : position;
        return result;
    }
}
