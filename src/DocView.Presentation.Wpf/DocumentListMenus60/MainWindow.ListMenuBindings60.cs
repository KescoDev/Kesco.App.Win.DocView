using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Controls.Primitives;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private IReadOnlyList<string> lastDocumentMenuMissing60 = [];
    private long documentMenuRevision60;

    /// <summary>Те же зафиксированные команды строк для клавиатуры; текстовые элементы сохраняют системные правила буфера обмена.</summary>
    private bool TryExecuteDocumentListShortcut60(Key key, ModifierKeys modifiers)
    {
        if (Keyboard.FocusedElement is TextBoxBase or PasswordBox) return false;
        if (externalFileList?.IsKeyboardFocusWithin == true) return TryExecuteExternalListShortcut60(key, modifiers);
        if (!documents.IsKeyboardFocusWithin || Keyboard.FocusedElement is TextBoxBase or PasswordBox) return false;
        string? commandKey = (key, modifiers) switch
        {
            (Key.C, ModifierKeys.Control) => "CopyId",
            (Key.F2, ModifierKeys.Control) => "SavePart",
            (Key.F6, ModifierKeys.None) => "Properties",
            (Key.W, ModifierKeys.Control) => "OpenWindow",
            (Key.Delete, ModifierKeys.None) => "EndWork",
            _ => null
        };
        if (commandKey is null) return false;
        var bindings = CaptureDocumentMenuBindings60(out var current);
        if (commandKey == "OpenWindow" && documents.SelectedItems.Count == 1 && documentWindowFactory is not null &&
            shell.Commands.TryGetValue("Menu.NewWindow", out var open))
            bindings[commandKey] = LegacyListMenuBuilder60.Command("Открыть в новом окне", open, current);
        if (!bindings.TryGetValue(commandKey, out var item)) return false;
        if (item.IsEnabled && current())
        {
            if (item.Command is { } command) { if (command.CanExecute(item.CommandParameter)) command.Execute(item.CommandParameter); }
            else item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        }
        return true;
    }

    private Dictionary<string, MenuItem> CaptureDocumentMenuBindings60(out Func<bool> current)
    {
        var origin = workspace.ReadContext;
        long revision = documentMenuRevision60;
        var rows = documents.SelectedItems.OfType<ArchiveDocumentRow>().ToArray();
        var ids = workspace.CaptureMessageSelection();
        bool Current() => !closing && revision == documentMenuRevision60 && !workspace.IsBusy && !workspace.IsPreparingNavigation &&
            workspace.ReadContext == origin && rows.SequenceEqual(documents.SelectedItems.OfType<ArchiveDocumentRow>()) &&
            ids.SequenceEqual(workspace.CaptureMessageSelection());
        current = Current;
        Dictionary<string, MenuItem> bindings = [];
        var ports = CaptureMenuConsumerPorts60();
        void Borrow(string key, string caption, string id)
        {
            if (shell.Commands.TryGetValue(id, out var command))
                bindings[key] = LegacyListMenuBuilder60.Command(caption, command, Current, id);
        }
        Borrow("ScannerAdd", "Сканировать изображение текущего документа…", "Menu.ScannerAdd");
        Borrow("AddImage", "Добавить новое изображение текущего документа…", "Menu.NativeRendition");
        // Menu.ChildForm — существующий процесс договоров и фрагментов. Прежнее
        // типизированное меню дочерних элементов и полей имеет другой смысл и требует отдельного порта.
        Borrow("AddForm", "Добавить эл. форму текущему документу…", "Menu.AddForm");
        Borrow("SendMessage", "Отправить сообщение…", "Archive.SendMessage");
        Borrow("WorkPlaces", "Размещение в рабочих папках…", rows.Length == 1 ? "Archive.WorkPlaces" : "Archive.EditWork");
        Borrow("EndWork", "Завершить работу с документом", "Archive.EndWork");
        if (rows.Length > 0 && ports.EndWork is { } endWork)
        {
            var capturedIds = rows.Select(row => row.DocumentId).ToArray();
            bool admitted = rows.Length == 1 ? ports.WorkMembership?.Invoke(rows[0].DocumentId) == true : workspace.IsWork;
            var item = new MenuItem { Header = "Завершить работу с документом", IsEnabled = admitted && Current() };
            item.Click += async (_, _) => await RunAsync(() => item.IsEnabled && Current() ? endWork(capturedIds, Current) : Task.CompletedTask);
            bindings["EndWork"] = item;
        }
        Borrow("DeleteDocument", "Удалить из архива", "Menu.NativeDocumentDelete");
        Borrow("Properties", "Свойства…", "Menu.Properties");
        Borrow("Refresh", "Обновить", "Menu.Refresh");
        // Существующее окно размещения поддерживает один точный архивный идентификатор. Размещение нескольких документов
        // вне рабочих папок требует дополнительного порта Application; его нельзя перенаправлять на одну строку.
        if (rows.Length == 1) Borrow("AddToWork", "Добавить в работу…", "Archive.WorkPlaces");
        if (rows.Length > 0 && ports.PlaceInWork is { } placement)
        {
            var capturedIds = rows.Select(row => row.DocumentId).ToArray();
            var item = new MenuItem { Header = "Добавить в работу…", IsEnabled = Current() };
            item.Click += async (_, _) => await RunAsync(() => Current() ? placement(capturedIds, Current) : Task.CompletedTask);
            bindings["AddToWork"] = item;
        }
        if (rows.Length > 0)
        {
            string codes = DocumentClipboard60.Codes(rows.Select(row => row.DocumentId).ToArray());
            var copy = new MenuItem { Header = "Копировать код документа" };
            AutomationProperties.SetAutomationId(copy, "DocumentList60.CopyId");
            copy.Click += async (_, _) => await RunAsync(() => { if (Current()) Clipboard.SetText(codes); return Task.CompletedTask; });
            bindings["CopyId"] = copy;
        }
        var surface = FindEditorSurface60(contentSurface);
        if (surface is not null)
        {
            var editorCommands = surface.CaptureListMenuCommands60();
            foreach (var (key, id, caption) in new[] {
                ("SavePart", "Editor.Menu.SavePart", "Сохранить отдельные страницы…"),
                ("SaveSelected", "Editor.Menu.SaveFragment", "Сохранить выделенное…") })
                if (editorCommands.TryGetValue(id, out var command))
                    bindings[key] = LegacyListMenuBuilder60.Command(caption, command, Current, "Menu.Save");
        }
        if (rows.Length == 1)
        {
            var row = rows[0];
            MenuItem Copy(string caption, string automationId, Func<string> text)
            {
                var item = new MenuItem { Header = caption };
                AutomationProperties.SetAutomationId(item, automationId);
                item.Click += async (_, _) => await RunAsync(() =>
                {
                    if (Current()) Clipboard.SetText(text());
                    return Task.CompletedTask;
                });
                return item;
            }
            bindings["CopyId"] = Copy("Копировать код документа", "DocumentList60.CopyId", () => row.DocumentId.ToString(CultureInfo.InvariantCulture));
            bindings["CopyName"] = Copy("Копировать название документа", "DocumentList60.CopyName", () => DocumentCaptionFormatter.Standard(
                new DocumentCaptionData(row.DocumentId, row.Title, row.TypeName, row.Number, row.DocumentDate, row.Description)));
            if (ports.HttpLink?.Invoke(row.DocumentId) is { } address)
            {
                string caption = DocumentCaptionFormatter.Standard(new DocumentCaptionData(row.DocumentId, row.Title, row.TypeName, row.Number, row.DocumentDate, row.Description));
                string html = DocumentClipboard60.HtmlLink(address, caption);
                var link = new MenuItem { Header = "Копировать ссылку на документ" };
                link.Click += async (_, _) => await RunAsync(() =>
                {
                    if (Current()) { var data = new DataObject(); data.SetText(address); data.SetData(DataFormats.Html, html); Clipboard.SetDataObject(data, true); }
                    return Task.CompletedTask;
                });
                bindings["CopyLink"] = link;
            }
        }
        if (rows.Length > 1 && documentWindowFactory is not null && origin is not null)
        {
            var item = new MenuItem { Header = "Открыть в новом окне" };
            item.Click += async (_, _) => await RunAsync(async () =>
            {
                foreach (var row in rows)
                {
                    if (!Current()) return;
                    await OpenDocumentAsync(origin, row.DocumentId);
                }
            });
            bindings["OpenWindow"] = item;
        }
        AddTypedFormMenuBindings60(bindings, rows, Current);
        return bindings;
    }

    private static DocumentEditorSurface? FindEditorSurface60(DependencyObject? root)
    {
        if (root is null) return null;
        if (root is DocumentEditorSurface surface) return surface;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            if (FindEditorSurface60(VisualTreeHelper.GetChild(root, i)) is { } found) return found;
        return null;
    }
}
