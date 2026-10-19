using DocView.Application;

namespace DocView.Presentation.Core;

/// <summary>Отдельное исходное поле номера и флажок отсутствия номера с утверждённым контрактом явного положения.</summary>
/// <remarks>Existing legacy mode/value pairs are retained when the checkbox is unchanged. A changed checkbox
/// uses DIV-030 position to express missing/nonmissing unambiguously without erasing the original number.
/// Source visual composition has no extra mode selector; the descriptive label reflects the stored position.</remarks>
public sealed class SearchNumberEditorState
{
    private readonly bool initialMissing;
    private readonly string? position;
    /// <summary>Исходный буквальный номер; в представлении никогда не обрезается и не преобразуется для SQL.</summary>
    public string Value { get; set; }
    /// <summary>Исходный флажок, независимый от сохранённого отключённого текста.</summary>
    public bool Missing { get; set; }
    /// <summary>Объясняет действующее явное или исходное правило в области поясняющей подписи исходной формы.</summary>
    public string Description => Missing && initialMissing && position is null && Value.Length > 0 ?
        "В сохранённом условии указан номер: поиск выполняется по его началу или концу. Чтобы искать без номера, создайте новое условие." :
        Missing ? "Поиск документов без номера. Введённый текст сохраняется в условии." : position switch
    {
        "contains" or "missing" => "Поиск указанного фрагмента в любой части номера. Специальные символы ищутся буквально.",
        "prefix" => "Поиск с начала номера. Специальные символы ищутся буквально.",
        null or "" or "edges" => "Поиск по началу или концу номера, как в исходном условии. Специальные символы ищутся буквально.",
        _ => "Сохранённый режим номера не распознан. Перед выполнением поиска потребуется проверка условия."
    };
    /// <summary>Читает исходный контракт флажка без исправления или сериализации импортированного XML.</summary>
    public SearchNumberEditorState(SearchEditorOption option)
    {
        if (option.Name != "Номер") throw new ArgumentException("Expected the document number condition.");
        Value = option.Attributes.GetValueOrDefault("value") ?? ""; position = option.Attributes.GetValueOrDefault("position");
        Missing = position == "missing" || position is null && string.Equals(option.Attributes.GetValueOrDefault("mode"), "no", StringComparison.OrdinalIgnoreCase);
        initialMissing = Missing;
    }
    /// <summary>Меняет только буквальное значение и явно изменённое состояние отсутствия; несвязанные атрибуты прежней системы сохраняются.</summary>
    public IReadOnlyDictionary<string, string> Attributes()
    {
        var result = new Dictionary<string, string> { ["value"] = Value };
        if (Missing != initialMissing) result["position"] = Missing ? "missing" : position is null ? "edges" :
            position == "missing" ? "contains" : position;
        return result;
    }
}
