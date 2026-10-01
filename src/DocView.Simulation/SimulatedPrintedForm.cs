using DocView.Domain;

namespace DocView.Simulation;

/// <summary>Synthetic authorized image's printed-form ID and its resolved name in the current operator language.</summary>
/// <remarks>Null ID is an ordinary image; null name models a missing catalog row. No actual image bytes are owned.</remarks>
public sealed record SimulatedPrintedForm(int? FormId, string? Name);

/// <summary>Simulator counterpart of printed-form name quantification, including SQL trailing-space equality.</summary>
internal static class SimulatedPrintedFormSearch
{
    /// <summary>Matches immutable store-owned image facts; OrdinalIgnoreCase approximates the stand's SQL collation.</summary>
    internal static bool Matches(IReadOnlyList<SimulatedPrintedForm> forms, PrintedFormCriterion criterion)
    {
        if (criterion.Names.Count == 0) return forms.Any(f => f.FormId > 0) == criterion.Exists;
        bool Match(string name) => forms.Any(f => f.FormId.HasValue && f.Name is not null &&
            string.Equals(f.Name.TrimEnd(' '), name.TrimEnd(' '), StringComparison.OrdinalIgnoreCase)) == criterion.Exists;
        return criterion.RequireAll ? criterion.Names.All(Match) : criterion.Names.Any(Match);
    }
}
