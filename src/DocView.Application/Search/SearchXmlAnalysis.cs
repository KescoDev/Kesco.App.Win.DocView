using DocView.Domain;

namespace DocView.Application;

/// <summary>Разбирает поддерживаемые прежние критерии после исправления совместимости без выполнения и отбрасывания условий.</summary>
public interface ISearchXmlAnalyzer
{
    /// <summary>Использует зафиксированную местную календарную дату для Today; вызывающая сторона отвечает за ограниченное планирование фоновой работы.</summary>
    SearchXmlAnalysis Analyze(string xml, DateTime today);
}

/// <summary>Результат критерия в исходной позиции для явной проверки; пользовательский текст не попадает в рабочие журналы.</summary>
/// <param name="Position">One-based position in the normalized XML candidate.</param>
/// <param name="Name">Criterion name for review, not a SQL identifier.</param>
/// <param name="Problem">Localized diagnostic, null for a supported valid criterion.</param>
public sealed record SearchCriterionReview(int Position, string Name, string? Problem)
{
    /// <summary>Необязательный независимый анализ свободного ввода для явной проверки; не разрешает выполнение и пропуск условий.</summary>
    /// <remarks>May contain user text. Presentation can display it; operational logs must not include it.</remarks>
    public FreeSearchInput? FreeInput { get; init; }
}

/// <summary>Анализ только для чтения; сам по себе не разрешает пропускать условие и выполнять неограниченный поиск.</summary>
/// <remarks>CanExecute=false denotes an unparseable envelope or resource limit, not rejection of a whole query
/// because one criterion is bad. Such bad criteria remain listed for explicit skip confirmation (DIV-008).</remarks>
public sealed record SearchXmlAnalysis(LegacySearchXmlResult Normalization, bool CanExecute,
    IReadOnlyList<DocumentCriterion> Criteria, IReadOnlyList<SearchCriterionReview> Review, string? EnvelopeProblem);
