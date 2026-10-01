using System.Globalization;
using System.Xml.Linq;
using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>B08 parser for document IDs, text, dates, work and image distribution, with review diagnostics for remaining criteria.</summary>
/// <remarks>Uses audited ListOption/DateOption semantics. Unknown/invalid conditions are retained in the review;
/// the Application-facing result cannot authorize dropping them. XML repair occurs first. No I/O or SQL execution.
/// All allocations are bounded by the adapter input limit and 128 executable criteria; callers may run this pure
/// CPU work on their single search worker. Production XML beyond this implemented subset remains unsupported.</remarks>
public sealed class SearchXmlAnalyzer(ILegacySearchXmlAdapter adapter) : ISearchXmlAnalyzer
{
    /// <inheritdoc />
    public SearchXmlAnalysis Analyze(string xml, DateTime today)
    {
        var normalized = adapter.Normalize(xml);
        if (!normalized.ParsedOptions)
            return new(normalized, false, [], [], "XML невалиден или превышает допустимый размер/структуру. Исправьте исходный текст; условия не удалены.");
        // The adapter has already rejected DTD and bounded the exact candidate being parsed.
        var options = XDocument.Parse(normalized.Xml).Root!.Elements().ToArray();
        if (options.Length > 128)
            return new(normalized, false, [], [], "Поддерживается не более 128 условий в одном запросе. Исходный XML сохранён.");
        var criteria = new List<DocumentCriterion>(); var review = new List<SearchCriterionReview>();
        var handled = new HashSet<int>();
        for (int i = 0; i < options.Length; i++)
        {
            if (handled.Contains(i)) continue;
            var option = options[i]; string name = (string?)option.Attribute("name") ?? "(без имени)";
            try
            {
                if (name == "СтрокаПоиска")
                {
                    var free = new FreeSearchCriterion((string?)option.Attribute("value") ?? "");
                    criteria.Add(free);
                    review.Add(new(i + 1, name, null) { FreeInput = free.Input });
                    continue;
                }
                string? family = DistributionFamily(name);
                if (family is not null)
                {
                    var members = options.Select((node, index) => (node, index))
                        .Where(x => DistributionFamily((string?)x.node.Attribute("name") ?? "") == family).ToArray();
                    foreach (var member in members) handled.Add(member.index);
                    name = family;
                    criteria.Add(ParseDistribution(family, members.Select(x => x.node).ToArray(), today.Date));
                    review.Add(new(i + 1, name, null));
                    continue;
                }
                DocumentCriterion? criterion = name switch
                {
                    "КодДокумента" => ParseIds(option),
                    "Дата" => ParseDate(option, today.Date),
                    "ВРаботе" => ParseWork(option),
                    // The audited title override produces contains for both legacy modes, unlike generic TextOption.
                    "Название" => new DocumentTextCriterion(DocumentTextField.Title, (string?)option.Attribute("value") ?? ""),
                    "Номер" => ParseNumber(option),
                    "Описание" => new DocumentDescriptionCriterion((string?)option.Attribute("value") ?? "",
                        string.Equals((string?)option.Attribute("mode"), "and", StringComparison.OrdinalIgnoreCase)),
                    "ТипДокумента" => ParseTypes(option),
                    "ПечатнаяФорма" or "ОтсутствуетПечатнаяФорма" => new PrintedFormCriterion(name == "ПечатнаяФорма",
                        (string?)option.Attribute("value") ?? "", string.Equals((string?)option.Attribute("mode"), "and", StringComparison.OrdinalIgnoreCase)),
                    "Выполнен" => ParseCompletion(option),
                    "НеВыполнен" => new DocumentCompletionCriterion(false),
                    "Image.Хранилище" or "Image.НеВХранилище" => options.Count(x => (string?)x.Attribute("name") == name) == 1
                        ? ParseStorage(option, name == "Image.НеВХранилище") : throw new FormatException(),
                    "Image.РазмерИзображения" or "Image.КоличествоСтраниц" => options.Count(x => (string?)x.Attribute("name") == name) == 1
                        ? new ImageRangeCriterion(name == "Image.РазмерИзображения" ? ImageMeasurement.SizeBytes : ImageMeasurement.Pages,
                            ParseImageBound(option,"min"),ParseImageBound(option,"max")) : throw new FormatException(),
                    "Image.ТипФайлаИзображения" => options.Count(x => (string?)x.Attribute("name") == name) == 1
                        ? new ImageFormatCriterion(((string?)option.Attribute("value") ?? "") switch
                        { "1" => StoredImageFormatSelection.Tiff, "2" => StoredImageFormatSelection.Pdf,
                            "" or "0" or "3" => StoredImageFormatSelection.Any, _ => throw new FormatException() }) : throw new FormatException(),
                    "Image.Получено" => new IncomingFaxCriterion(),
                    "ЭлФорма" => new DocumentContentCriterion(DocumentContentKind.ElectronicForm, true),
                    "ЭлФормаОтсутствует" => new DocumentContentCriterion(DocumentContentKind.ElectronicForm, false),
                    "Image.Изображение" => new DocumentContentCriterion(DocumentContentKind.Image, true),
                    "ИзображениеОтсутствует" or "Image.ИзображениеОтсутствует" => new DocumentContentCriterion(DocumentContentKind.Image, false),
                    _ => null
                };
                if (criterion is null) review.Add(new(i + 1, name, "Условие пока не поддерживается новой реализацией."));
                else { criteria.Add(criterion); review.Add(new(i + 1, name, null)); }
            }
            catch (Exception error) when (error is ArgumentException or FormatException or OverflowException)
            { review.Add(new(i + 1, name, "Невалидное значение XML-условия.")); }
        }
        if (criteria.OfType<DocumentIdsCriterion>().Sum(x => x.Ids.Count) + criteria.OfType<ImageDistributionCriterion>().Sum(x => x.Employees.Count) +
            criteria.OfType<DocumentCompletionCriterion>().Sum(x => x.Employees.Count) + criteria.OfType<DocumentTypeCriterion>().Sum(x => x.Selections.Count) > 10000)
            return new(normalized, false, [], review.AsReadOnly(), "Суммарно допускается не более 10000 кодов. Исходный XML сохранён.");
        if (criteria.OfType<FreeSearchCriterion>().Sum(x => x.Input.Tokens.Count) > 128)
            return new(normalized, false, [], review.AsReadOnly(), "Свободный поиск содержит более 128 фрагментов. Исходный XML сохранён.");
        if (criteria.OfType<DocumentDescriptionCriterion>().Sum(x => x.Terms.Count) > 128)
            return new(normalized, false, [], review.AsReadOnly(), "Поиск описания содержит более 128 фрагментов. Исходный XML сохранён.");
        if (criteria.OfType<PrintedFormCriterion>().Sum(x => x.Names.Count) > 128)
            return new(normalized, false, [], review.AsReadOnly(), "Поиск печатных форм содержит более 128 имён. Исходный XML сохранён.");
        return new(normalized, true, criteria.AsReadOnly(), review.AsReadOnly(), null);
    }

