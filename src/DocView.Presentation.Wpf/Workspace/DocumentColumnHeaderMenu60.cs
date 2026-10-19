using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace DocView.Presentation.Wpf;

/// <summary>Прежнее меню столбцов только заголовка без выбора строки, навигации и действий БД.</summary>
internal static class DocumentColumnHeaderMenu60
{
    internal static void Install(DataGrid grid, Func<DataGridColumn, bool> locked,
        Action changed, Action reset, Func<bool>? current = null)
    {
        foreach (var column in grid.Columns)
        {
            var style = new Style(typeof(DataGridColumnHeader), column.HeaderStyle ?? grid.ColumnHeaderStyle);
            style.Setters.Add(new Setter(FrameworkElement.ContextMenuProperty, new ContextMenu()));
            style.Setters.Add(new EventSetter(FrameworkElement.ContextMenuOpeningEvent,
                new ContextMenuEventHandler((sender, args) =>
                {
                    // Останавливаем всплывающее событие заголовка до его получения источником меню строки таблицы.
                    args.Handled = true;
                    if (sender is not DataGridColumnHeader header || current?.Invoke() == false) return;
                    var captured = grid.Columns.ToArray();
                    bool Current() => current?.Invoke() != false && captured.SequenceEqual(grid.Columns);
                    var menu = new ContextMenu { PlacementTarget = header };
                    AutomationProperties.SetAutomationId(menu, "Columns.HeaderMenu");
                    foreach (var target in captured.OrderBy(value => value.DisplayIndex))
                    {
                        var item = new MenuItem { Header = target.Header, IsCheckable = true,
                            IsChecked = target.Visibility == Visibility.Visible, IsEnabled = !locked(target) };
                        AutomationProperties.SetAutomationId(item, "Columns.Visible." + target.SortMemberPath);
                        item.Click += (_, _) =>
                        {
                            if (!Current() || locked(target)) return;
                            if (!item.IsChecked && grid.Columns.Count(value => value.Visibility == Visibility.Visible) <= 1) return;
                            target.Visibility = item.IsChecked ? Visibility.Visible : Visibility.Collapsed;
                            changed();
                        };
                        menu.Items.Add(item);
                    }
                    menu.Items.Add(new Separator());
                    var defaults = new MenuItem { Header = "По умолчанию" };
                    AutomationProperties.SetAutomationId(defaults, "Columns.Reset");
                    defaults.Click += (_, _) => { if (Current()) reset(); };
                    menu.Items.Add(defaults);
                    header.ContextMenu = menu;
                    menu.IsOpen = true;
                })));
            column.HeaderStyle = style;
        }
    }
}
