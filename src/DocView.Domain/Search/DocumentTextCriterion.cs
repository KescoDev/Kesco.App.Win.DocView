namespace DocView.Domain;

/// <summary>Предметные метаданные с согласованной равнозначностью символов названия и номера при поиске.</summary>
public enum DocumentTextField
{
    /// <summary>Явное название с подстановкой имени типа при пустом названии.</summary>
    Title,
    /// <summary>Номер документа, включая явное условие отсутствия номера.</summary>
    Number
}

/// <summary>Позиция буквального фрагмента; поиск номера через XML сохраняет прежнее правило двух краёв.</summary>
public enum DocumentTextPosition
{
    /// <summary>Фрагмент в любом месте; значение по умолчанию для новых условий.</summary>
    Contains,
    /// <summary>Фрагмент в начале полного значения.</summary>
    Prefix,
    /// <summary>Фрагмент с любого края, как задаёт прежний XML номера документа.</summary>
    PrefixOrSuffix
}

/// <summary>Неизменное буквальное условие названия или номера; ввод сохраняется независимо от поисковых копий поставщика.</summary>
/// <remarks>Empty title requests an explicit nonempty title, without type fallback. Empty number is valid
/// only with missingNumber; it matches an empty stored number. DIV-011/012 govern literal matching and
/// character equivalence. Application never receives SQL fragments or database functions.</remarks>
public sealed class DocumentTextCriterion : DocumentCriterion
{
    /// <summary>Поле метаданных, чьи предметные правила сопоставления применяются.</summary>
    public DocumentTextField Field { get; }
    /// <summary>Точный декодированный ввод; удаление пробелов и замена символов не меняют это значение.</summary>
    public string Value { get; }
    /// <summary>Позиция буквального фрагмента; пользовательские подстановочные символы не разрешаются.</summary>
    public DocumentTextPosition Position { get; }
    /// <summary>Явный запрос документа без номера.</summary>
    public bool MissingNumber { get; }

    /// <summary>Отклоняет неоднозначный пустой номер и неподдерживаемые сочетания поля и режима до выполнения.</summary>
    public DocumentTextCriterion(DocumentTextField field, string value,
        DocumentTextPosition position = DocumentTextPosition.Contains, bool missingNumber = false)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (!Enum.IsDefined(field) || !Enum.IsDefined(position)) throw new ArgumentOutOfRangeException(nameof(field));
        if (value.Length > 4000 || field == DocumentTextField.Title && (missingNumber || position == DocumentTextPosition.PrefixOrSuffix)
            || field == DocumentTextField.Number && (missingNumber != (value.Length == 0)))
            throw new ArgumentException("Invalid document text criterion.", nameof(value));
        Field = field; Value = value; Position = position; MissingNumber = missingNumber;
    }
}

/// <summary>Согласованная равнозначность названий и номеров для адаптеров вне SQL; не общее преобразование алфавита и не нормализация назначения.</summary>
/// <remarks>Matches the current database search-copy replacements (DIV-012). SQL uses its existing function;
/// contract tests compare this pure implementation with that function. Neither whitespace nor punctuation changes.</remarks>
public static class DocumentSearchEquivalence
{
    /// <summary>Возвращает поисковую копию; вызывающая сторона сохраняет оригинал для отображения и хранения.</summary>
    public static string Normalize(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        const string source = "ЁКЕНХВАРОСМТŠŽÕÖÔÄÀÂÜÙÛËÉÈÊÎÏÇŸŇ";
        const string target = "ekehxbapocmtszoooaaauuueeeeiicyn";
        return string.Create(value.Length, value, (output, input) =>
        {
            for (int i = 0; i < input.Length; i++)
            {
                int match = source.IndexOf(char.ToUpperInvariant(input[i]));
                output[i] = match < 0 ? input[i] : target[match];
            }
        });
    }
}
