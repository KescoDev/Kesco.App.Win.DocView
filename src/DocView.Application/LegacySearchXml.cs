namespace DocView.Application;

/// <summary>Compatibility boundary for saved legacy search XML, before typed criterion validation.</summary>
/// <remarks>
/// B08 foundation; not yet wired to the XML editor/compiler. Normalization never executes
/// a search, drops conditions or overwrites saved XML. Parsing success is not permission
/// to execute: the caller must still validate every criterion and resolve warnings.
/// </remarks>
public interface ILegacySearchXmlAdapter
{
    /// <summary>Returns known, meaning-preserving format upgrades and diagnostics without I/O.</summary>
    /// <remarks>Pure bounded CPU work; safe for concurrent calls. The search workflow owns scheduling.</remarks>
    LegacySearchXmlResult Normalize(string xml);
}

/// <summary>Non-content diagnostic for a conversion or an unresolved compatibility problem.</summary>
/// <param name="Code">Stable identifier for presentation localization; contains no query values.</param>
/// <param name="OptionIndex">Zero-based original option position, or null for the whole input.</param>
public sealed record SearchXmlDiagnostic(string Code, int? OptionIndex = null);

/// <summary>Lossless source plus a normalized candidate; neither is an executable search contract.</summary>
/// <param name="OriginalXml">Exact caller input, retained for editing/recovery; do not log its contents.</param>
/// <param name="Xml">Candidate XML, or exact original when no safe change was made.</param>
/// <param name="ParsedOptions">Whether bounded parsing produced the expected flat Options/Option envelope.</param>
/// <param name="Changes">Known format conversions; not proof of criterion validity.</param>
/// <param name="Warnings">Unresolved repairs. These do not instruct the caller to discard the whole query.</param>
public sealed record LegacySearchXmlResult(string OriginalXml, string Xml, bool ParsedOptions,
    IReadOnlyList<SearchXmlDiagnostic> Changes, IReadOnlyList<SearchXmlDiagnostic> Warnings);
