using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using DocView.Application;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Исходный НомерSearchForm: номер, флажок отсутствия номера, объяснение и унаследованная нижняя область, клиентская область 484×143.</summary>
/// <remarks>The explanation reflects the DIV-030 mode already stored in XML. Core owns missing/value semantics;
/// WPF only retains disabled text and returns a detached patch. No SQL wildcard conversion happens here.</remarks>
internal sealed class SearchNumberWindow : Window, IOwnedLookupWindow
{
    private readonly TaskCompletionSource<IReadOnlyDictionary<string, string>?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private IReadOnlyDictionary<string, string>? result;
    internal SearchNumberWindow(SearchEditorOption option)
    {
        var draft = new SearchNumberEditorState(option);
        Title = "Номер документа";         DesktopLanguagePresentation.Mark(this, Window.TitleProperty); SizeToContent = SizeToContent.WidthAndHeight; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; FontFamily = new FontFamily("Microsoft Sans Serif"); FontSize = 11;
        AutomationProperties.SetAutomationId(this, "Found.Number.Window");
        var panel = new Canvas { Width = 484, Height = 143, Background = InterfaceBrushes.Control }; Content = panel;
        void Put(FrameworkElement control, int x, int y, int width, int height, string id)
        { control.Width = width; control.Height = height; Canvas.SetLeft(control, x); Canvas.SetTop(control, y); AutomationProperties.SetAutomationId(control, id); panel.Children.Add(control); }
        var input = new TextBox { Text = draft.Value, MaxLength = 4000, IsEnabled = !draft.Missing }; Put(input, 16, 16, 458, 20, "Found.Number.Value");
        DialogCaptions.Name(input, "Номер документа");
        var missing = DialogCaptions.Static(new CheckBox { Content = "без номера", IsChecked = draft.Missing }, ContentControl.ContentProperty); Put(missing, 25, 42, 120, 17, "Found.Number.Missing");
        var help = new TextBlock { Text = draft.Description, TextWrapping = TextWrapping.Wrap }; Put(help, 13, 61, 446, 39, "Found.Number.Description");
        var ok = new Button { Content = "OK", IsDefault = true }; Put(ok, 324, 111, 75, 23, "Found.Number.OK");
        var cancel = DialogCaptions.Static(new Button { Content = "Отмена", IsCancel = true }, ContentControl.ContentProperty); Put(cancel, 404, 111, 75, 23, "Found.Number.Cancel");
        RoutedEventHandler missingChanged = (_, _) => { draft.Missing = missing.IsChecked == true; input.IsEnabled = !draft.Missing; help.Text = draft.Description; };
        missing.Checked += missingChanged; missing.Unchecked += missingChanged;
        ok.Click += (_, _) => { draft.Value = input.Text; result = draft.Attributes(); Close(); };
        cancel.Click += (_, _) => Close(); Closed += (_, _) => completion.TrySetResult(result);
    }
    /// <summary>Возвращается при фактическом закрытии; только родительский контроллер применяет зафиксированную правку XML.</summary>
    internal Task<IReadOnlyDictionary<string, string>?> EditAsync() { Show(); return completion.Task; }
    /// <inheritdoc />
    public Task CloseOwnedAsync() { Close(); return completion.Task; }
}
