using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace DocView.Presentation.Wpf;

internal sealed partial class DocumentEditorSurface
{
    // CanExecute must be passive: opening/capturing the menu here would recursively notify its commands.
    internal bool CanExecuteMainToolbarAction(string id) => !closing && nativeSelectionSave is not null && editor.CanEdit &&
        (id == "Editor.Menu.SavePart" && editor.ActivePage is not null && editor.Pages.Count(value => value.IsIncluded) > 1 ||
         id == "Editor.Menu.SaveFragment" && page.Selection.CropIntent is not null);
    /// <summary>Фиксирует существующие проверки версии, страницы и фрагмента меню редактора без повторной загрузки содержимого.</summary>
    internal IReadOnlyDictionary<string, ICommand> CaptureListMenuCommands60()
    {
        Dictionary<string, ICommand> result = [];
        if (page.ContextMenu is not { } menu) return result;
        menu.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent));
        void Visit(ItemCollection items)
        {
            foreach (var item in items.OfType<MenuItem>())
            {
                if (item.Command is { } command && AutomationProperties.GetAutomationId(item) is { Length: > 0 } id)
                    result[id] = command;
                Visit(item.Items);
            }
        }
        Visit(menu.Items);
        if (thumbnails.ContextMenu is { } rows) Visit(rows.Items);
        return result;
    }
}
