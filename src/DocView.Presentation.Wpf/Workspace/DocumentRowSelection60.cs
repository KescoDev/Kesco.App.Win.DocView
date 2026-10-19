using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace DocView.Presentation.Wpf;

/// <summary>Списки только для чтения переходят и выбирают элементы, не фокусируя нажатый столбец и не прокручивая его в видимую область.</summary>
internal sealed class DocumentRowSelection60
{
    private static readonly DependencyProperty OwnerProperty = DependencyProperty.RegisterAttached("Owner", typeof(DocumentRowSelection60), typeof(DocumentRowSelection60));
    private readonly DataGrid grid;
    private object? anchor, current;
    private DispatcherOperation? scrollRestore;
    private DocumentRowSelection60(DataGrid grid)
    {
        this.grid = grid;
        grid.SelectionUnit = DataGridSelectionUnit.FullRow;
        grid.PreviewMouseDown += MouseDown;
        grid.PreviewKeyDown += KeyDown;
        grid.PreviewGotKeyboardFocus += (_, e) =>
        {
            if (e.NewFocus is DataGridCell && grid.IsReadOnly) e.Handled = true;
        };
        grid.Unloaded += (_, _) => { scrollRestore?.Abort(); scrollRestore = null; };
    }
    internal static void Apply(DataGrid grid)
    {
        if (!grid.IsReadOnly || grid.GetValue(OwnerProperty) is not null) return;
        grid.SetValue(OwnerProperty, new DocumentRowSelection60(grid));
    }
    private static T? Parent<T>(DependencyObject? node) where T : DependencyObject
    {
        while (node is not null)
        {
            if (node is T found) return found;
            node = node is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node);
        }
        return null;
    }
    private bool Interactive(DependencyObject? node)
    {
        while (node is not null && node != grid && node is not DataGridCell)
        {
            if (node is ButtonBase or TextBoxBase or ComboBox or Slider) return true;
            node = node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node);
        }
        return false;
    }
    private void MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (!grid.IsReadOnly || e.Handled || e.ChangedButton is not (MouseButton.Left or MouseButton.Right) ||
            Interactive(e.OriginalSource as DependencyObject) || Parent<DataGridRow>(e.OriginalSource as DependencyObject) is not { } row) return;
        grid.Focus();
        if (e.ChangedButton == MouseButton.Right)
        {
            if (!grid.SelectedItems.Contains(row.Item)) Select(row.Item, ModifierKeys.None);
            current = row.Item;
            return; // Сохраняем маршрутизируемый ввод контекстного меню и двойного щелчка WPF.
        }
        current = row.Item;
        if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) anchor = row.Item;
        // Штатный код выбора FullRow управляет модификаторами мыши и выбором перетаскиванием. Фокус ячейки
        // выше отклоняется до CurrentCell/BringIntoView; не применяем один жест дважды.
        if (Parent<DataGridCell>(e.OriginalSource as DependencyObject) is null) Select(row.Item, Keyboard.Modifiers);
    }
    private void Select(object item, ModifierKeys modifiers, bool moveOnly = false)
    {
        current = item;
        if (moveOnly) return;
        bool extended = grid.SelectionMode == DataGridSelectionMode.Extended;
        bool shift = extended && modifiers.HasFlag(ModifierKeys.Shift), control = extended && modifiers.HasFlag(ModifierKeys.Control);
        if (shift && anchor is not null && grid.Items.Contains(anchor))
        {
            if (!control) grid.SelectedItems.Clear();
            int start = grid.Items.IndexOf(anchor), end = grid.Items.IndexOf(item);
            for (int index = Math.Min(start, end); index <= Math.Max(start, end); index++)
                if (!grid.SelectedItems.Contains(grid.Items[index])) grid.SelectedItems.Add(grid.Items[index]);
        }
        else if (control)
        {
            if (grid.SelectedItems.Contains(item)) grid.SelectedItems.Remove(item); else grid.SelectedItems.Add(item);
            anchor = item;
        }
        else
        {
            if (grid.SelectedItems.Count != 1 || !grid.SelectedItems.Contains(item)) grid.SetCurrentValue(Selector.SelectedItemProperty, item);
            anchor = item;
        }
        // Логическая позиция элемента независима от идентификатора колонки; фокус клавиатуры остаётся в списке.
        grid.SetCurrentValue(DataGrid.CurrentItemProperty, item);
    }
    private void KeyDown(object sender, KeyEventArgs e)
    {
        if (!grid.IsReadOnly || e.Handled || Interactive(e.OriginalSource as DependencyObject) || grid.Items.Count == 0) return;
        var modifiers = Keyboard.Modifiers;
        if (modifiers.HasFlag(ModifierKeys.Alt)) return;
        if (e.Key == Key.A && modifiers.HasFlag(ModifierKeys.Control) && grid.SelectionMode == DataGridSelectionMode.Extended)
        { grid.SelectAll(); e.Handled = true; return; }
        object? selected = current is not null && grid.Items.Contains(current) ? current : grid.SelectedItem;
        // У начального или программного выбора ещё нет опоры мыши. Навигация с Shift
        // должна расширять выбор от выбранной строки, а не заменять её следующей.
        if (modifiers.HasFlag(ModifierKeys.Shift) && (anchor is null || !grid.Items.Contains(anchor))) anchor = selected;
        int index = selected is null ? -1 : grid.Items.IndexOf(selected);
        var scroll = Descendant<ScrollViewer>(grid);
        int page = Math.Max(1, (int)(scroll?.ViewportHeight ?? 10));
        int next = e.Key switch {
            Key.Up => Math.Max(0,index - 1), Key.Down => Math.Min(grid.Items.Count - 1,index + 1),
            Key.Home => 0, Key.End => grid.Items.Count - 1,
            Key.PageUp => Math.Max(0,index - page), Key.PageDown => Math.Min(grid.Items.Count - 1,index + page),
            _ => -1
        };
        if (e.Key == Key.Space && index >= 0 && modifiers.HasFlag(ModifierKeys.Control))
        { Select(grid.Items[index], modifiers); e.Handled = true; return; }
        if (next < 0) return;
        double horizontal = scroll?.HorizontalOffset ?? 0;
        Select(grid.Items[next], modifiers, modifiers.HasFlag(ModifierKeys.Control) && !modifiers.HasFlag(ModifierKeys.Shift));
        grid.ScrollIntoView(grid.Items[next]);
        // Создание строки может поставить MakeVisible в очередь. Сохраняем горизонтальное положение, разрешая вертикальную навигацию.
        scrollRestore?.Abort();
        scrollRestore = grid.Dispatcher.InvokeAsync(() => { scrollRestore = null; scroll?.ScrollToHorizontalOffset(horizontal); }, DispatcherPriority.Loaded);
        e.Handled = true;
    }
    private static T? Descendant<T>(DependencyObject node) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
        { var child = VisualTreeHelper.GetChild(node,i); if (child is T found) return found; if (Descendant<T>(child) is { } nested) return nested; }
        return null;
    }
}
