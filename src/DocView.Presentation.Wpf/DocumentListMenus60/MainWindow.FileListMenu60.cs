using System.Windows.Automation;
using System.Windows.Controls;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private IReadOnlyList<string> lastFileMenuMissing60 = [];

    /// <summary>A-owned file host calls this hook after retaining its column choices. No archive menu is borrowed.</summary>
    private void PopulateExternalFileMenu60(ContextMenu menu)
    {
        if (externalFileList is null) return;
        var selected = externalFileList.SelectedItems.OfType<LocalFileNavigationNode>().ToArray();
        var folder = externalFolder;
        bool Current() => !closing && !externalOpening && ReferenceEquals(externalFolder, folder) &&
            selected.SequenceEqual(externalFileList.SelectedItems.OfType<LocalFileNavigationNode>());
        bool Active() => Current() && selected.Length == 1 && !selected[0].IsDirectory &&
            string.Equals(selected[0].FullPath, externalFilePath, StringComparison.OrdinalIgnoreCase);
        Dictionary<string, MenuItem> bindings = [];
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
        // A filesystem directory has navigation commands, not a document Save/Properties identity.
        int count = selected.Any(row => row.IsDirectory) ? 0 : selected.Length;
        if (menu.Items.Count > 0) menu.Items.Add(new Separator());
        lastFileMenuMissing60 = LegacyListMenuBuilder60.Populate(menu, new(kind, count), key => bindings.GetValueOrDefault(key));
        while (menu.Items.Count > 0 && menu.Items[^1] is Separator) menu.Items.RemoveAt(menu.Items.Count - 1);
    }
}
