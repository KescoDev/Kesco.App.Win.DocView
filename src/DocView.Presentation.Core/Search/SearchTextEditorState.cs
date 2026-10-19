using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Отдельные исходные поля TextSearchForm/Text0SearchForm; буквальный текст сохраняется посимвольно без изменений.</summary>
/// <remarks>Mode mapping belongs here, not in WPF handlers. DIV-042 gives title a new explicit position while
/// preserving the actual contains semantics of old XML. Other text criteria keep their original mode contract.
/// No wildcard escaping, normalization, SQL or search execution occurs in this draft.</remarks>
public sealed class SearchTextEditorState
{
    private readonly SearchEditorOption original;
    private readonly DocumentTextPosition? initialPosition;
    /// <summary>Точный редактируемый текст пользователя без обрезки пробелов и замены пунктуации.</summary>
    public string Value { get; set; }
    /// <summary>Null обозначает неподдерживаемую явную позицию, требующую исправления или позднейшей проверки поиска.</summary>
    public DocumentTextPosition? Position { get; set; }
    /// <summary>Свободный поиск Text0 не имеет переключателей режима.</summary>
    public bool IsFreeText { get; }
    /// <summary>Фиксирует исходные договорённости полей без записи XML и изменения переданного снимка.</summary>
    public SearchTextEditorState(SearchEditorOption option)
    {
        original = option;
        string? editor = SearchSourceCatalog.Find(option.Name)?.LegacyEditor;
        if (editor is not ("TextSearchForm" or "Text0SearchForm")) throw new ArgumentException("This condition has no source text editor.");
        IsFreeText = editor == "Text0SearchForm"; Value = option.Attributes.GetValueOrDefault("value") ?? "";
        Position = option.Name == "Название" ? option.Attributes.GetValueOrDefault("position") switch
        { null or "" or "contains" => DocumentTextPosition.Contains, "prefix" => DocumentTextPosition.Prefix, _ => null } :
            string.Equals(option.Attributes.GetValueOrDefault("mode"), "intext", StringComparison.OrdinalIgnoreCase) ? DocumentTextPosition.Contains : DocumentTextPosition.Prefix;
        initialPosition = Position;
    }
    /// <summary>Возвращает только изменённые поля режима; неизменённые метаданные прежнего приложения сохраняются при правке поля.</summary>
    public IReadOnlyDictionary<string, string> Attributes()
    {
        var patch = new Dictionary<string, string> { ["value"] = Value };
        if (IsFreeText) return patch;
        if (Position is not (DocumentTextPosition.Prefix or DocumentTextPosition.Contains))
            throw new ArgumentException("Выберите: начинается с или содержит.");
        if (Position != initialPosition)
        {
            if (original.Name == "Название") patch["position"] = Position == DocumentTextPosition.Prefix ? "prefix" : "contains";
            else patch["mode"] = Position == DocumentTextPosition.Prefix ? "start" : "intext";
        }
        return patch;
    }
}
