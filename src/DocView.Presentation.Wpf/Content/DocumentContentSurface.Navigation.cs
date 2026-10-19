using System.Windows.Controls.Primitives;
using System.Windows.Input;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Маршрутизация исходных клавиш страницы в области окна к тем же переносимым командам просмотра, что использует панель владельца.</summary>
internal sealed partial class DocumentContentSurface
{
    /// <summary>Обрабатывает PageUp/PageDown и исходные Ctrl+B/Ctrl+N только при фокусе этого просмотрщика или его панели.</summary>
    /// <remarks>The host awaits the existing observed command; its model owns cancellation/concurrency.
    /// Text entry, grid/message paging and the inline editor retain their own input. No global hotkey registration
    /// or cross-window command target is used, including while the surface is closing.</remarks>
    internal async Task<bool> TryHandlePageNavigationAsync(KeyEventArgs args)
    {
        if (closing || args.Handled || inlineEditor?.Editor is not null || number.IsKeyboardFocusWithin ||
            Keyboard.FocusedElement is TextBoxBase || (!IsKeyboardFocusWithin && !toolbar.IsKeyboardFocusWithin)) return false;
        AsyncUiCommand? command = (args.Key, Keyboard.Modifiers) switch
        {
            (Key.PageDown, ModifierKeys.None) or (Key.N, ModifierKeys.Control) => preview.NextCommand,
            (Key.PageUp, ModifierKeys.None) or (Key.B, ModifierKeys.Control) => preview.PreviousCommand,
            _ => null
        };
        if (command is null) return false;
        args.Handled = true; await command.ExecuteAsync(); return true;
    }
}
