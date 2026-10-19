using System.Globalization;
using DocView.Domain;

namespace DocView.Simulation;

/// <summary>Аналог трактовки свободного поиска с учётом каталога в памяти для искусственного разрешённого каталога.</summary>
/// <remarks>Owns type-name pairs, borrows immutable store-owned documents/search copies. Additional type names
/// allow tests to model types without visible documents. OrdinalIgnoreCase approximates, but does not reproduce,
/// SQL collation. Candidate sets never escape this adapter; caller serializes access through the store queue.</remarks>
internal sealed class SimulatedFreeSearch
{
    private readonly IReadOnlyDictionary<int, FoundDocument> documents;
    private readonly IReadOnlyDictionary<int, (string Title, string Number, string EnglishType)> copies;
    private readonly HashSet<(string Native, string English)> types;
    internal SimulatedFreeSearch(IReadOnlyDictionary<int, FoundDocument> documents,
        IReadOnlyDictionary<int, (string Title, string Number, string EnglishType)> copies,
        IEnumerable<(string Native, string English)>? additionalTypes)
    {
        this.documents = documents; this.copies = copies;
        types = documents.Select(x => (x.Value.TypeName, copies[x.Key].EnglishType)).Concat(additionalTypes ?? []).ToHashSet();
    }
    /// <summary>Определяет исходные упорядоченные элементы по всему разрешённому каталогу до применения остальных критериев AND.</summary>
    internal HashSet<int> Match(FreeSearchCriterion criterion)
    {
        var input = criterion.Input; int? explicitId = null;
        if (input.Original.All(c => c is >= '0' and <= '9') && int.TryParse(input.Original, NumberStyles.None, CultureInfo.InvariantCulture, out int id) && documents.ContainsKey(id)) explicitId = id;
        HashSet<(string Native, string English)>? typeMatches = null; HashSet<int>? titleMatches = null;
        var numbers = new List<string>(); DateTime? date = null;
        for (int i = 0; i < input.Tokens.Count; i++)
        {
            var token = input.Tokens[i]; if (token.Kind != FreeSearchTokenKind.Term) continue;
            string folded = DocumentSearchEquivalence.Normalize(token.Text);
            if (explicitId is not null) { numbers.Add(folded); continue; }
            var nextTypes = token.Text.Length < 2 ? [] : types.Where(x => (typeMatches is null || typeMatches.Contains(x)) &&
                (x.Native.Contains(token.Text, StringComparison.OrdinalIgnoreCase) || x.English.Contains(token.Text, StringComparison.OrdinalIgnoreCase))).ToHashSet();
            var nextTitles = token.Text.Length < 2 ? [] : documents.Keys.Where(key => (titleMatches is null || titleMatches.Contains(key)) &&
                copies[key].Title.Contains(folded, StringComparison.OrdinalIgnoreCase)).ToHashSet();
            if (nextTypes.Count > 0 || nextTitles.Count > 0)
            {
                if (nextTypes.Count > 0) typeMatches = nextTypes;
                if (nextTitles.Count > 0) titleMatches = nextTitles;
            }
            else if (!(i > 0 && input.Tokens[i - 1].Kind == FreeSearchTokenKind.NumberMarker) && FreeSearchDate.TryParse(token.Text, out var parsed)) date = parsed;
            else numbers.Add(folded);
        }
        return documents.Values.Where(d => d.DocumentId == explicitId ||
            ((date is null || date.Value.Year >= 1753 && d.DocumentDate == date) &&
             (numbers.Count == 0 || numbers.Any(n => copies[d.DocumentId].Number.StartsWith(n, StringComparison.OrdinalIgnoreCase) || copies[d.DocumentId].Number.EndsWith(n, StringComparison.OrdinalIgnoreCase))) &&
             (typeMatches is null && titleMatches is null || typeMatches?.Contains((d.TypeName, copies[d.DocumentId].EnglishType)) == true || titleMatches?.Contains(d.DocumentId) == true)))
            .Select(d => d.DocumentId).ToHashSet();
    }
}
