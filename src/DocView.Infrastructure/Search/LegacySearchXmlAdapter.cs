using System.Xml;
using System.Xml.Linq;
using DocView.Application;

namespace DocView.Infrastructure;

/// <summary>Обновляет десять семейств распространения изображений и рабочий псевдоним через узлы XML, а не замену строк.</summary>
/// <remarks>
/// Reference: RepairOldSearchOptions.RepairAllSpreadOutSearchOptions in the legacy Data library.
/// Used by SearchXmlAnalyzer before the found-search controller's explicit review. Only unambiguous
/// flat families are upgraded. Unknown criteria, attributes and values survive for later validation.
/// No DB/filesystem/UI dependencies, retries, timers or logging of potentially sensitive XML.
/// Each call owns/disposes its readers and private XML tree; immutable strings leave the adapter.
/// Parsing is bounded to 256 Ki characters, depth 32 and 2048 options; DTD/resolvers are disabled.
/// </remarks>
public sealed class LegacySearchXmlAdapter : ILegacySearchXmlAdapter
{
    /// <summary>Предел ресурсов отдельного сохранённого запроса, а не число результатов поиска.</summary>
    public const int MaximumCharacters = 256 * 1024;

    /// <summary>Старые имена семейств и равнозначные битовые маски распространения; порядок соответствует прежнему исправлению.</summary>
    private sealed record Family(string Main, string Who, string When, string Mask, bool Negative = false,
        string? Where = null, string? How = null)
    {
        public string Target => Negative ? "Image.NotSpreadOut" : "Image.SpreadOut";
        public string?[] Names => [Main, Who, When, How, Where];
    }

    private static readonly Family[] Families =
    [
        new("Image.Send", "Image.Отправитель", "Image.ДатаОтправки", "9", How: "Image.ТипОтправки"),
        new("Image.Email", "Image.СубъектОтправкиЭлПочты", "Image.ДатаОтправкиЭлПочты", "1", Where: "Image.АдресЭлПочты"),
        new("Image.Download", "Image.СубъектВыгрузкиВфайл", "Image.ДатаВыгрузкиВфайл", "2"),
        new("Image.Print", "Image.СубъектОтправкиНаПринтер", "Image.ДатаОтправкиНаПринтер", "4"),
        new("Image.Fax", "Image.СубъектОтправкиФакса", "Image.ДатаОтправкиФакса", "8"),
        new("Image.NotEmail", "Image.СубъектНеОтправкиЭлПочты", "Image.ДатаНеОтправкиЭлПочты", "1", true),
        new("Image.NotDownload", "Image.СубъектНеВыгрузкиВфайл", "Image.ДатаНеВыгрузкиВфайл", "2", true),
        new("Image.NotPrint", "Image.СубъектНеОтправкиНаПринтер", "Image.ДатаНеОтправкиНаПринтер", "4", true),
        new("Image.NotFax", "Image.СубъектНеОтправкиФакса", "Image.ДатаНеОтправкиФакса", "8", true),
        new("Image.NotSend", "Image.НеОтправлялось", "Image.ДатаНеОтправлялось", "9", true)
    ];

    /// <inheritdoc />
    public LegacySearchXmlResult Normalize(string xml)
    {
        ArgumentNullException.ThrowIfNull(xml);
        LegacySearchXmlResult Unchanged(string warning) => new(xml, xml, false, [], [new(warning)]);
        if (xml.Length > MaximumCharacters) return Unchanged("InputLimit");
        XDocument document;
        try
        {
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null,
                MaxCharactersInDocument = MaximumCharacters
            };
            // Предварительно ограничиваем вложенность до создания дерева; для проверки формы и сериализации
            // не нужен рекурсивный обход глубины, управляемой злоумышленником.
            using (var source = new StringReader(xml))
            using (var reader = XmlReader.Create(source, settings))
                while (reader.Read())
                    if (reader.Depth > 32) return Unchanged("DepthLimit");
            using var text = new StringReader(xml);
            using var treeReader = XmlReader.Create(text, settings);
            document = XDocument.Load(treeReader, LoadOptions.PreserveWhitespace);
        }
        catch (XmlException) { return Unchanged("InvalidXml"); }

