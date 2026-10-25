using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

internal sealed partial class DocumentEditorSurface
{
    /// <summary>Binds fresh shared chrome to this output owner; unavailable forms use the same layout without an editor.</summary>
    private void CreateOutputCopyChrome()
    {
        var chrome = new OutputEditorChrome(showThumbnails);
        SetDock(chrome.Output, Dock.Top); Children.Add(chrome.Output); SetDock(chrome.View, Dock.Top); Children.Add(chrome.View);
        void Choice<T>(string id, AsyncUiCommand command, Func<T?> current) where T : struct, Enum
        {
            var combo = chrome.Control<ComboBox>(id);
            combo.SelectionChanged += async (_, _) => { if (!closing && !updating && combo.SelectedValue is T value) { await command.ExecuteAsync(value); Refresh(); } };
            refreshers.Add(() =>
            {
                combo.SelectedValue = current(); combo.IsEnabled = !closing && editor.CanEdit;
                foreach (ComboBoxItem item in combo.Items) item.IsEnabled = !closing && command.CanExecute(item.Tag);
            });
        }
        void Button(string id, AsyncUiCommand command, object? parameter = null)
        { var button = chrome.Control<Button>(id); button.Command = command; button.CommandParameter = parameter; }
        Choice<EditingOutputFormat>("Editor.Format", editor.OutputCommand, () => editor.State?.Graph.Format);
        Choice<EditingColorMode>("Editor.Color", editor.ColorCommand, () => editor.ActivePage?.Color);
        Choice<EditingAnnotationOutput>("Editor.AnnotationOutput", editor.AnnotationOutputCommand, () => editor.ActivePage?.AnnotationOutput);
        Choice<EditingStampOutput>("Editor.StampOutput", editor.StampOutputCommand, () => editor.ActivePage?.StampOutput);
        Button("Editor.Apply", Local(token => ApplyAsync(false, token), () => editor.CanEdit, finiteAction: false));
        Button("Editor.Undo", editor.UndoCommand); Button("Editor.Redo", editor.RedoCommand);
        showThumbnails.Checked += ChangeVisibility; showThumbnails.Unchecked += ChangeVisibility;
        void ChangeVisibility(object sender, RoutedEventArgs args) { UpdateThumbnailVisibility(); Demand(); }
        Button("Editor.Previous", editor.NavigateCommand, EditorPageNavigation.Previous); Button("Editor.Next", editor.NavigateCommand, EditorPageNavigation.Next);
        AddPageChoice(chrome.View, chrome.Control<ComboBox>("Editor.PageNumber"), chrome.Control<TextBlock>("Editor.PageTotal"));
        AddScaleChoice(chrome.View, chrome.Control<ComboBox>("Editor.ZoomMode"));
        Button("Editor.ZoomIn", editor.ZoomInCommand); Button("Editor.ZoomOut", editor.ZoomOutCommand);
        Button("Editor.RotateLeft", editor.RotateCounterclockwiseCommand); Button("Editor.RotateRight", editor.RotateClockwiseCommand);
        var fragment = chrome.Control<ToggleButton>("Editor.Fragment");
        void FragmentChanged(object sender, RoutedEventArgs args)
        { bool enabled = fragment.IsChecked == true; if (page.FragmentMode == enabled) return; page.FragmentMode = enabled; page.CancelGesture(); }
        fragment.Checked += FragmentChanged; fragment.Unchecked += FragmentChanged;
        refreshers.Add(() => { fragment.IsChecked = page.FragmentMode; fragment.IsEnabled = editor.CanEdit; });
    }
}
