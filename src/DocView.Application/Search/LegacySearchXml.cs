namespace DocView.Application;

/// <summary>Граница совместимости сохранённого прежнего XML поиска до проверки типизированных критериев.</summary>
/// <remarks>
/// Used by ISearchXmlAnalyzer before controller review. Normalization never executes
/// a search, drops conditions or overwrites saved XML. Parsing success is not permission
/// to execute: the caller must still validate every criterion and resolve warnings.
/// </remarks>
public interface ILegacySearchXmlAdapter
{
    /// <summary>Возвращает известные обновления формата с сохранением смысла и диагностику без ввода-вывода.</summary>
    /// <remarks>Pure bounded CPU work; safe for concurrent calls. The search workflow owns scheduling.</remarks>
    LegacySearchXmlResult Normalize(string xml);
}

/// <summary>Диагностика преобразования или неразрешённой проблемы совместимости без содержимого.</summary>
/// <param name="Code">Stable identifier for presentation localization; contains no query values.</param>
/// <param name="OptionIndex">Zero-based original option position, or null for the whole input.</param>
public sealed record SearchXmlDiagnostic(string Code, int? OptionIndex = null);

/// <summary>Исходный текст без потерь и нормализованный кандидат; ни один не является исполняемым контрактом поиска.</summary>
/// <param name="OriginalXml">Exact caller input, retained for editing/recovery; do not log its contents.</param>
/// <param name="Xml">Candidate XML, or exact original when no safe change was made.</param>
/// <param name="ParsedOptions">Whether bounded parsing produced the expected flat Options/Option envelope.</param>
/// <param name="Changes">Known format conversions; not proof of criterion validity.</param>
/// <param name="Warnings">Unresolved repairs. These do not instruct the caller to discard the whole query.</param>
public sealed record LegacySearchXmlResult(string OriginalXml, string Xml, bool ParsedOptions,
    IReadOnlyList<SearchXmlDiagnostic> Changes, IReadOnlyList<SearchXmlDiagnostic> Warnings);
