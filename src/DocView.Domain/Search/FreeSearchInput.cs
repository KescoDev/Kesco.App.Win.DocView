namespace DocView.Domain;

/// <summary>Лексическая роль исходного фрагмента свободного поиска без подразумеваемой трактовки по БД.</summary>
public enum FreeSearchTokenKind
{
    /// <summary>Буквальный текст, ещё требующий трактовки типа, названия, даты и номера.</summary>
    Term,
    /// <summary>Полное отдельное служебное слово, например «от» или from.</summary>
    ServiceWord,
    /// <summary>Явный префикс номера №, # или буквальный No. в начале элемента, отделённого пробелами.</summary>
    NumberMarker
}

/// <summary>Исходный отрезок ввода для проверки поиска; текст здесь не переписывается и не экранируется для SQL.</summary>
public sealed record FreeSearchToken(FreeSearchTokenKind Kind, string Text, int Start, int Length);

/// <summary>Ограниченный лексический анализ свободного поиска с согласованными границами элементов.</summary>
/// <remarks>Used by XML criterion review and catalog-aware free-search providers.
/// Preserves the entire original string, punctuation and token offsets. Only whitespace splits words.
/// No guessing of dates, character folding, SQL escaping or database access belongs to this step.
/// A single linear scan owns immutable token storage; callers can run it on the existing search queue.</remarks>
public sealed class FreeSearchInput
{
    /// <summary>Точное исходное значение с пробелами для проверки и последующего хранения.</summary>
    public string Original { get; }
    /// <summary>Упорядоченные неизменные фрагменты; пробелы восстанавливаются по Original и смещениям.</summary>
    public IReadOnlyList<FreeSearchToken> Tokens { get; }

    /// <summary>Отклоняет чрезмерный и смыслово пустой ввод, сохраняя каждый неслужебный буквальный фрагмент.</summary>
    /// <remarks>No. retains the legacy case-sensitive spelling. Marker recognition occurs only at a token's
    /// beginning; embedded marker-like text remains part of the identifier. Attached marker remainders
    /// remain literal terms even when their spelling resembles a service word.</remarks>
    public FreeSearchInput(string original)
    {
        ArgumentNullException.ThrowIfNull(original);
        if (original.Length is < 2 or > 4000) throw new ArgumentException("Free search requires 2–4000 characters.", nameof(original));
        Original = original;
        var tokens = new List<FreeSearchToken>();
        for (int position = 0; position < original.Length;)
        {
            if (char.IsWhiteSpace(original[position])) { position++; continue; }
            int start = position;
            while (position < original.Length && !char.IsWhiteSpace(original[position])) position++;
            int length = position - start;
            var word = original.AsSpan(start, length);
            int markerLength = word[0] is '№' or '#' ? 1 : word.StartsWith("No.", StringComparison.Ordinal) ? 3 : 0;
            if (markerLength != 0)
            {
                Add(FreeSearchTokenKind.NumberMarker, start, markerLength);
                if (length > markerLength) Add(FreeSearchTokenKind.Term, start + markerLength, length - markerLength);
            }
            else
            {
                bool service = word.Equals("от", StringComparison.OrdinalIgnoreCase) || word.Equals("ot", StringComparison.OrdinalIgnoreCase) ||
                    word.Equals("oт", StringComparison.OrdinalIgnoreCase) || word.Equals("оt", StringComparison.OrdinalIgnoreCase) ||
                    word.Equals("from", StringComparison.OrdinalIgnoreCase);
                Add(service ? FreeSearchTokenKind.ServiceWord : FreeSearchTokenKind.Term, start, length);
            }
        }
        if (!tokens.Any(t => t.Kind == FreeSearchTokenKind.Term))
            throw new ArgumentException("Free search has no literal terms.", nameof(original));
        Tokens = tokens.AsReadOnly();

        void Add(FreeSearchTokenKind kind, int start, int length)
        {
            if (tokens.Count == 128) throw new ArgumentException("Free search token capacity exceeded.", nameof(original));
            tokens.Add(new(kind, original.Substring(start, length), start, length));
        }
    }
}
