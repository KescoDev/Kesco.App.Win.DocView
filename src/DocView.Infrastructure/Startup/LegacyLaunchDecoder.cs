using System.Collections.Immutable;
using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using DocView.Application;

namespace DocView.Infrastructure;

/// <summary>Ограниченное прежнее декодирование текста и XML. Файловая система, SQL, обратный вызов, печать и отправка здесь не выполняются.</summary>
public static class LegacyLaunchDecoder
{
    /// <summary>Сохраняет существующие признаки приложения отдельно от прежней строки запуска.</summary>
    public static LegacyLaunchRequest DecodeArguments(IReadOnlyList<string> arguments)
    {
        if (arguments.Count > 128 || arguments.Any(value => value is null || value.Length > 4096)) throw Bad("LaunchArgumentsLimit");
        var parts = new List<string>();
        for (int index = 0; index < arguments.Count; index++)
        {
            var value = arguments[index];
            if (value.StartsWith("--", StringComparison.Ordinal))
            {
                if (value.Equals("--demo-display-profile", StringComparison.OrdinalIgnoreCase) && index + 1 < arguments.Count) index++;
                continue;
            }
            parts.Add(value);
        }
        return Decode(string.Join(' ', parts));
    }

    /// <summary>Декодирует исходные ID/i/p и URI DocView, файловый префикс с фрагментами XML и все действующие XML-имена.</summary>
    public static LegacyLaunchRequest Decode(string sentence, Guid? requestId = null, DateTimeOffset? issuedAtUtc = null)
    {
        if (sentence is null || sentence.Length > LegacyLaunchRequest.MaximumCharacters || sentence.Contains('\0')) throw Bad("LaunchPayloadLimit");
        sentence = sentence.Trim(); var commands = new List<LegacyLaunchCommand>();
        if (sentence.Equals("/exit", StringComparison.OrdinalIgnoreCase)) commands.Add(new ExitLaunch());
        else
        {
            if (sentence.Equals("/tray", StringComparison.OrdinalIgnoreCase)) { commands.Add(new TrayLaunch()); sentence = ""; }
            else if (sentence.StartsWith("/tray ", StringComparison.OrdinalIgnoreCase)) { commands.Add(new TrayLaunch()); sentence = sentence[6..].Trim(); }
            int xml = sentence.IndexOf('<');
            if (xml != 0)
            {
                string text = (xml < 0 ? sentence : sentence[..xml]).Trim().Trim('"');
                if (text.Length > 0) commands.Add(DecodeText(text));
            }
            if (xml >= 0) DecodeXml(sentence[xml..], commands);
        }
        if (commands.Count == 0) commands.Add(new ActivateLaunch());
        var result = new LegacyLaunchRequest(requestId ?? Guid.NewGuid(), issuedAtUtc ?? DateTimeOffset.UtcNow, [.. commands]);
        result.Validate(); return result;
    }

