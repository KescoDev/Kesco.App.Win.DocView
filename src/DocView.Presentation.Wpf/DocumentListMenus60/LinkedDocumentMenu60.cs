using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Упорядочивает существующие действия связей и добавляет зафиксированные команды буфера обмена без загрузки дерева.</summary>
internal static class LinkedDocumentMenu60
{
    internal static void Complete(ContextMenu menu, int documentId, string caption, Func<bool> current,
        string? httpLink = null,
        IReadOnlyList<(string Caption, Func<bool> IsAvailable, Func<Task> OpenAsync)>? windows = null,
        Action<Exception>? reportError = null)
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
        if (httpLink is not null)
        {
            string html = DocumentClipboard60.HtmlLink(httpLink, caption);
            var link = new MenuItem { Header = "Копировать ссылку на документ" };
            AutomationProperties.SetAutomationId(link, "Links.CopyLink");
            link.Click += (_, _) => { if (current()) { var data = new DataObject(); data.SetText(httpLink); data.SetData(DataFormats.Html, html); Clipboard.SetDataObject(data, true); } };
            menu.Items.Add(link);
        }
        if (windows is not null)
        {
            existing.Remove("Links.OpenDocument");
            var open = new MenuItem { Header = "Открыть документ", IsEnabled = windows.Count > 0 };
            AutomationProperties.SetAutomationId(open, "Links.OpenDocument");
            foreach (var target in windows)
            {
                var item = new MenuItem { Header = target.Caption, IsEnabled = current() && target.IsAvailable() };
                item.Click += async (_, _) =>
                {
                    try { if (current() && target.IsAvailable()) await target.OpenAsync(); }
                    catch (Exception error) { reportError?.Invoke(error); }
                };
                open.Items.Add(item);
            }
            menu.Items.Add(open);
        }
        else if (existing.Remove("Links.OpenDocument", out var open)) menu.Items.Add(open);
        foreach (var item in existing.Values) menu.Items.Add(item);
    }
}
