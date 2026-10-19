namespace DocView.Domain;

/// <summary>Ищет изображения именованных печатных форм либо любую печатную форму при отсутствии названий.</summary>
/// <remarks>Names are exact catalog names in the executing operator's language, not substrings or normalized
/// document titles. DIV-020 quantifies each existence/absence separately: RequireAll is AND, otherwise OR.
/// Empty input tests any positive printed-form ID, including one missing from the name catalog, as legacy does.</remarks>
public sealed class PrintedFormCriterion : DocumentCriterion
{
    /// <summary>Исходный список через точку с запятой, сохраняемый без удаления пробелов и преобразования символов.</summary>
    public string Value { get; }
    /// <summary>Собственные неизменные имена. Пустой набор означает любую печатную форму; явно пустые элементы остаются именами.</summary>
    public IReadOnlyList<string> Names { get; }
    /// <summary>True ищет наличие, false — отсутствие каждого выбранного имени.</summary>
    public bool Exists { get; }
    /// <summary>True требует условие каждого имени, false — хотя бы одного.</summary>
    public bool RequireAll { get; }
    /// <summary>Фиксирует ограниченный прежний список имён до поиска каталога и изображения.</summary>
    public PrintedFormCriterion(bool exists, string value = "", bool requireAll = false)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.Length > 4000) throw new ArgumentException("Printed form list is too long.", nameof(value));
        string[] names = value.Length == 0 ? [] : value.Split(';');
        if (names.Length > 128) throw new ArgumentException("Printed form name capacity exceeded.", nameof(value));
        Value = value; Names = Array.AsReadOnly(names); Exists = exists; RequireAll = requireAll;
    }
}
