using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace DocView.Presentation.Wpf;

internal sealed partial class DocumentEditorSurface
{
    /// <summary>Captures the existing editor menu's revision/page/fragment guards without loading content again.</summary>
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
        return result;
    }
}