        var root = document.Root!;
        if (root.Name != "Options") return Unchanged("UnexpectedEnvelope");
        var options = root.Elements().ToArray();
        if (options.Length > 2048) return Unchanged("OptionLimit");
        if (options.Any(x => x.Name != "Option" || x.HasElements) ||
            root.Nodes().OfType<XText>().Any(x => !string.IsNullOrWhiteSpace(x.Value)) ||
            options.Any(x => x.Nodes().OfType<XText>().Any(t => !string.IsNullOrWhiteSpace(t.Value))))
            return Unchanged("UnexpectedEnvelope");

        var changes = new List<SearchXmlDiagnostic>();
        var warnings = new List<SearchXmlDiagnostic>();
        // Сохраняем явно указанного сотрудника, в отличие от прежнего редактора сохранённых запросов,
        // который заменял его на CurEmp.ID. Пустое значение остаётся динамическим до выполнения поставщиком.
        for (int i = 0; i < options.Length; i++)
            if ((string?)options[i].Attribute("name") == "находится в Работе")
            {
                options[i].SetAttributeValue("name", "ВРаботе");
                changes.Add(new("WorkCriterionRenamed", i));
            }
        // Поиск привязан к исходным узлам и позициям, чтобы положительные и отрицательные обновления
        // случайно не переосмысливали узлы, созданные предыдущим семейством.
        var lookup = options.ToLookup(x => (string?)x.Attribute("name"), StringComparer.Ordinal);
        foreach (var polarity in Families.GroupBy(x => x.Negative))
        {
            var active = polarity.Where(f => f.Names.Any(n => n is not null && lookup.Contains(n))).ToArray();
            foreach (var family in active)
            {
                var members = family.Names.Where(n => n is not null).SelectMany(n => lookup[n]).ToArray();
                int index = Array.IndexOf(options, members[0]);
                string[] targets = [family.Target, family.Target + "Who", family.Target + "When",
                    family.Target + "How", family.Target + "Where"];
                if (active.Length > 1 || targets.Any(lookup.Contains) ||
                    family.Names.Any(n => n is not null && lookup[n].Skip(1).Any()))
                {
                    warnings.Add(new("AmbiguousDistributionFamily", index));
                    continue;
                }
                // В исходной системе нет опоры вставки для одиночного Where/How. Сохраняем это неполное
                // семейство, пока редактор не сможет определить его предполагаемый смысл.
                var anchor = lookup[family.Main].FirstOrDefault() ?? lookup[family.Who].FirstOrDefault()
                    ?? lookup[family.When].FirstOrDefault();
                if (anchor is null) { warnings.Add(new("IncompleteDistributionFamily", index)); continue; }
                var how = family.How is null ? null : lookup[family.How].SingleOrDefault();
                string? mask = how is null ? family.Mask : ConvertSendType((string?)how.Attribute("value"));
                if (mask is null) { warnings.Add(new("UnknownSendType", index)); continue; }

                var missing = new List<XElement>();
                for (int i = 0; i < targets.Length; i++)
                {
                    var oldName = family.Names[i];
                    var existing = oldName is null ? null : lookup[oldName].SingleOrDefault();
                    if (existing is not null)
                    {
                        existing.SetAttributeValue("name", targets[i]);
                        if (i == 3) existing.SetAttributeValue("value", mask);
                    }
                    else
                    {
                        var added = new XElement("Option", new XAttribute("name", targets[i]));
                        if (i is 0 or 3) added.SetAttributeValue("open", "false");
                        if (i == 3) added.SetAttributeValue("value", mask);
                        missing.Add(added);
                    }
                }
                anchor.AddAfterSelf(missing);
                changes.Add(new("DistributionFamilyUpgraded", index));
            }
        }
        return new(xml, changes.Count == 0 ? xml : document.ToString(SaveOptions.DisableFormatting), true,
            changes.AsReadOnly(), warnings.AsReadOnly());
    }

    /// <summary>Только известные старые режимы отправки; неизвестные требуют проверки вместо прежней скрытой нулевой маски.</summary>
    private static string? ConvertSendType(string? value) => value?.Trim() switch
    {
        null or "" or "0" or "3" => "9", "1" => "8", "2" => "1", _ => null
    };
}
