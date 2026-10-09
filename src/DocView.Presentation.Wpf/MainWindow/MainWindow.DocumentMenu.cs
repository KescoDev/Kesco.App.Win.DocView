using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private DocumentPeopleViewModel? documentPeople;
    /// <summary>Reproduces DocGrid's read-mark and person-folder context commands using captured current-page identities.</summary>
    /// <remarks>Person names load only when that submenu opens. Dismissal cancels/drains its owned read slot;
    /// commands recheck the source context after every await. No global directory is substituted for document persons.</remarks>
    private void WireDocumentContextMenu()
    {
        var menu = new ContextMenu(); documents.ContextMenu = menu;
        menu.Closed += async (_, _) => { var owned = documentPeople; documentPeople = null; if (owned is not null) await owned.DisposeAsync(); };
        documents.ContextMenuOpening += (_, args) =>
        {
            menu.Items.Clear(); if (closing || workspace.IsBusy || catalogDialog is not null || workWindow is not null) { args.Handled = true; return; }
            if (CanMarkMessages)
            {
                var read = new MenuItem { Header = shell.ReadToggleCaption };
                AutomationProperties.SetAutomationId(read, "Archive.MarkRead"); read.Click += async (_, _) => await RunAsync(() => MarkMessagesAsync(false)); menu.Items.Add(read);
            }
            if (documents.SelectedItems.Count == 1 && documents.SelectedItem is ArchiveDocumentRow row && workspace.ReadContext is { } context)
            {
                if (documentWindowFactory is not null)
                {
                    var open = new MenuItem { Header = "Открыть в новом окне (Ctrl+W)" }; AutomationProperties.SetAutomationId(open, "Document.OpenWindow");
                    open.Click += async (_, _) => await RunAsync(() => OpenDocumentAsync(context, row.DocumentId)); menu.Items.Add(open);
                }
                if (workspace.IsSearch && workspace.Search is { CanRemove: true } search)
                {
                    var remove = new MenuItem { Header = "Удалить из найденных" }; AutomationProperties.SetAutomationId(remove, "Found.Remove");
                    remove.Click += async (_, _) => await RunAsync(() => workspace.ReadContext == context && ReferenceEquals(documents.SelectedItem, row)
                        ? workspace.RemoveFoundAsync(row.DocumentId) : Task.CompletedTask); menu.Items.Add(remove);
                }
                if (propertiesWindowFactory is not null)
                {
                    // Menu construction already owns this command. Rebuilt context menus borrow it rather than
                    // registering another lifetime owner with the same key on every right-click.
                    var properties = new MenuItem { Header = "Свойства…", Command = shell.Commands["Menu.Properties"], Icon = CommandIcons.Create("Menu.Properties") };
                    AutomationProperties.SetAutomationId(properties, "Document.Properties"); menu.Items.Add(properties);
                }
                var personMenu = new MenuItem { Header = "Перейти к папке…" }; AutomationProperties.SetAutomationId(personMenu, "Catalog.PersonFolder"); menu.Items.Add(personMenu);
                personMenu.Items.Add(new MenuItem { Header = "Загрузка…", IsEnabled = false });
                personMenu.SubmenuOpened += async (_, _) => await RunAsync(async () =>
                {
                    if (documentPeople is not null) return;
                    var people = workspace.Catalog.CreatePeopleViewModel(context, row.DocumentId); documentPeople = people;
                    void Populate()
                    {
                        if (closing || !ReferenceEquals(documentPeople, people) || workspace.ReadContext != context || !ReferenceEquals(documents.SelectedItem, row)) return;
                        personMenu.Items.Clear();
                        if (people.IsBusy) { personMenu.Items.Add(new MenuItem { Header = "Загрузка…", IsEnabled = false }); return; }
                        bool single = people.Offset == 0 && !people.HasMore && people.Items.Count == 1;
                        foreach (var entry in people.Items.Where(x => single || x.Id != workspace.Catalog.Preferences?.CurrentOrganizationId))
                        {
                            var item = new MenuItem { Header = entry.Caption }; AutomationProperties.SetAutomationId(item, $"Catalog.PersonFolder.{entry.Id}");
                            item.Click += async (_, _) => await RunAsync(() => workspace.ReadContext == context && ReferenceEquals(documents.SelectedItem, row)
                                ? workspace.GoToCatalogAsync(row.DocumentId, entry.Id) : System.Threading.Tasks.Task.CompletedTask); personMenu.Items.Add(item);
                        }
                        void Page(string caption, int offset, string id)
                        {
                            var item = new MenuItem { Header = caption, StaysOpenOnClick = true }; AutomationProperties.SetAutomationId(item, id);
                            item.Click += async (_, _) => await RunAsync(() => people.ReadAsync(offset)); personMenu.Items.Add(item);
                        }
                        if (people.Offset > 0) Page("◀ Предыдущие лица", Math.Max(0, people.Offset - 100), "Catalog.PersonFolder.Previous");
                        if (people.HasMore) Page("Следующие лица ▶", checked(people.Offset + 100), "Catalog.PersonFolder.Next");
                        if (personMenu.Items.Count == 0) personMenu.Items.Add(new MenuItem { Header = people.Status.Length > 0 ? people.Status : "Нет доступных лиц", IsEnabled = false });
                    }
                    people.PropertyChanged += (_, _) => Populate();
                    if (workspace.Catalog.Preferences is null) await workspace.Catalog.RefreshCurrentAsync();
                    if (!ReferenceEquals(documentPeople, people) || workspace.ReadContext != context) return;
                    if (workspace.Catalog.Preferences?.Order.Contains('L') != true) { personMenu.Items.Clear(); personMenu.Items.Add(new MenuItem { Header = "В группировке нет лиц", IsEnabled = false }); return; }
                    await people.ReadAsync();
                });
            }
            foreach (string id in new[] { "Menu.NativeCopy", "Menu.NativeImageDelete", "Menu.NativeDocumentDelete", "Menu.NativeElectronicDelete", "Menu.NativeMerge" })
            {
                if (!shell.Commands.TryGetValue(id, out var command)) continue;
                var native = new MenuItem { Header = NativeCommandCaption(id), Command = command, Icon = CommandIcons.Create(id) };
                DesktopLanguagePresentation.SetStatic(native, HeaderedItemsControl.HeaderProperty, NativeCommandCaption(id));
                AutomationProperties.SetAutomationId(native, "Document." + id[5..]); menu.Items.Add(native);
            }
            var refreshItem = new MenuItem { Header = "Обновить", Icon = CommandIcons.Create("Menu.Refresh") }; refreshItem.Click += async (_, _) => await RunAsync(workspace.RefreshAsync); menu.Items.Add(refreshItem);
        };
    }
}
