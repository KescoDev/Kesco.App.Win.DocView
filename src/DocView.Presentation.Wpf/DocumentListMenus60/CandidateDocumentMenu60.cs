using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace DocView.Presentation.Wpf;

/// <summary>Similar/loop candidate commands: Rights remains available when Show is unauthorized.</summary>
internal static class CandidateDocumentMenu60
{
    internal static void Install(DataGrid grid, Func<object?, int?> identity, Func<int, bool> canShow,
        Func<int, Task> show, Func<int, Task> rights, Func<bool> alive, Action<Exception> reportError)
    {
        long revision = 0;
        grid.SelectionChanged += (_, _) => revision++;
        grid.ContextMenuOpening += (_, args) =>
        {
            if (grid.SelectedItems.Count != 1 || identity(grid.SelectedItem) is not > 0 || !alive())
            { args.Handled = true; return; }
            int id = identity(grid.SelectedItem)!.Value;
            object selected = grid.SelectedItem; long captured = revision;
            bool Current() => alive() && revision == captured && ReferenceEquals(selected, grid.SelectedItem);
            var menu = grid.ContextMenu ??= new ContextMenu();
            foreach (var item in menu.Items.OfType<MenuItem>().Where(item => AutomationProperties.GetAutomationId(item).StartsWith("Candidate60.")).ToArray())
                menu.Items.Remove(item);
            int index = 0;
            void Add(string caption, string key, Func<int, Task> action, Func<bool> allowed)
            {
                var item = new MenuItem { Header = caption };
                AutomationProperties.SetAutomationId(item, "Candidate60." + key);
                item.Click += async (_, _) =>
                {
                    try { if (Current() && allowed()) await action(id); }
                    catch (Exception error) { reportError(error); }
                };
                menu.Items.Insert(index++, item);
            }
            if (canShow(id)) Add("Показать документ", "Show", show, () => canShow(id));
            Add("Права доступа…", "Rights", rights, () => true);
        };
    }
}
