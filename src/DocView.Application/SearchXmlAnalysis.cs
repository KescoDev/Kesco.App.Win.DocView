using DocView.Domain;

namespace DocView.Application;

/// <summary>Parses supported legacy criteria after compatibility repair without executing or discarding conditions.</summary>
public interface ISearchXmlAnalyzer
{
    /// <summary>Uses a captured local calendar date for Today; the caller owns bounded worker scheduling.</summary>
    SearchXmlAnalysis Analyze(string xml, DateTime today);
}

/// <summary>One original-position criterion outcome for explicit review; user text must never enter operational logs.</summary>
/// <param name="Position">One-based position in the normalized XML candidate.</param>
/// <param name="Name">Criterion name for review, not a SQL identifier.</param>
/// <param name="Problem">Localized diagnostic, null for a supported valid criterion.</param>
public sealed record SearchCriterionReview(int Position, string Name, string? Problem)
{
    /// <summary>Optional neutral free-input analysis for explicit review; it never authorizes execution or omission.</summary>
    /// <remarks>May contain user text. Presentation can display it; operational logs must not include it.</remarks>
    public FreeSearchInput? FreeInput { get; init; }
}

/// <summary>Read-only analysis, never itself authorization to skip a condition or run unrestricted search.</summary>
/// <remarks>CanExecute=false denotes an unparseable envelope or resource limit, not rejection of a whole query
/// because one criterion is bad. Such bad criteria remain listed for explicit skip confirmation (DIV-008).</remarks>
public sealed record SearchXmlAnalysis(LegacySearchXmlResult Normalization, bool CanExecute,
    IReadOnlyList<DocumentCriterion> Criteria, IReadOnlyList<SearchCriterionReview> Review, string? EnvelopeProblem);