    private static LegacyLaunchCommand DecodeText(string text)
    {
        // Не проверяем File.Exists/Directory.Exists при разборе; разрешение зафиксированного имени проверяет потребитель.
        if (Path.IsPathFullyQualified(text)) return new OpenFileLaunch(text);
        if (text.StartsWith("docview:", StringComparison.OrdinalIgnoreCase)) text = text[8..];
        try { text = Uri.UnescapeDataString(text.Replace('+', ' ')); } catch (UriFormatException) { throw Bad("LaunchTextInvalid"); }
        var attributes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in text.Split([' ', '&'], StringSplitOptions.RemoveEmptyEntries))
        {
            int separator = part.IndexOf('='); if (separator <= 0) throw Bad("LaunchTextInvalid");
            string name = part[..separator].ToLowerInvariant(); name = name == "i" ? "imageid" : name == "p" ? "page" : name;
            if (name is not ("id" or "imageid" or "page") || !attributes.TryAdd(name, part[(separator + 1)..])) throw Bad("LaunchTextInvalid");
        }
        return OpenDocument(new XElement("opendoc", attributes.Select(pair => new XAttribute(pair.Key, pair.Value))));
    }

    private static void DecodeXml(string xml, List<LegacyLaunchCommand> commands)
    {
        try
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null,
                MaxCharactersInDocument = LegacyLaunchRequest.MaximumCharacters + 13, MaxCharactersFromEntities = 0 };
            // Прежнее приложение принимает последовательность команд верхнего уровня, а не только один элемент документа.
            using var reader = XmlReader.Create(new StringReader("<root>" + xml.Replace("\\\"", "\"").Replace("\"\"\"", "&quot;") + "</root>"), settings);
            while (reader.Read()) if (reader.Depth > 32) throw Bad("LaunchXmlDepthLimit");
            using var second = XmlReader.Create(new StringReader("<root>" + xml.Replace("\\\"", "\"").Replace("\"\"\"", "&quot;") + "</root>"), settings);
            var root = XDocument.Load(second).Root!;
            if (root.Nodes().Any(node => node is XText text && !string.IsNullOrWhiteSpace(text.Value))) throw Bad("LaunchXmlInvalid");
            foreach (var element in root.Elements())
            {
                if (commands.Count >= LegacyLaunchRequest.MaximumCommands) throw Bad("LaunchCommandLimit");
                commands.Add(DecodeElement(element));
            }
        }
        catch (XmlException) { throw Bad("LaunchXmlInvalid"); }
    }

    private static LegacyLaunchCommand DecodeElement(XElement element)
    {
        if (element.Name.Namespace != XNamespace.None) throw Bad("LaunchCommandUnsupported");
        string name = element.Name.LocalName.ToLowerInvariant();
        return name switch
        {
            "tray" => Empty(element, new TrayLaunch()), "test" => Empty(element, new ActivateLaunch()), "exit" => Empty(element, new ExitLaunch()),
            "opendoc" => OpenDocument(element),
            "path" => Catalog(element),
            "search" => new SearchLaunch(SearchCriteria(element), Callback(element)),
            "sendmessage" => Message(element),
            "checksimilar" => Similar(element),
            "console" => Console(element),
            "printdocs" => Print(element),
            "senddocs" => SendDocs(element),
            _ => throw Bad("LaunchCommandUnsupported")
        };
    }

    private static LegacyLaunchCommand OpenDocument(XElement element)
    {
        Attributes(element, "id", "imageid", "page", "replicate", "newwindow", "cmd", "ids");
        if (element.Attribute("id") is null && element.Attribute("imageid") is null)
        {
            if (element.Attribute("cmd")?.Value.Equals("print", StringComparison.OrdinalIgnoreCase) == true)
                return new PrintDocumentsLaunch(Ids(element, "ids"));
            throw Bad("LaunchDocumentIdentityMissing");
        }
        int? id = Number(element, "id"), image = Number(element, "imageid");
        if (image is <= 0 && id is > 0) image = -2;
        int page = Number(element, "page") ?? 1; if (page == 0) page = 1;
        return new OpenDocumentLaunch(id, image, page, Bool(element, "newwindow", true), Bool(element, "replicate", false));
    }

    private static LegacyLaunchCommand Catalog(XElement element)
    { Attributes(element, "open"); return new OpenCatalogLaunch(Required(element, "open").ToUpperInvariant()); }
    private static LegacyLaunchCommand Message(XElement element)
    {
        Attributes(element, "id", "message", "empids", "opendoc", "checkall");
        return new ComposeMessageLaunch(Number(element, "id") ?? 0, element.Attribute("message")?.Value ?? "",
            Ids(element, "empids", allowEmpty: true), Bool(element, "opendoc", false), Bool(element, "checkall", false));
    }
    private static LegacyLaunchCommand Similar(XElement element)
    {
        Attributes(element, "type", "number", "date", "id", "wndHandle", "control", "callbackKey", "callbackUrl", "personids", "usepersonids", "return");
        DateOnly? date = null;
        if (element.Attribute("date") is { } attribute)
        {
            if (!DateOnly.TryParseExact(attribute.Value, "dd.MM.yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var value)) throw Bad("LaunchDateInvalid");
            date = value;
        }
        int mode=Number(element,"usepersonids")??0;
        if(mode is <0 or >2)throw Bad("LaunchSimilarityModeInvalid");
        return new CheckSimilarLaunch(Number(element, "type") ?? 0, element.Attribute("number")?.Value ?? "", date,
            Number(element, "id") ?? 0, Callback(element) ?? throw Bad("LaunchCallbackMissing"),
            Ids(element,"personids",allowEmpty:true),(byte)mode,Bool(element,"return",false));
    }
    private static LegacyLaunchCommand Console(XElement element)
    { Attributes(element, "stop"); return new ConsoleLaunch(element.Attribute("stop") is null); }
    private static LegacyLaunchCommand Print(XElement element)
    { Attributes(element, "ids"); return new PrintDocumentsLaunch(Ids(element, "ids")); }
    private static LegacyLaunchCommand SendDocs(XElement element)
    { Attributes(element, "ids", "filesize", "email"); return new LegacySendDocsLaunch(Ids(element, "ids"), Number(element, "filesize") ?? 0, element.Attribute("email")?.Value ?? ""); }
    private static T Empty<T>(XElement element, T command) where T : LegacyLaunchCommand { Attributes(element); return command; }
    private static void Attributes(XElement element, params string[] permitted)
    {
        if (element.HasElements || element.Attributes().Any(attribute => attribute.Name.Namespace != XNamespace.None || !permitted.Contains(attribute.Name.LocalName)) ||
            !string.IsNullOrWhiteSpace(element.Value)) throw Bad("LaunchAttributesUnsupported");
    }
    private static string Required(XElement element, string name) => element.Attribute(name)?.Value is { Length: > 0 } value ? value : throw Bad("LaunchAttributeMissing");
    private static int? Number(XElement element, string name)
    {
        if (element.Attribute(name) is not { } attribute) return null;
        return int.TryParse(attribute.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : throw Bad("LaunchNumberInvalid");
    }
    private static bool Bool(XElement element, string name, bool fallback)
    {
        if (element.Attribute(name) is not { } attribute) return fallback;
        if (attribute.Value is "0" or "1") return attribute.Value == "1";
        return bool.TryParse(attribute.Value, out bool value) ? value : throw Bad("LaunchBooleanInvalid");
    }
    private static ImmutableArray<int> Ids(XElement element, string name, bool allowEmpty = false)
    {
        string? value = element.Attribute(name)?.Value;
        if (allowEmpty && string.IsNullOrEmpty(value)) return [];
        if (string.IsNullOrEmpty(value)) throw Bad("LaunchIdentitiesInvalid");
        var ids = value.Split(',').Select(part => int.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) && id > 0 ? id : throw Bad("LaunchIdentitiesInvalid")).Distinct().ToImmutableArray();
        if (ids.Length > 10000) throw Bad("LaunchIdentitiesLimit"); return ids;
    }
    private static LaunchCallback? Callback(XElement element)
    {
        if (element.Attribute("wndHandle") is { } handle)
        {
            if (!long.TryParse(handle.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long value) || value <= 0) throw Bad("LaunchCallbackInvalid");
            return new(value, "", "", "");
        }
        if (element.Attribute("callbackKey") is null) return null;
        return new(null, Required(element, "control"), Required(element, "callbackKey"), Required(element, "callbackUrl"));
    }
    private static LegacyLaunchException Bad(string code) => new(code);

    // SearchOptionsHandler.GetXMLFromSearchElement (legacy631–709), without its parser-time SQL NormalizeS.
    // Existing search analysis/execution retains S/C flags and owns their authorized expansion.
    private static string SearchCriteria(XElement search)
    {
        string[] supported = ["options", "title", "search", "types", "_types", "persons", "_persons", "date", "_date", "выполнен", "wndHandle", "control", "callbackKey", "callbackUrl"];
        if (search.HasElements || !string.IsNullOrWhiteSpace(search.Value) || search.Attributes().Any(attribute => attribute.Name.Namespace != XNamespace.None ||
            !supported.Contains(attribute.Name.LocalName, StringComparer.OrdinalIgnoreCase))) throw Bad("LaunchSearchAttributesUnsupported");
        XElement options;
        string? encoded = search.Attribute("options")?.Value;
        if (string.IsNullOrWhiteSpace(encoded)) options = new("Options");
        else
        {
            try
            {
                using var reader = XmlReader.Create(new StringReader(encoded), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit,
                    XmlResolver = null, MaxCharactersInDocument = LegacyLaunchRequest.MaximumCharacters, MaxCharactersFromEntities = 0 });
                var document = XDocument.Load(reader); options = document.Root ?? throw Bad("LaunchSearchOptionsInvalid");
                if (options.Name != "Options" || options.Elements().Any(element => element.Name != "Option" || element.HasElements) ||
                    options.Nodes().OfType<XText>().Any(text => !string.IsNullOrWhiteSpace(text.Value))) throw Bad("LaunchSearchOptionsInvalid");
            }
            catch (XmlException) { throw Bad("LaunchSearchOptionsInvalid"); }
        }
        XElement Option(string name)
        {
            var matches = options.Elements("Option").Where(option => (string?)option.Attribute("name") == name).ToArray();
            if (matches.Length > 1) throw Bad("LaunchSearchDuplicateOption");
            if (matches.Length == 1) return matches[0];
            var created = new XElement("Option", new XAttribute("name", name)); options.Add(created); return created;
        }
        foreach (var attribute in search.Attributes())
        {
            string name = attribute.Name.LocalName.ToLowerInvariant(); string value = attribute.Value;
            switch (name)
            {
                case "выполнен": Option("Выполнен"); break;
                case "title": options.SetAttributeValue("title", value); break;
                case "search": Option("СтрокаПоиска").SetAttributeValue("value", value); break;
                case "types" or "_types":
                    var type = Option("ТипДокумента"); type.SetAttributeValue("value", value.Split(['A', 'a'])[0].ToUpperInvariant());
                    type.SetAttributeValue("fixed", name == "types" ? "true" : "false"); break;
                case "persons" or "_persons":
                    var person = Option("ЛицаКонтрагенты"); person.SetAttributeValue("value", value.Split(['A', 'a'])[0]);
                    person.SetAttributeValue("mode", value.Contains("A", StringComparison.OrdinalIgnoreCase) ? "and" : "or");
                    person.SetAttributeValue("fixed", name == "persons" ? "true" : "false"); break;
                case "date" or "_date":
                    var match = System.Text.RegularExpressions.Regex.Match(value, "^_?(\\d{8})(M?)(B?)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase,
                        TimeSpan.FromMilliseconds(100));
                    if (!match.Success || !DateOnly.TryParseExact(match.Groups[1].Value, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) throw Bad("LaunchSearchDateInvalid");
                    var dateOption = Option("Дата"); string formatted = date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
                    if (match.Groups[2].Length > 0) dateOption.SetAttributeValue("min", formatted);
                    else { dateOption.SetAttributeValue("max", formatted); if (match.Groups[3].Length == 0) dateOption.SetAttributeValue("min", formatted); }
                    dateOption.SetAttributeValue("fixed", name == "date" ? "true" : "false"); break;
            }
        }
        string result = options.ToString(SaveOptions.DisableFormatting);
        if (result.Length > LegacyLaunchRequest.MaximumCharacters) throw Bad("LaunchSearchOptionsLimit"); return result;
    }
}
