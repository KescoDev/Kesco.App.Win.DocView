using System.Net;
using System.Text;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using MimeKit.Text;

namespace DocView.Presentation.Wpf;

/// <summary>Passive WPF formatted body editor; only an encoded HTML document crosses the mail contract.</summary>
internal sealed class MailRichTextEditor : DockPanel
{
    private readonly RichTextBox input = new() { AcceptsTab = true, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    internal MailRichTextEditor(string html, Action<string> changed)
    {
        var tools = new ToolBar { Padding = new Thickness(0), BorderThickness = new Thickness(0) };
        foreach (var (caption, id, command) in new[] { ("Жирный", "B15.Format.b", EditingCommands.ToggleBold), ("Курсив", "B15.Format.i", EditingCommands.ToggleItalic), ("Подчёркнутый", "B15.Format.u", EditingCommands.ToggleUnderline) })
        {
            var button = new Button { Content = CommandIcons.Content(id, caption, true), ToolTip = caption, Command = command, CommandTarget = input, Padding = new Thickness(3), MinWidth = 25, MinHeight = 23 };
            System.Windows.Automation.AutomationProperties.SetAutomationId(button, id);
            System.Windows.Automation.AutomationProperties.SetName(button, caption); tools.Items.Add(button);
        }
        SetDock(tools, Dock.Top); Children.Add(tools); Children.Add(input);
        System.Windows.Automation.AutomationProperties.SetAutomationId(input, "B15.Body");
        System.Windows.Automation.AutomationProperties.SetName(input, "Текст письма");
        input.Document = FromHtml(html);
        DataObject.AddPastingHandler(input, (_, args) =>
        {
            // Clipboard RTF/XamlPackage may hide embedded media without a Bitmap format.
            // Admit its text explicitly so every visible pasted character is representable.
            if (args.DataObject.GetDataPresent(DataFormats.UnicodeText)) args.FormatToApply = DataFormats.UnicodeText;
            else if (args.DataObject.GetDataPresent(DataFormats.Text)) args.FormatToApply = DataFormats.Text;
            else args.CancelCommand();
        });
        input.TextChanged += (_, _) => changed(ToHtml(input.Document));
    }
    private static FlowDocument FromHtml(string html)
    {
        var document = new FlowDocument { PagePadding = new Thickness(4) };
        if (string.IsNullOrEmpty(html)) { document.Blocks.Add(new Paragraph()); return document; }
        using var reader = new StringReader(html);
        var tokenizer = new HtmlTokenizer(reader) { DecodeCharacterReferences = true };
        var paragraph = new Paragraph(); document.Blocks.Add(paragraph);
        var formatting = new List<string>(); string? hidden = null; Uri? activeLink = null;
        while (tokenizer.ReadNextToken(out var token))
        {
            if (token is HtmlTagToken tag)
            {
                string name = tag.Name.ToLowerInvariant();
                if (hidden is not null) { if (tag.IsEndTag && name == hidden) hidden = null; continue; }
                if (name is "script" or "style" or "iframe" or "object" or "head") { if (!tag.IsEndTag) hidden = name; continue; }
                if (name == "br" && !tag.IsEndTag) { paragraph.Inlines.Add(new LineBreak()); continue; }
                if (name == "a")
                {
                    if (tag.IsEndTag) activeLink = null;
                    else
                    {
                        var href = tag.Attributes.FirstOrDefault(x => x.Name.Equals("href", StringComparison.OrdinalIgnoreCase))?.Value;
                        activeLink = Uri.TryCreate(href, UriKind.Absolute, out var address) && address.Scheme is "http" or "https" or "mailto" ? address : null;
                    }
                    continue;
                }
                if (name is "p" or "div" or "li")
                {
                    if (paragraph.Inlines.Count > 0) { paragraph = new Paragraph(); document.Blocks.Add(paragraph); }
                    continue;
                }
                if (name is "b" or "strong" or "i" or "em" or "u")
                {
                    if (tag.IsEndTag) { int index = formatting.LastIndexOf(name); if (index >= 0) formatting.RemoveRange(index, formatting.Count - index); }
                    else formatting.Add(name);
                }
            }
            else if (hidden is null && token is HtmlDataToken data && data.Kind == HtmlTokenKind.Data)
            {
                var run = new Run(data.Data);
                if (formatting.Any(x => x is "b" or "strong")) run.FontWeight = FontWeights.Bold;
                if (formatting.Any(x => x is "i" or "em")) run.FontStyle = FontStyles.Italic;
                if (formatting.Contains("u")) run.TextDecorations = TextDecorations.Underline;
                if (activeLink is not null) paragraph.Inlines.Add(new Hyperlink(run) { NavigateUri = activeLink });
                else paragraph.Inlines.Add(run);
            }
        }
        return document;
    }
    internal static string ToHtml(FlowDocument document)
    {
        var html = new StringBuilder("<html><body>");
        void Inlines(IEnumerable<Inline> values)
        {
            foreach (var inline in values)
            {
                if (inline is LineBreak) { html.Append("<br />"); continue; }
                bool bold = inline.FontWeight == FontWeights.Bold, italic = inline.FontStyle == FontStyles.Italic;
                bool underline = inline.TextDecorations?.Contains(TextDecorations.Underline[0]) == true;
                if (bold) html.Append("<b>"); if (italic) html.Append("<i>"); if (underline) html.Append("<u>");
                if (inline is Run run) html.Append(WebUtility.HtmlEncode(run.Text));
                else if (inline is Hyperlink link)
                {
                    string? href = link.NavigateUri?.OriginalString;
                    if (href is not null) html.Append("<a href=\"").Append(WebUtility.HtmlEncode(href)).Append("\">");
                    Inlines(link.Inlines); if (href is not null) html.Append("</a>");
                }
                else if (inline is Span span) Inlines(span.Inlines);
                else if (inline is InlineUIContainer) html.Append("[Изображение]");
                if (underline) html.Append("</u>"); if (italic) html.Append("</i>"); if (bold) html.Append("</b>");
            }
        }
        void Blocks(IEnumerable<Block> blocks)
        {
            foreach (var block in blocks)
                switch (block)
                {
                    case Paragraph paragraph: html.Append("<p>"); Inlines(paragraph.Inlines); html.Append("</p>"); break;
                    case Section section: Blocks(section.Blocks); break;
                    case System.Windows.Documents.List list:
                        bool ordered = list.MarkerStyle is TextMarkerStyle.Decimal or TextMarkerStyle.LowerLatin or TextMarkerStyle.UpperLatin or TextMarkerStyle.LowerRoman or TextMarkerStyle.UpperRoman;
                        html.Append(ordered ? "<ol>" : "<ul>");
                        foreach (var item in list.ListItems) { html.Append("<li>"); Blocks(item.Blocks); html.Append("</li>"); }
                        html.Append(ordered ? "</ol>" : "</ul>"); break;
                    case Table table:
                        html.Append("<table>");
                        foreach (var group in table.RowGroups) foreach (var row in group.Rows)
                        { html.Append("<tr>"); foreach (var cell in row.Cells) { html.Append("<td>"); Blocks(cell.Blocks); html.Append("</td>"); } html.Append("</tr>"); }
                        html.Append("</table>"); break;
                    case BlockUIContainer: html.Append("<p>[Изображение]</p>"); break;
                }
        }
        Blocks(document.Blocks);
        return html.Append("</body></html>").ToString();
    }
}
