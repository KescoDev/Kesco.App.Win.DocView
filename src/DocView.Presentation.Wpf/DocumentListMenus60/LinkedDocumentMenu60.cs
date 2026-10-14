using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace DocView.Presentation.Wpf;

/// <summary>Orders existing link actions and adds captured clipboard commands without loading the tree.</summary>
internal static class LinkedDocumentMenu60
{
    internal static void Complete(ContextMenu menu, int documentId, string caption, Func<bool> current)
    {
        var existing = menu.Items.OfType<MenuItem>().ToDictionary(AutomationProperties.GetAutomationId);
        menu.Items.Clear();
        foreach (string key in new[] { "Links.MoveUp", "Links.MoveDown", "Links.Delete" })
            if (existing.Remove(key, out var item)) menu.Items.Add(item);
        void Copy(string label, string id, string text)
        {
            var item = new MenuItem { Header = label };
            AutomationProperties.SetAutomationId(item, id);
            DesktopLanguagePresentation.Mark(item, HeaderedItemsControl.HeaderProperty);
            item.Click += (_, _) => { if (current()) Clipboard.SetText(text); };
            menu.Items.Add(item);
        }
        Copy("Копировать код документа", "Links.CopyId", documentId.ToString(CultureInfo.InvariantCulture));
        Copy("Копировать название документа", "Links.CopyName", caption);
        // HTTP link resolution and the legacy list of open target windows require host ports.
        if (existing.Remove("Links.OpenDocument", out var open)) menu.Items.Add(open);
        foreach (var item in existing.Values) menu.Items.Add(item);
    }
}
