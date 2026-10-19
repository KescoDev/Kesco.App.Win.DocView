using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using DocView.Application;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Исходные компоновки TextListSearchForm и унаследованного TemplateList с клиентской областью 298×192.</summary>
/// <remarks>Input/Add stay above the bottom-docked list; Delete and OR/AND are on its right, with the inherited
/// footer below. Core owns pending-vs-applied semantics and literal preservation. Visible list rows are virtualized.
/// The parent owns the exact XML session and applies this detached patch only after OK.</remarks>
internal sealed class SearchDescriptionWindow : Window, IOwnedLookupWindow
{
    private readonly TaskCompletionSource<IReadOnlyDictionary<string, string>?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private IReadOnlyDictionary<string, string>? result;
    internal SearchDescriptionWindow(SearchEditorOption option)
    {
        var draft = new SearchDescriptionListDraft(option);
        Title = "Описание";         DesktopLanguagePresentation.Mark(this, Window.TitleProperty); SizeToContent = SizeToContent.WidthAndHeight; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; FontFamily = new FontFamily("Microsoft Sans Serif"); FontSize = 11;
        AutomationProperties.SetAutomationId(this, "Found.Description.Window");
        var panel = new Canvas { Width = 298, Height = 192, Background = InterfaceBrushes.Control }; Content = panel;
        void Put(FrameworkElement item, int x, int y, int width, int height, string id)
        { item.Width = width; item.Height = height; Canvas.SetLeft(item, x); Canvas.SetTop(item, y); AutomationProperties.SetAutomationId(item, id); panel.Children.Add(item); }
        Put(DialogCaptions.Static(new TextBlock { Text = "Текст содержит:" }, TextBlock.TextProperty), 8, 8, 184, 16, "Found.Description.Label");
        var input = new TextBox { MaxLength = 4000 }; Put(input, 8, 24, 200, 20, "Found.Description.Input");
        DialogCaptions.Name(input, "Текст содержит");
        var add = DialogCaptions.Static(new Button { Content = "Добавить" }, ContentControl.ContentProperty); Put(add, 216, 24, 72, 24, "Found.Description.Add");
        var list = new ListBox { SelectionMode = SelectionMode.Single }; TypeSelectionWindow.Virtualize(list); CompletedDialogVisuals.RowCaptions(list, "."); Put(list, 8, 60, 192, 82, "Found.Description.List");
        var remove = DialogCaptions.Static(new Button { Content = "Удалить" }, ContentControl.ContentProperty); Put(remove, 218, 52, 72, 24, "Found.Description.Delete");
        var any = DialogCaptions.Static(new RadioButton { Content = "ИЛИ", GroupName = "Terms", IsChecked = !draft.Every }, ContentControl.ContentProperty); Put(any, 218, 92, 72, 24, "Found.Description.Or");
        var every = DialogCaptions.Static(new RadioButton { Content = "И", GroupName = "Terms", IsChecked = draft.Every }, ContentControl.ContentProperty); Put(every, 218, 116, 72, 24, "Found.Description.And");
        var error = new TextBlock { Foreground = InterfaceBrushes.Firebrick, TextWrapping = TextWrapping.Wrap, FontSize = 9 }; Put(error, 8, 154, 120, 36, "Found.Description.Error");
        var ok = new Button { Content = "OK", IsDefault = true }; Put(ok, 138, 160, 75, 23, "Found.Description.OK");
        var cancel = DialogCaptions.Static(new Button { Content = "Отмена", IsCancel = true }, ContentControl.ContentProperty); Put(cancel, 218, 160, 75, 23, "Found.Description.Cancel");
        bool synchronizing = false;
        void Publish()
        {
            synchronizing = true;
            try { list.ItemsSource = draft.Items.Select((text, index) => (index == 0 ? "" : draft.Every ? "и " : "или ") + text).ToArray(); list.SelectedIndex = draft.SelectedIndex; input.Text = draft.Pending; }
            finally { synchronizing = false; }
            add.IsEnabled = input.Text.Length > 0; remove.IsEnabled = draft.SelectedIndex >= 0;
        }
        input.TextChanged += (_, _) => { if (!synchronizing) draft.Pending = input.Text; add.IsEnabled = input.Text.Length > 0; };
        list.SelectionChanged += (_, _) => { if (!synchronizing) { draft.Select(list.SelectedIndex); input.Text = draft.Pending; remove.IsEnabled = draft.SelectedIndex >= 0; } };
        any.Checked += (_, _) => { draft.Every = false; Publish(); }; every.Checked += (_, _) => { draft.Every = true; Publish(); };
        add.Click += (_, _) =>
        { try { draft.AddOrReplace(); Publish(); error.Text = ""; input.Focus(); } catch (ArgumentException problem) { error.Text = problem.Message; error.ToolTip = problem.Message; } };
        remove.Click += (_, _) => { draft.Remove(); Publish(); };
        ok.Click += (_, _) => { result = draft.Attributes(); Close(); }; cancel.Click += (_, _) => Close();
        Closed += (_, _) => completion.TrySetResult(result); Publish();
    }
    /// <summary>Завершается при фактическом закрытии; за применение зафиксированного сеанса отвечает родительский контроллер.</summary>
    internal Task<IReadOnlyDictionary<string, string>?> EditAsync() { Show(); return completion.Task; }
    /// <inheritdoc />
    public Task CloseOwnedAsync() { Close(); return completion.Task; }
}
