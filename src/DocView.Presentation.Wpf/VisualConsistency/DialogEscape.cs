using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace DocView.Presentation.Wpf;

/// <summary>Обрабатывает Escape открытого всплывающего элемента этого диалога до исходного действия отмены.</summary>
internal static class DialogEscape
{
    internal static bool ClosePopup(Window window)
    {
        foreach (var control in Descendants(window))
        {
            if (control is ComboBox { IsDropDownOpen: true } combo)
            { combo.IsDropDownOpen = false; combo.Focus(); return true; }
            if (control is DatePicker { IsDropDownOpen: true } date)
            { date.IsDropDownOpen = false; date.Focus(); return true; }
            if (control is FrameworkElement { ContextMenu.IsOpen: true } element)
            { element.ContextMenu.IsOpen = false; element.Focus(); return true; }
            if (control is Popup { IsOpen: true } popup)
            { popup.IsOpen = false; (popup.PlacementTarget as UIElement)?.Focus(); return true; }
        }
        return false;
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        yield return root;
        if (root is not Visual && root is not System.Windows.Media.Media3D.Visual3D) yield break;
        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
            foreach (var child in Descendants(VisualTreeHelper.GetChild(root, index))) yield return child;
    }
}
