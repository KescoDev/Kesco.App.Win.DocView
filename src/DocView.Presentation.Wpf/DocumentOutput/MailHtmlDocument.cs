using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DocView.Domain;
using MimeKit.Text;

namespace DocView.Presentation.Wpf;

/// <summary>Bounded local HTML projection. Unsupported content fails before editing; no external resources are opened.</summary>
internal static class MailHtmlDocument
{
    private sealed record Markup(string Name, Dictionary<string, string> Attributes);
    private sealed class Node(string name, string? text = null)
    {
        internal string Name = name;
        internal string? Text = text;
        internal Dictionary<string, string> Attributes = new(StringComparer.OrdinalIgnoreCase);
        internal List<Node> Children = [];
    }
    private static readonly HashSet<string> blockNames = ["p", "div", "blockquote", "ul", "ol", "table"];
    private static readonly HashSet<string> names = ["html", "body", "p", "div", "blockquote", "ul", "ol", "li", "table", "thead", "tbody", "tfoot", "tr", "td", "th", "span", "font", "b", "strong", "i", "em", "u", "s", "strike", "a", "br", "img"];
    internal static FlowDocument Parse(string html, ImmutableArray<MailInlineResource> resources)
    {
        if (html is null || html.Length > 2 * 1024 * 1024 || !MailInlineResource.Validate(html, resources)) throw new InvalidDataException();
        var root = new Node("root"); var stack = new List<Node> { root }; int count = 0;
        using var reader = new StringReader(html);
        var tokenizer = new HtmlTokenizer(reader) { DecodeCharacterReferences = true };
        while (tokenizer.ReadNextToken(out var token))
        {
            if (++count > 50000) throw new InvalidDataException();
            if (token is HtmlTagToken tag)
            {
                string name = tag.Name.ToLowerInvariant();
                if (!names.Contains(name)) throw new InvalidDataException();
                if (tag.IsEndTag)
                { int index = stack.FindLastIndex(x => x.Name == name); if (index > 0) stack.RemoveRange(index, stack.Count - index); continue; }
                if (name is "html" or "body") { if (tag.Attributes.Count > 0) throw new InvalidDataException(); continue; }
                // Optional HTML cell/item end tags retain separate cells and list items.
                if (name is "p" or "li" or "tr" or "td" or "th")
                {
                    int index = stack.FindLastIndex(x => x.Name == name || (name is "td" or "th" && x.Name is "td" or "th"));
                    int boundary = stack.FindLastIndex(x => name switch
                    {
                        "li" => x.Name is "ul" or "ol",
                        "tr" => x.Name == "table",
                        "td" or "th" => x.Name == "tr",
                        _ => x.Name is "td" or "th" or "li" or "div" or "blockquote"
                    });
                    if (index > Math.Max(0, boundary)) stack.RemoveRange(index, stack.Count - index);
                }
                var node = new Node(name);
                foreach (var attribute in tag.Attributes)
                {
                    string key = attribute.Name.ToLowerInvariant();
                    if (key is not ("style" or "href" or "src" or "alt" or "title" or "colspan" or "rowspan" or "align" or "color" or "face" or "size" or "start" or "width" or "height")) throw new InvalidDataException();
                    if (!node.Attributes.TryAdd(key, attribute.Value ?? "")) throw new InvalidDataException();
                }
                stack[^1].Children.Add(node);
                if (name is not ("br" or "img")) { if (stack.Count >= 64) throw new InvalidDataException(); stack.Add(node); }
            }
            else if (token is HtmlDataToken data && data.Kind == HtmlTokenKind.Data)
                stack[^1].Children.Add(new("#text", Regex.Replace(data.Data, @"[\t\n\f\r ]+", " ")));
        }
        var document = new FlowDocument { PagePadding = new Thickness(4) };
        Blocks(root.Children, document.Blocks, resources);
        if (document.Blocks.Count == 0) document.Blocks.Add(new Paragraph());
        return document;
    }
    private static IEnumerable<Node> Children(Node node) => node.Children.Where(x => x.Name != "#text" || !string.IsNullOrWhiteSpace(x.Text));
    private static void Blocks(IEnumerable<Node> nodes, BlockCollection destination, ImmutableArray<MailInlineResource> resources)
    {
        Paragraph? paragraph = null;
        foreach (var node in nodes)
        {
            ValidateAttributes(node);
            if (!blockNames.Contains(node.Name))
            {
                if (paragraph is null && node.Name == "#text" && string.IsNullOrWhiteSpace(node.Text)) continue;
                if (paragraph is null) { paragraph = new(); destination.Add(paragraph); }
                paragraph.Inlines.Add(Inline(node, resources)); continue;
            }
            paragraph = null; Block block;
            if (node.Name is "ul" or "ol")
            {
                var list = new System.Windows.Documents.List { MarkerStyle = node.Name == "ol" ? TextMarkerStyle.Decimal : TextMarkerStyle.Disc };
                if (node.Attributes.TryGetValue("start", out var start)) list.StartIndex = Integer(start);
                foreach (var child in Children(node))
                {
                    if (child.Name != "li") throw new InvalidDataException();
                    var item = new ListItem(); Apply(child, item); Blocks(child.Children, item.Blocks, resources);
                    if (item.Blocks.Count == 0) item.Blocks.Add(new Paragraph()); list.ListItems.Add(item);
                }
                block = list;
            }
            else if (node.Name == "table")
            {
                var table = new Table { CellSpacing = 0 }; TableRowGroup? plainGroup = null;
                foreach (var section in Children(node))
                {
                    bool explicitGroup = section.Name is "thead" or "tbody" or "tfoot";
                    TableRowGroup group;
                    if (explicitGroup)
                    {
                        group = new TableRowGroup(); Apply(section, group); table.RowGroups.Add(group); plainGroup = null;
                    }
                    else
                    {
                        if (plainGroup is null) { plainGroup = new TableRowGroup(); table.RowGroups.Add(plainGroup); }
                        group = plainGroup;
                    }
                    foreach (var rowNode in explicitGroup ? Children(section) : new[] { section })
                    {
                        if (rowNode.Name != "tr") throw new InvalidDataException();
                        var row = new TableRow(); Apply(rowNode, row); group.Rows.Add(row);
                        foreach (var cellNode in Children(rowNode))
                        {
                            if (cellNode.Name is not ("td" or "th")) throw new InvalidDataException();
                            var cell = new TableCell { BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1), Padding = new Thickness(3) };
                            if (cellNode.Name == "th") cell.FontWeight = FontWeights.Bold;
                            if (cellNode.Attributes.TryGetValue("colspan", out var columns)) cell.ColumnSpan = Integer(columns);
                            if (cellNode.Attributes.TryGetValue("rowspan", out var rows)) cell.RowSpan = Integer(rows);
                            Apply(cellNode, cell); Blocks(cellNode.Children, cell.Blocks, resources);
                            if (cell.Blocks.Count == 0) cell.Blocks.Add(new Paragraph()); row.Cells.Add(cell);
                        }
                    }
                }
                block = table;
            }
            else if (node.Name == "p")
            {
                var text = new Paragraph();
                foreach (var child in node.Children) text.Inlines.Add(Inline(child, resources));
                block = text;
            }
            else
            { var section = new Section(); Blocks(node.Children, section.Blocks, resources); if (section.Blocks.Count == 0) section.Blocks.Add(new Paragraph()); block = section; }
            Apply(node, block); destination.Add(block);
        }
    }
    private static Inline Inline(Node node, ImmutableArray<MailInlineResource> resources)
    {
        ValidateAttributes(node);
        if (node.Name == "#text") return new Run(node.Text);
        if (node.Name == "br") return new LineBreak();
        if (blockNames.Contains(node.Name) || node.Name is "li" or "tr" or "td" or "th") throw new InvalidDataException();
        if (node.Name == "img")
        {
            if (!node.Attributes.TryGetValue("src", out var source) || !source.StartsWith("cid:", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException();
            var resource = resources.SingleOrDefault(x => x.ContentId == source[4..]) ?? throw new InvalidDataException();
            using var stream = new MemoryStream(resource.Bytes.ToArray(), false);
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
            if (decoder.Frames.Count != 1 || decoder.Frames[0].PixelWidth > 16384 || decoder.Frames[0].PixelHeight > 16384) throw new InvalidDataException();
            int widthLimit = Math.Min(2048, decoder.Frames[0].PixelWidth); stream.Position = 0;
            var bitmap = new BitmapImage(); bitmap.BeginInit(); bitmap.CacheOption = BitmapCacheOption.OnLoad; bitmap.StreamSource = stream; bitmap.DecodePixelWidth = widthLimit; bitmap.EndInit(); bitmap.Freeze();
            var image = new Image { Source = bitmap, Stretch = Stretch.Uniform, MaxWidth = 2048, MaxHeight = 2048, ToolTip = node.Attributes.GetValueOrDefault("alt", "") };
            if (node.Attributes.TryGetValue("width", out var width)) image.Width = Number(width, 2048);
            if (node.Attributes.TryGetValue("height", out var height)) image.Height = Number(height, 2048);
            return new InlineUIContainer(image) { Tag = new Markup("img", node.Attributes) };
        }
        Span span;
        if (node.Name == "a")
        {
            if (!node.Attributes.TryGetValue("href", out var href) || !Uri.TryCreate(href, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https" or "mailto")) throw new InvalidDataException();
            span = new Hyperlink { NavigateUri = uri };
        }
        else span = new Span();
        if (node.Name is "b" or "strong") span.FontWeight = FontWeights.Bold;
        if (node.Name is "i" or "em") span.FontStyle = FontStyles.Italic;
        if (node.Name == "u") span.TextDecorations = TextDecorations.Underline;
        if (node.Name is "s" or "strike") span.TextDecorations = TextDecorations.Strikethrough;
        foreach (var child in node.Children) span.Inlines.Add(Inline(child, resources)); Apply(node, span); return span;
    }
    private static void Apply(Node node, TextElement element)
    {
        ValidateAttributes(node);
        element.Tag = new Markup(node.Name, node.Attributes);
        var styles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (node.Attributes.TryGetValue("style", out var css)) foreach (var part in css.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        { int colon = part.IndexOf(':'); if (colon < 1) throw new InvalidDataException(); styles[part[..colon].Trim()] = part[(colon + 1)..].Trim(); }
        if (node.Attributes.TryGetValue("color", out var color)) styles.TryAdd("color", color);
        if (node.Attributes.TryGetValue("face", out var face)) styles.TryAdd("font-family", face);
        if (node.Attributes.TryGetValue("align", out var align)) styles.TryAdd("text-align", align);
        if (node.Attributes.TryGetValue("size", out var size))
        {
            int index = Integer(size); if (index > 7) throw new InvalidDataException();
            styles.TryAdd("font-size", new[] { "10px", "13px", "16px", "18px", "24px", "32px", "48px" }[index - 1]);
        }
        foreach (var style in styles)
        {
            string value = style.Value;
            switch (style.Key.ToLowerInvariant())
            {
                case "font-weight":
                    element.FontWeight = value == "bold" ? FontWeights.Bold : value == "normal" ? FontWeights.Normal :
                        int.TryParse(value, out int weight) && weight is >= 100 and <= 900 && weight % 100 == 0 ? FontWeight.FromOpenTypeWeight(weight) : throw new InvalidDataException(); break;
                case "font-style": element.FontStyle = value == "italic" ? FontStyles.Italic : value == "oblique" ? FontStyles.Oblique : value == "normal" ? FontStyles.Normal : throw new InvalidDataException(); break;
                case "font-family": element.FontFamily = new FontFamily(value.Trim('"', '\'')); break;
                case "font-size":
                    double fontSize = Number(value.Replace("px", "", StringComparison.OrdinalIgnoreCase).Replace("pt", "", StringComparison.OrdinalIgnoreCase), 256) * (value.EndsWith("pt", StringComparison.OrdinalIgnoreCase) ? 96d / 72 : 1);
                    if (fontSize > 256) throw new InvalidDataException(); element.FontSize = fontSize; break;
                case "color": element.Foreground = Brush(value); break;
                case "background-color": element.Background = Brush(value); break;
                case "text-decoration" when element is Span span: span.TextDecorations = value == "underline" ? TextDecorations.Underline : value == "line-through" ? TextDecorations.Strikethrough : value == "none" ? [] : throw new InvalidDataException(); break;
                case "text-align": element.SetValue(Block.TextAlignmentProperty, value.ToLowerInvariant() switch { "left" => TextAlignment.Left, "right" => TextAlignment.Right, "center" => TextAlignment.Center, "justify" => TextAlignment.Justify, _ => throw new InvalidDataException() }); break;
                default: throw new InvalidDataException();
            }
        }
        if (node.Attributes.ContainsKey("width") || node.Attributes.ContainsKey("height")) throw new InvalidDataException();
    }
    private static SolidColorBrush Brush(string value)
    {
        value = value.Trim();
        if (!value.StartsWith('#') && !value.All(char.IsAsciiLetter)) throw new InvalidDataException();
        if (value.StartsWith('#') && value.Length is 5 or 9) throw new InvalidDataException();
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
        if (brush.Color.A is not (0 or 255)) throw new InvalidDataException();
        brush.Freeze(); return brush;
    }
    private static void ValidateAttributes(Node node)
    {
        if (node.Name == "br" && node.Attributes.Count > 0) throw new InvalidDataException();
        foreach (string key in node.Attributes.Keys)
        {
            bool supported = key == "title" || key == "style" && node.Name != "img" || node.Name switch
            {
                "a" => key == "href",
                "img" => key is "src" or "alt" or "width" or "height",
                "font" => key is "face" or "size" or "color",
                "td" or "th" => key is "colspan" or "rowspan" or "align",
                "p" or "div" or "blockquote" => key == "align",
                "ol" => key == "start",
                _ => false
            };
            if (!supported) throw new InvalidDataException();
        }
    }
    private static double Number(string value, double maximum) => double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double n) && double.IsFinite(n) && n > 0 && n <= maximum ? n : throw new InvalidDataException();
    private static int Integer(string value) => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int n) && n is > 0 and <= 100 ? n : throw new InvalidDataException();

    internal static string Serialize(FlowDocument document)
    {
        var html = new StringBuilder("<html><body>");
        void Start(TextElement element, string fallback)
        {
            var markup = element.Tag as Markup; html.Append('<').Append(markup?.Name ?? fallback);
            if (markup is not null) foreach (var attribute in markup.Attributes)
                if (attribute.Key is not ("style" or "face" or "size" or "color" or "align")) html.Append(' ').Append(attribute.Key).Append("=\"").Append(WebUtility.HtmlEncode(attribute.Value)).Append('"');
            if (element is Hyperlink link && markup is null && link.NavigateUri is { } uri) html.Append(" href=\"").Append(WebUtility.HtmlEncode(uri.OriginalString)).Append('"');
            var css = new StringBuilder();
            void Style(DependencyProperty property, string key, Func<object, string> value)
            { if (element.ReadLocalValue(property) != DependencyProperty.UnsetValue) css.Append(key).Append(':').Append(value(element.GetValue(property))).Append(';'); }
            Style(TextElement.FontWeightProperty, "font-weight", x => ((FontWeight)x).ToOpenTypeWeight().ToString(CultureInfo.InvariantCulture));
            Style(TextElement.FontStyleProperty, "font-style", x => x.Equals(FontStyles.Italic) ? "italic" : x.Equals(FontStyles.Oblique) ? "oblique" : "normal");
            Style(TextElement.FontFamilyProperty, "font-family", x => ((FontFamily)x).Source);
            Style(TextElement.FontSizeProperty, "font-size", x => ((double)x).ToString(CultureInfo.InvariantCulture) + "px");
            static string ColorCss(object x) => x is SolidColorBrush brush ? brush.Color.A == 0 ? "transparent" : $"#{brush.Color.R:X2}{brush.Color.G:X2}{brush.Color.B:X2}" : throw new InvalidDataException();
            Style(TextElement.ForegroundProperty, "color", ColorCss); Style(TextElement.BackgroundProperty, "background-color", ColorCss);
            Style(Block.TextAlignmentProperty, "text-align", x => x.ToString()!.ToLowerInvariant());
            if (element is Inline inline && inline.ReadLocalValue(System.Windows.Documents.Inline.TextDecorationsProperty) != DependencyProperty.UnsetValue)
                css.Append("text-decoration:").Append(inline.TextDecorations is not { Count: > 0 } ? "none" : inline.TextDecorations.Contains(TextDecorations.Underline[0]) ? "underline" : "line-through").Append(';');
            if (css.Length > 0) html.Append(" style=\"").Append(WebUtility.HtmlEncode(css.ToString())).Append('"'); html.Append('>');
        }
        void End(TextElement e, string name) => html.Append("</").Append((e.Tag as Markup)?.Name ?? name).Append('>');
        void Inlines(IEnumerable<Inline> values)
        {
            foreach (var inline in values)
            {
                if (inline is LineBreak) { html.Append("<br>"); continue; }
                if (inline is InlineUIContainer image)
                {
                    if (image.Tag is not Markup { Name: "img" } markup) throw new InvalidDataException();
                    html.Append("<img"); foreach (var a in markup.Attributes) html.Append(' ').Append(a.Key).Append("=\"").Append(WebUtility.HtmlEncode(a.Value)).Append('"'); html.Append('>'); continue;
                }
                string fallback = inline is Hyperlink ? "a" : "span"; Start(inline, fallback);
                if (inline is Run run) html.Append(WebUtility.HtmlEncode(run.Text)); else if (inline is Span span) Inlines(span.Inlines);
                End(inline, fallback);
            }
        }
        void SerializeBlocks(IEnumerable<Block> values)
        {
            foreach (var block in values)
            {
                string name = block switch { Paragraph => "p", Section => "div", Table => "table", System.Windows.Documents.List l => l.MarkerStyle == TextMarkerStyle.Decimal ? "ol" : "ul", _ => throw new InvalidDataException() };
                Start(block, name);
                switch (block)
                {
                    case Paragraph p: Inlines(p.Inlines); break;
                    case Section s: SerializeBlocks(s.Blocks); break;
                    case System.Windows.Documents.List l: foreach (var item in l.ListItems) { Start(item, "li"); SerializeBlocks(item.Blocks); End(item, "li"); } break;
                    case Table t:
                        foreach (var group in t.RowGroups)
                        {
                            bool explicitGroup = group.Tag is Markup;
                            if (explicitGroup) Start(group, "tbody");
                            foreach (var row in group.Rows) { Start(row, "tr"); foreach (var cell in row.Cells) { Start(cell, "td"); SerializeBlocks(cell.Blocks); End(cell, "td"); } End(row, "tr"); }
                            if (explicitGroup) End(group, "tbody");
                        }
                        break;
                }
                End(block, name);
            }
        }
        SerializeBlocks(document.Blocks); return html.Append("</body></html>").ToString();
    }
}
