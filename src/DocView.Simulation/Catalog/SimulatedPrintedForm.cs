using DocView.Domain;

namespace DocView.Simulation;

/// <summary>Идентификатор печатной формы искусственного разрешённого изображения и его определённое имя на языке текущего оператора.</summary>
/// <remarks>Null ID is an ordinary image; null name models a missing catalog row. No actual image bytes are owned.</remarks>
public sealed record SimulatedPrintedForm(int? FormId, string? Name);

/// <summary>Аналог правил «каждый» и «любой» для названий печатных форм в имитаторе, включая равенство конечных пробелов SQL.</summary>
internal static class SimulatedPrintedFormSearch
{
    /// <summary>Сопоставляет неизменные сведения изображений хранилища; OrdinalIgnoreCase приближает правила сравнения SQL стенда.</summary>
    internal static bool Matches(IReadOnlyList<SimulatedPrintedForm> forms, PrintedFormCriterion criterion)
    {
        if (criterion.Names.Count == 0) return forms.Any(f => f.FormId > 0) == criterion.Exists;
        bool Match(string name) => forms.Any(f => f.FormId.HasValue && f.Name is not null &&
            string.Equals(f.Name.TrimEnd(' '), name.TrimEnd(' '), StringComparison.OrdinalIgnoreCase)) == criterion.Exists;
        return criterion.RequireAll ? criterion.Names.All(Match) : criterion.Names.Any(Match);
    }
}