    /// <summary>Reads an explicit integer bound; never strips punctuation, rounds decimals or guesses byte units.</summary>
    private static int? ParseImageBound(XElement option, string attribute)
    {
        string value = (string?)option.Attribute(attribute) ?? "";
        return value.Length == 0 ? null : int.Parse(value,NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture);
    }

    /// <summary>Empty/zero storage means any assigned location; malformed IDs require DIV-008 review instead of broadening.</summary>
    /// <remarks>Duplicate storage options are reviewed as invalid instead of silently taking the first as legacy does.
    /// Negative storage never expands subnodes. Original XML and unused attributes remain unchanged.</remarks>
    private static ImageStorageCriterion ParseStorage(XElement option, bool excluded)
    {
        string value = (string?)option.Attribute("value") ?? "";
        if (value.Length > 9 || value.Any(c => c is < '0' or > '9')) throw new FormatException();
        int id = value.Length == 0 ? 0 : int.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture);
        bool descendants = !excluded && string.Equals((string?)option.Attribute("subnodes"), "true", StringComparison.OrdinalIgnoreCase);
        return new(id, descendants, excluded);
    }

    /// <summary>Reads legacy numeric IDs with optional S then C flags without rewriting or dropping malformed entries.</summary>
    /// <remarks>Legacy type criteria always union entries regardless of mode. DIV-018 preserves differing flags;
    /// catalog expansion occurs at execution. Parsing never makes database calls or discards invalid selectors.</remarks>
    private static DocumentTypeCriterion ParseTypes(XElement option)
    {
        string value = (string?)option.Attribute("value") ?? "";
        var parts = value.Split(',');
        if (parts.Length > 10000) throw new FormatException();
        return new(parts.Select(part =>
        {
            var digits = part.AsSpan();
            bool children = digits.EndsWith("C", StringComparison.OrdinalIgnoreCase);
            if (children) digits = digits[..^1];
            bool similar = digits.EndsWith("S", StringComparison.OrdinalIgnoreCase);
            if (similar) digits = digits[..^1];
            if (digits.Length is < 1 or > 9) throw new FormatException();
            foreach (char c in digits) if (c is < '0' or > '9') throw new FormatException();
            return new DocumentTypeSelection(int.Parse(digits, NumberStyles.None, CultureInfo.InvariantCulture), similar, children);
        }).ToArray());
    }

    /// <summary>Empty completion author means unrestricted; DIV-015 applies AND to whole per-author conditions.</summary>
    private static DocumentCompletionCriterion ParseCompletion(XElement option)
    {
        var people = string.IsNullOrEmpty((string?)option.Attribute("value")) ? null : ParseIds(option);
        return new(true, people?.Ids, people?.RequireAll ?? false);
    }

    /// <summary>Preserves strict legacy XML ID syntax and its AND/OR list mode; plain-text ID input has its own editor.</summary>
    private static DocumentIdsCriterion ParseIds(XElement option)
    {
        string value = (string?)option.Attribute("value") ?? "";
        var parts = value.Split(',');
        if (parts.Length > 10000 || parts.Any(p => p.Length is < 1 or > 10 || p[0] is < '1' or > '9' || p.Any(c => c is < '0' or > '9')))
            throw new FormatException();
        return new(parts.Select(p => int.Parse(p, NumberStyles.None, CultureInfo.InvariantCulture)).ToArray(),
            string.Equals((string?)option.Attribute("mode"), "and", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Infers date mode from min/max as MinMaxOption does; upper day is included using a next-day boundary.</summary>
    private static DocumentDateCriterion ParseDate(XElement option, DateTime today)
    {
        string min = (string?)option.Attribute("min") ?? "", max = (string?)option.Attribute("max") ?? "";
        bool interval = min.Length != 0 && max.Length != 0 && min != max;
        DateTime Parse(string value) => value == "Today" && !interval ? today :
            DateTime.ParseExact(value, "dd.MM.yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None);
        return new(min.Length == 0 ? null : Parse(min), max.Length == 0 ? null : Parse(max).AddDays(1));
    }

    /// <summary>DIV-009: empty means the executing operator; invalid explicit values must be reviewed, never substituted.</summary>
    private static DocumentWorkCriterion ParseWork(XElement option)
    {
        string value = (string?)option.Attribute("value") ?? "";
        return new(value.Length == 0 ? null : int.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture));
    }

    /// <summary>Legacy number ignores intext: nonempty input matches either edge; mode=no authorizes only an empty-number request.</summary>
    private static DocumentTextCriterion ParseNumber(XElement option)
    {
        string value = (string?)option.Attribute("value") ?? "";
        bool missing = value.Length == 0 && string.Equals((string?)option.Attribute("mode"), "no", StringComparison.OrdinalIgnoreCase);
        return new(DocumentTextField.Number, value, DocumentTextPosition.PrefixOrSuffix, missing);
    }

    /// <summary>Only the five exact names form a distribution group; unknown similarly named options remain reviewable.</summary>
    private static string? DistributionFamily(string name)
    {
        foreach (string prefix in new[] { "Image.SpreadOut", "Image.NotSpreadOut" })
            if (name == prefix || name == prefix + "Who" || name == prefix + "When" || name == prefix + "How" || name == prefix + "Where")
                return prefix;
        return null;
    }

    /// <summary>Validates a group atomically: a broken subfilter must never disappear while its parent executes.</summary>
    private static ImageDistributionCriterion ParseDistribution(string family, XElement[] options, DateTime today)
    {
        if (options.GroupBy(x => (string?)x.Attribute("name")).Any(group => group.Count() > 1)) throw new FormatException();
        XElement? Part(string suffix) => options.SingleOrDefault(x => (string?)x.Attribute("name") == family + suffix);
        var how = Part("How") ?? throw new FormatException();
        string value = (string?)how.Attribute("value") ?? "";
        int mask = value.Length == 0 ? 0 : int.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture);
        if (mask == 0) mask = (int)ImageDistributionChannel.All;
        var who = Part("Who");
        var people = who is null || string.IsNullOrEmpty((string?)who.Attribute("value")) ? null : ParseIds(who);
        var when = Part("When"); var bounds = when is null ? null : ParseDate(when, today);
        var where = Part("Where");
        return new((ImageDistributionChannel)mask, family == "Image.NotSpreadOut", people?.Ids, people?.RequireAll ?? false,
            bounds?.From, bounds?.Until, (string?)where?.Attribute("value") ?? "",
            string.Equals((string?)where?.Attribute("mode"), "intext", StringComparison.OrdinalIgnoreCase));
    }
}
