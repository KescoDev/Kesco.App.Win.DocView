namespace DocView.Domain;

/// <summary>Буквальные подстроки описания с прежним контрактом списка через запятую и AND/OR.</summary>
/// <remarks>Used by XML searches. Preserves source text and whitespace; commas delimit entries, not wildcards.
/// DIV-011 permits literal punctuation and apostrophes; title/number alphabet equivalence does not apply.
/// Owns a bounded immutable list. Empty entries are invalid and must be explicitly reviewed before omission.</remarks>
public sealed class DocumentDescriptionCriterion : DocumentCriterion
{
    /// <summary>Точное исходное значение через запятые для проверки и хранения.</summary>
    public string Value { get; }
    /// <summary>Собственные буквальные элементы в исходном порядке без удаления пробелов и преобразования алфавита.</summary>
    public IReadOnlyList<string> Terms { get; }
    /// <summary>True требует каждую подстроку; false — хотя бы одну, как прежнее значение по умолчанию.</summary>
    public bool RequireAll { get; }

    /// <summary>Фиксирует непустой список описания до выполнения поставщиком.</summary>
    public DocumentDescriptionCriterion(string value, bool requireAll = false)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.Length is < 1 or > 4000) throw new ArgumentException("Description input requires 1–4000 characters.", nameof(value));
        var terms = value.Split(',');
        if (terms.Length > 128 || terms.Any(t => t.Length == 0)) throw new ArgumentException("Invalid description list.", nameof(value));
        Value = value; Terms = Array.AsReadOnly(terms); RequireAll = requireAll;
    }
}
