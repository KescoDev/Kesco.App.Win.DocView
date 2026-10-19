using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DocView.Presentation.Wpf;

internal sealed partial class DocumentEditorSurface
{
    // Escape belongs to this view's open popup before it belongs to its page gesture.
    // Never enumerate application windows or move focus to a foreign HWND.
    private static bool CloseEditorPopup(DependencyObject root) => CloseEditorPopup(root, []);

    private static bool CloseEditorPopup(DependencyObject root, HashSet<DependencyObject> visited)
    {
        if (!visited.Add(root)) return false;
        if (root is FrameworkElement { ContextMenu.IsOpen: true } element)
        {
            element.ContextMenu.IsOpen = false;
            return true;
        }
        if (root is ComboBox { IsDropDownOpen: true } combo)
        {
            combo.IsDropDownOpen = false;
            return true;
        }
        if (root is DatePicker { IsDropDownOpen: true } date)
        {
            date.IsDropDownOpen = false;
            return true;
        }
        // Переполнение панели инструментов и Popup имеют отдельные визуальные корни, а принадлежащие им
        // элементы управления остаются в логическом дереве этой поверхности.
        foreach (object child in LogicalTreeHelper.GetChildren(root))
            if (child is DependencyObject dependency && CloseEditorPopup(dependency, visited)) return true;
        if (root is System.Windows.Media.Visual or System.Windows.Media.Media3D.Visual3D)
            for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
                if (CloseEditorPopup(VisualTreeHelper.GetChild(root, index), visited)) return true;
        return false;
    }
}
