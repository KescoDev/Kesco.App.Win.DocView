using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Xsl;

namespace DocView.Infrastructure;

/// <summary>Applies the original embedded Kesco.Lib.Win.Log Letter.xslt to already sanitized common-engine diagnostics.</summary>
/// <remarks>Trusted static stylesheet only, no document(), script or external resolver. This is shared presentation
/// for every project category, not another collector/transport. Error, Info/Node and Exceptions/Ex/Node preserve
/// the legacy layout; source messages, SQL text, paths, credentials and personal/environment inventory are omitted.</remarks>
internal static class LegacyErrorEmailFormatter
{
    private static readonly Lazy<XslCompiledTransform> Template = new(Load);
    internal static string Subject(ErrorEmailReport report)
    {
        string prefix = report.Level == Microsoft.Extensions.Logging.LogLevel.Critical ? "*Critical* " : "Error ";
        string subject = prefix + "[DocView]" + report.Category + ":" + report.Template;
        subject = subject.Replace('\r', ' ').Replace('\n', ' ');
        subject = string.Concat(subject.Select(character => char.IsControl(character) ? ' ' : character));
        return subject.Length <= 254 ? subject : subject[..254];
    }
    internal static string Format(ErrorEmailReport report)
    {
        var info = new XElement("Info", new XAttribute("message", report.Template),
            new XAttribute("type", report.Exceptions.FirstOrDefault()?.Type ?? report.Category));
        info.Add(Node("ReportId", "Идентификатор отчёта", report.ReportId.ToString()),
            Node("Date", "Время UTC", report.TimestampUtc.ToString("O", CultureInfo.InvariantCulture)),
            Node("Component", "Компонент", report.Category), Node("Priority", "Приоритет", report.Level.ToString()),
            Node("EventId", "Код события", report.EventId.ToString(CultureInfo.InvariantCulture)));
        foreach (var pair in report.Context) info.Add(Node(pair.Key, pair.Key, pair.Value));
        var exceptions = new XElement("Exceptions");
        foreach (var error in report.Exceptions)
            exceptions.Add(new XElement("Ex", Node("Type", "Тип исключения", error.Type),
                Node("HResult", "Код ошибки", "0x" + error.HResult.ToString("X8", CultureInfo.InvariantCulture)),
                Node("Trace", "Стек вызовов", error.Stack, code: true)));
        if (!report.Exceptions.Any()) exceptions.Add(new XElement("Ex", Node("Trace", "Стек вызовов", report.FullStack, code: true)));
        var document = new XDocument(new XElement("Error", info, exceptions));
        var html = new StringBuilder();
        using var writer = XmlWriter.Create(html, Template.Value.OutputSettings);
        using var reader = document.CreateReader();
        Template.Value.Transform(reader, null, writer); writer.Flush(); return html.ToString();
    }
    private static XElement Node(string id, string name, string value, bool code = false) => new("Node",
        new XAttribute("id", id), new XAttribute("name", name), new XAttribute("value", value), code ? new XAttribute("code", "1") : null);
    private static XslCompiledTransform Load()
    {
        using var resource = typeof(LegacyErrorEmailFormatter).Assembly.GetManifestResourceStream("DocView.LegacyErrorLetter.xslt") ??
            throw new InvalidOperationException("Legacy error letter unavailable.");
        using var reader = XmlReader.Create(resource, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        var result = new XslCompiledTransform(); result.Load(reader, new XsltSettings(false, false), null); return result;
    }
}
