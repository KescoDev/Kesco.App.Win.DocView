namespace DocView.Domain;

/// <summary>Зафиксированный исходный контекст навигации с сохранением пути, переданного определению полного пути.</summary>
/// <remarks>Catalog hints are validated through the neutral path codec. Noncatalog hints are opaque context
/// input, not filesystem authority or a fabricated catalog root. Raw values must not be logged or formatted.</remarks>
public sealed class CatalogResolutionHint
{
    /// <summary>Неизменная исходная строка контекста, используемая только адаптерами определения пути.</summary>
    public string Value { get; }
    /// <summary>Источник каталога, если зафиксированный контекст использует исходный архивный признак.</summary>
    public CatalogPath? CatalogPath { get; }
    /// <summary>Фиксирует не более пятидесяти исходных символов без удаления пробелов, нормализации и замены подсказки.</summary>
    public CatalogResolutionHint(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.Length > 50 || value.Any(char.IsControl)) throw new ArgumentException("Invalid captured navigation hint.", nameof(value));
        Value = value;
        CatalogPath = value.StartsWith('|') ? global::DocView.Domain.CatalogPath.Parse(value) : null;
    }
    /// <summary>Стандартное форматирование исключает закрытый зафиксированный контекст.</summary>
    public override string ToString() => nameof(CatalogResolutionHint);
}
