using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows;
using System.Windows.Input;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private IReadOnlyList<string> lastFileMenuMissing60 = [];
    private DataGrid? observedFileGrid60;
    private long fileMenuRevision60;

    private bool TryExecuteExternalListShortcut60(Key key, ModifierKeys modifiers)
    {
        string? id = (key, modifiers) switch
        {
            (Key.F2, ModifierKeys.None) => "Save",
            (Key.F2, ModifierKeys.Control) => "SavePart",
            (Key.F6, ModifierKeys.None) => "Properties",
            (Key.W, ModifierKeys.Control) => "OpenWindow",
            _ => null
        };
        if (id is null) return false;
        var menu = new ContextMenu(); PopulateExternalFileMenu60(menu);
        var item = menu.Items.OfType<MenuItem>().FirstOrDefault(item => AutomationProperties.GetAutomationId(item) == "DocumentList60." + id);
        if (item?.IsEnabled == true)
        {
            if (item.Command is { } command) { if (command.CanExecute(item.CommandParameter)) command.Execute(item.CommandParameter); }
            else item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        }
        // Зафиксированное внешнее выделение не должно переходить к архивному маршруту Ctrl+W.
        return true;
    }

    /// <summary>Файловый владелец вызывает подключение после сохранения выбора столбцов. Архивное меню не заимствуется.</summary>
    private void PopulateExternalFileMenu60(ContextMenu menu)
    {
        if (externalFileList is null) return;
        if (!ReferenceEquals(observedFileGrid60, externalFileList))
        {
            observedFileGrid60 = externalFileList; fileMenuRevision60++;
            externalFileList.SelectionChanged += (_, _) => fileMenuRevision60++;
        }
        var list = externalFileList; long revision = fileMenuRevision60;
        var selected = externalFileList.SelectedItems.OfType<LocalFileNavigationNode>().ToArray();
        var folder = externalFolder;
        bool Current() => !closing && !externalOpening && revision == fileMenuRevision60 && ReferenceEquals(externalFileList, list) && ReferenceEquals(externalFolder, folder) &&
            selected.SequenceEqual(externalFileList.SelectedItems.OfType<LocalFileNavigationNode>());
        bool Active() => Current() && selected.Length == 1 && !selected[0].IsDirectory &&
            string.Equals(selected[0].FullPath, externalFilePath, StringComparison.OrdinalIgnoreCase);
        Dictionary<string, MenuItem> bindings = [];
        var ports = CaptureMenuConsumerPorts60();
        if (selected.Length > 0 && selected.All(row => !row.IsDirectory) && ports.OpenFiles is { } openFiles)
        {
            var paths = selected.Select(row => row.FullPath).ToArray();
            var item = new MenuItem { Header = "Открыть в новом окне", IsEnabled = Current() };
            item.Click += async (_, _) => await RunAsync(() => Current() ? openFiles(paths, Current) : Task.CompletedTask);
            bindings["OpenWindow"] = item;
        }
        if (selected.Length == 1 && !selected[0].IsDirectory && ports.FileProperties is { } properties)
        {
            string path = selected[0].FullPath;
            var item = new MenuItem { Header = "Свойства…", IsEnabled = Current() };
            item.Click += async (_, _) => await RunAsync(() => Current() ? properties(path, Current) : Task.CompletedTask);
            bindings["Properties"] = item;
        }
        if (shell.Commands.TryGetValue("Menu.Save", out var save))
            bindings["Save"] = LegacyListMenuBuilder60.Command("Сохранить…", save, Active, "Menu.Save");
        if (externalEditorSurface is { } surface)
        {
            var commands = surface.CaptureListMenuCommands60();
            foreach (var (key, id, caption) in new[] {
                ("SavePart", "Editor.Menu.SavePart", "Сохранить отдельные страницы…"),
                ("SaveSelected", "Editor.Menu.SaveFragment", "Сохранить выделенное…") })
                if (commands.TryGetValue(id, out var command)) bindings[key] = LegacyListMenuBuilder60.Command(caption, command, Active, "Menu.Save");
        }
        var refresh = new MenuItem { Header = "Обновить", IsEnabled = Current() && !externalFolderPaging };
        AutomationProperties.SetAutomationId(refresh, "External.Files.Refresh");
        refresh.Click += async (_, _) => await RunAsync(() => Current() ? RefreshExternalDirectoryAsync() : Task.CompletedTask);
        bindings["Refresh"] = refresh;
        var kind = externalFolderKind == IncomingFolderKind.Scanner ? LegacyListMenuKind60.Scanner : LegacyListMenuKind60.DiskImages;
        // Каталог файловой системы имеет команды навигации, но не идентификатор документа для сохранения и свойств.
        int count = selected.Any(row => row.IsDirectory) ? 0 : selected.Length;
        if (menu.Items.Count > 0) menu.Items.Add(new Separator());
        lastFileMenuMissing60 = LegacyListMenuBuilder60.Populate(menu, new(kind, count), key => bindings.GetValueOrDefault(key));
        while (menu.Items.Count > 0 && menu.Items[^1] is Separator) menu.Items.RemoveAt(menu.Items.Count - 1);
    }
}
