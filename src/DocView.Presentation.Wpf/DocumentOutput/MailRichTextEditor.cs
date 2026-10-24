using System.Collections.Immutable;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using DocView.Domain;

namespace DocView.Presentation.Wpf;

/// <summary>Local formatted body editor that preserves supported HTML and CID resources, refusing lossy edits explicitly.</summary>
internal sealed class MailRichTextEditor : DockPanel
{
    private readonly RichTextBox input = new() { AcceptsTab = true, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    internal MailRichTextEditor(string html, Action<string> changed) : this(html, changed, []) { }
    internal MailRichTextEditor(string html, Action<string> changed, ImmutableArray<MailInlineResource> resources)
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
        try { input.Document = MailHtmlDocument.Parse(html, resources.IsDefault ? [] : resources); }
        catch (Exception error) when (error is InvalidDataException or FormatException or ArgumentException or NotSupportedException or OverflowException)
        {
            input.IsReadOnly = true; input.Visibility = Visibility.Collapsed; tools.IsEnabled = false;
            var explanation = new TextBlock { Text = "Это письмо содержит оформление или встроенные изображения, которые редактор не может сохранить при изменении. Редактирование отключено; исходное содержимое сохранено без преобразования.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(6) };
            System.Windows.Automation.AutomationProperties.SetAutomationId(explanation, "Mail.Body.Unsupported");
            Children.Add(explanation); return;
        }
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
    internal static string ToHtml(FlowDocument document) => MailHtmlDocument.Serialize(document);
}
