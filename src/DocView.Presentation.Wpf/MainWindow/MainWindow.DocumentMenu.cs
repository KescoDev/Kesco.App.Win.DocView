using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private DocumentPeopleViewModel? documentPeople;
    /// <summary>Воспроизводит команды прочтения и папок лиц DocGrid по зафиксированным идентификаторам текущей страницы.</summary>
    /// <remarks>Person names load only when that submenu opens. Dismissal cancels/drains its owned read slot;
    /// commands recheck the source context after every await. No global directory is substituted for document persons.</remarks>
    private void WireDocumentContextMenu()
    {
        var menu = new ContextMenu(); documents.ContextMenu = menu;
        documents.SelectionChanged += (_, _) => documentMenuRevision60++;
        documents.PreviewKeyDown += (_, args) =>
        {
            if (!args.Handled && !args.IsRepeat && TryExecuteDocumentListShortcut60(args.Key, Keyboard.Modifiers)) args.Handled = true;
        };
        menu.Closed += async (_, _) => { var owned = documentPeople; documentPeople = null; if (owned is not null) await owned.DisposeAsync(); };
        documents.ContextMenuOpening += (_, args) =>
        {
            menu.Items.Clear(); if (closing || workspace.IsBusy || catalogDialog is not null || workWindow is not null) { args.Handled = true; return; }
            var bindings = CaptureDocumentMenuBindings60(out var current);
            MenuItem? foundRemove = null;
            if (workspace.IsWork && documents.SelectedItems.Count > 0)
            {
                var read = new MenuItem { Header = shell.ReadToggleCaption };
                var selected = documents.SelectedItems.OfType<ArchiveDocumentRow>().ToArray();
                read.IsEnabled = CanMarkMessages && (selected.Length == 1 ? selected[0].MessageAt.HasValue : selected.Any(row => !row.IsRead));
                AutomationProperties.SetAutomationId(read, "Archive.MarkRead"); read.Click += async (_, _) => await RunAsync(() => current() && read.IsEnabled ? MarkMessagesAsync(false) : Task.CompletedTask); bindings["MarkRead"] = read;
            }
            if (documents.SelectedItems.Count == 1 && documents.SelectedItem is ArchiveDocumentRow row && workspace.ReadContext is { } context)
            {
                if (documentWindowFactory is not null)
                {
                    var open = new MenuItem { Header = "Открыть в новом окне" }; AutomationProperties.SetAutomationId(open, "Document.OpenWindow");
                    open.Click += async (_, _) => await RunAsync(() => current() ? OpenDocumentAsync(context, row.DocumentId) : Task.CompletedTask); bindings["OpenWindow"] = open;
                }
                if (workspace.IsSearch && workspace.Search is { CanRemove: true } search)
                {
                    var remove = new MenuItem { Header = "Удалить из найденных" }; AutomationProperties.SetAutomationId(remove, "Found.Remove");
                    remove.Click += async (_, _) => await RunAsync(() => current()
                        ? workspace.RemoveFoundAsync(row.DocumentId) : Task.CompletedTask); foundRemove = remove;
                }
                if (propertiesWindowFactory is not null)
                {
                    // Построение меню уже владеет командой. Перестроенные контекстные меню заимствуют её вместо
                    // регистрации нового владельца времени жизни с тем же ключом при каждом правом щелчке.
                    var properties = LegacyListMenuBuilder60.Command("Свойства…", shell.Commands["Menu.Properties"], current, "Menu.Properties");
                    AutomationProperties.SetAutomationId(properties, "Document.Properties"); bindings["Properties"] = properties;
                }
                if (workspace.Catalog.Preferences?.Order.Contains('L') == true)
                {
                    bindings["PersonFolder"] = CreatePersonFolderMenu(context, row, current);
                }
            }
            bool inWork = workspace.IsWork;
            if (documents.SelectedItems.Count == 1 && documents.SelectedItem is ArchiveDocumentRow captured)
            {
                var observed = CaptureMenuConsumerPorts60().WorkMembership?.Invoke(captured.DocumentId);
                if (observed is { } membership) inWork = membership;
                else foreach (string key in new[] { "WorkPlaces", "EndWork", "AddToWork" })
                    if (bindings.TryGetValue(key, out var action)) action.IsEnabled = false;
            }
            lastDocumentMenuMissing60 = LegacyListMenuBuilder60.Populate(menu,
                new(LegacyListMenuKind60.Archive, documents.SelectedItems.Count, inWork, workspace.IsWork),
                key => bindings.GetValueOrDefault(key));
            if (foundRemove is not null) { if (menu.Items.Count > 0) menu.Items.Add(new Separator()); menu.Items.Add(foundRemove); }
            // Сохраняем существующие архивные действия только для миграции в отдельной группе, зависящей от выбора.
            bool nativeSeparator = menu.Items.Count > 0;
            foreach (string id in new[] { "Menu.NativeCopy", "Menu.NativeImageDelete", "Menu.NativeElectronicDelete", "Menu.NativeMerge" })
            {
                if (id == "Menu.NativeMerge" ? documents.SelectedItems.Count != 2 : documents.SelectedItems.Count != 1) continue;
                if (!shell.Commands.TryGetValue(id, out var command)) continue;
                if (nativeSeparator) { menu.Items.Add(new Separator()); nativeSeparator = false; }
                var native = LegacyListMenuBuilder60.Command(NativeCommandCaption(id), command, current, id);
                DesktopLanguagePresentation.SetStatic(native, HeaderedItemsControl.HeaderProperty, NativeCommandCaption(id));
                AutomationProperties.SetAutomationId(native, "Document." + id[5..]); menu.Items.Add(native);
            }
            if (menu.Items.Count == 0) args.Handled = true;
        };
    }
    private MenuItem CreatePersonFolderMenu(DocView.Domain.DocumentReadContext context, ArchiveDocumentRow row, Func<bool> current,
        DocumentPeopleMenuLifetime61? lifetime = null)
    {
                DocumentPeopleViewModel? People() => lifetime is null ? documentPeople : lifetime.Active;
                void Own(DocumentPeopleViewModel? people) { if (lifetime is null) documentPeople = people; else lifetime.Active = people; }
                var personMenu = new MenuItem { Header = "Перейти к папке…" }; AutomationProperties.SetAutomationId(personMenu, "Catalog.PersonFolder");
                personMenu.Items.Add(new MenuItem { Header = "Загрузка…", IsEnabled = false });
                personMenu.SubmenuOpened += async (_, _) => await RunAsync(async () =>
                {
                    if (!current() || People() is not null) return;
                    var people = workspace.Catalog.CreatePeopleViewModel(context, row.DocumentId); Own(people);
                    void Populate()
                    {
                        if (!current() || !ReferenceEquals(People(), people)) return;
                        personMenu.Items.Clear();
                        if (people.IsBusy) { personMenu.Items.Add(new MenuItem { Header = "Загрузка…", IsEnabled = false }); return; }
                        bool single = people.Offset == 0 && !people.HasMore && people.Items.Count == 1;
                        foreach (var entry in people.Items.Where(x => single || x.Id != workspace.Catalog.Preferences?.CurrentOrganizationId))
                        {
                            var item = new MenuItem { Header = entry.Caption }; AutomationProperties.SetAutomationId(item, $"Catalog.PersonFolder.{entry.Id}");
                            item.Click += async (_, _) => await RunAsync(() => current()
                                ? workspace.GoToCatalogAsync(row.DocumentId, entry.Id) : System.Threading.Tasks.Task.CompletedTask); personMenu.Items.Add(item);
                        }
                        void Page(string caption, int offset, string id)
                        {
                            var item = new MenuItem { Header = caption, StaysOpenOnClick = true }; AutomationProperties.SetAutomationId(item, id);
                            item.Click += async (_, _) => await RunAsync(() => current() && ReferenceEquals(People(), people) ? people.ReadAsync(offset) : Task.CompletedTask); personMenu.Items.Add(item);
                        }
                        if (people.Offset > 0) Page("◀ Предыдущие лица", Math.Max(0, people.Offset - 100), "Catalog.PersonFolder.Previous");
                        if (people.HasMore) Page("Следующие лица ▶", checked(people.Offset + 100), "Catalog.PersonFolder.Next");
                        if (personMenu.Items.Count == 0) personMenu.Items.Add(new MenuItem { Header = people.Status.Length > 0 ? people.Status : "Нет доступных лиц", IsEnabled = false });
                    }
                    people.PropertyChanged += (_, _) => Populate();
                    if (!current() || !ReferenceEquals(People(), people)) return;
                    if (workspace.Catalog.Preferences?.Order.Contains('L') != true) { personMenu.Items.Clear(); personMenu.Items.Add(new MenuItem { Header = "В группировке нет лиц", IsEnabled = false }); return; }
                    await people.ReadAsync();
                });
        personMenu.SubmenuClosed += async (_, args) =>
        {
            if (!ReferenceEquals(args.OriginalSource, personMenu)) return;
            if (lifetime is not null) await lifetime.DismissAsync();
        };
        return personMenu;
    }

}
