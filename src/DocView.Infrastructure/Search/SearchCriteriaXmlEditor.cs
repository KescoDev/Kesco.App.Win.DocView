using System.Collections.ObjectModel;
using System.Xml;
using System.Xml.Linq;
using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>Ограниченная замена редактирования XML прежнего SearchOptionsDialog без потери параметров и очистка с учётом постоянных условий.</summary>
/// <remarks>Original input remains byte-for-character unchanged on Read. Editing serializes the draft tree but
/// preserves other options/attributes, comments and root metadata. Compatibility repair remains an explicit
/// separate workflow. No database, logging, filesystem, WPF or search execution is performed.</remarks>
public sealed class SearchCriteriaXmlEditor(ILegacySearchXmlAdapter adapter) : ISearchCriteriaEditor
{
    /// <inheritdoc />
    public SearchEditorDocument Read(string xml) => Snapshot(xml, Parse(xml));
    /// <inheritdoc />
    public SearchEditorDocument SelectCategory(string xml, int categoryId)
    {
        if (categoryId is < 0 or > 7) throw new ArgumentOutOfRangeException(nameof(categoryId));
        var tree = Parse(xml); string value = categoryId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if ((string?)tree.Root!.Attribute("groupIndex") == value) return Snapshot(xml, tree);
        tree.Root.SetAttributeValue("groupIndex", value); return Edited(tree);
    }
    /// <inheritdoc />
    public SearchEditorSelection SetSelected(string xml, string name, bool selected)
    {
        var tree = Parse(xml); var nodes = tree.Root!.Elements().ToArray();
        var states = nodes.Select((node, index) => new SearchConditionSnapshot(index,
            (string?)node.Attribute("name") ?? "", IsFixed(node),
            node.Attribute("Separate") is null || (string?)node.Attribute("Separate") == "True")).ToArray();
        var transition = SearchConditionSelectionPolicy.Plan(states, name, selected);
        if (!transition.Changes) return new(Snapshot(xml, tree), transition.Problem, transition.ProblemCondition);
        foreach (var change in transition.Separate) nodes[change.Index].SetAttributeValue("Separate", change.Value ? "True" : "False");
        foreach (int index in transition.Remove) nodes[index].Remove();
        foreach (string added in transition.Add)
        {
            var node = new XElement("Option", new XAttribute("name", added));
            if (SearchConditionRules.Find(added)?.SeparateWith is not null) node.SetAttributeValue("Separate", "True");
            tree.Root.Add(node);
        }
        return new(Edited(tree), SearchSelectionProblem.None, null);
    }
    /// <inheritdoc />
    public SearchEditorDocument Apply(string xml, int? index, string name, IReadOnlyDictionary<string, string> attributes)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 128) throw new ArgumentException("Invalid criterion name.");
        if (attributes.Count > 64 || attributes.ContainsKey("name") || attributes.ContainsKey("fixed"))
            throw new ArgumentException("Protected or oversized criterion attributes.");
        var tree = Parse(xml); XElement option;
        if (index.HasValue)
        {
            option = GetEditable(tree, index.Value);
            if ((string?)option.Attribute("name") != name) throw new ArgumentException("Criterion identity changed.");
        }
        else
        {
            if (tree.Root!.Elements().Count() >= 128) throw new ArgumentException("At most 128 options can be edited.");
            option = new("Option", new XAttribute("name", name)); tree.Root.Add(option);
        }
        foreach (var attribute in attributes)
        {
            if (attribute.Key.Length is < 1 or > 128 || attribute.Value.Length > 110000)
                throw new ArgumentException("Criterion attribute exceeds capacity.");
            XmlConvert.VerifyNCName(attribute.Key);
            // Пустые флаги означают удаление; анализатор использует наличие и непустые строки для прежних флагов лиц.
            option.SetAttributeValue(attribute.Key, attribute.Value.Length == 0 ? null : attribute.Value);
        }
        return Edited(tree);
    }
    /// <inheritdoc />
    public SearchEditorDocument Remove(string xml, int index)
    { var tree = Parse(xml); GetEditable(tree, index).Remove(); return Edited(tree); }
    /// <inheritdoc />
    public SearchEditorDocument Clear(string xml)
    {
        var tree = Parse(xml);
        foreach (var option in tree.Root!.Elements().Where(x => !IsFixed(x)).ToArray()) option.Remove();
        return Edited(tree);
    }
    /// <summary>Использует предварительные ограничения адаптера, но разбирает исходный текст, чтобы нормализация не перезаписала сохранённое намерение.</summary>
    private XDocument Parse(string xml)
    {
        if (!adapter.Normalize(xml).ParsedOptions) throw new ArgumentException("XML невалиден: исправьте структуру перед редактированием.");
        using var source = new StringReader(xml);
        using var reader = XmlReader.Create(source, new XmlReaderSettings
        { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 262144 });
        var tree = XDocument.Load(reader, LoadOptions.PreserveWhitespace);
        if (tree.Root!.Elements().Count() > 128) throw new ArgumentException("Редактор поддерживает не более 128 условий.");
        return tree;
    }
    /// <summary>Повторяет прежнее условие очистки; существующее постоянное ограничение нельзя изменить подставным индексом.</summary>
    private static bool IsFixed(XElement element) => string.Equals((string?)element.Attribute("fixed"), "true", StringComparison.OrdinalIgnoreCase);
    private static XElement GetEditable(XDocument tree, int index)
    {
        var option = index < 0 ? null : tree.Root!.Elements().ElementAtOrDefault(index);
        if (option is null || IsFixed(option)) throw new ArgumentException("Условие отсутствует или является фиксированным.");
        return option;
    }
    /// <summary>Отклоняет рост сериализованных данных до выдачи изменённого черновика.</summary>
    private static SearchEditorDocument Edited(XDocument tree)
    {
        string xml = tree.ToString(SaveOptions.DisableFormatting);
        if (xml.Length > 262144) throw new ArgumentException("XML превышает размер редактора.");
        return Snapshot(xml, tree);
    }
    private static SearchEditorDocument Snapshot(string xml, XDocument tree) => new(xml,
        tree.Root!.Elements().Select((option, index) => new SearchEditorOption(index, (string?)option.Attribute("name") ?? "",
            new ReadOnlyDictionary<string, string>(option.Attributes().ToDictionary(x => x.Name.ToString(), x => x.Value)), IsFixed(option))).ToArray())
        { RootAttributes = new ReadOnlyDictionary<string, string>(tree.Root.Attributes().ToDictionary(x => x.Name.ToString(), x => x.Value)) };
}
