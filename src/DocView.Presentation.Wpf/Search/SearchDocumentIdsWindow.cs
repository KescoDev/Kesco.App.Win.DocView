using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Исходный КодДокументаSearchForm: ввод кода, список единственного выбора и Add/Delete справа, клиентская область 256×136.</summary>
/// <remarks>Core owns ID validation and DIV-041 retention. The View owns only its detached draft and completion;
/// OK returns a value patch, while Cancel/owner closure performs no edit or search. Lists virtualize on visibility.</remarks>
internal sealed class SearchDocumentIdsWindow : Window, IOwnedLookupWindow
{
    private readonly TaskCompletionSource<IReadOnlyDictionary<string, string>?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private IReadOnlyDictionary<string, string>? result;
    internal SearchDocumentIdsWindow(string value)
    {
        var draft = new SearchIdListDraft(value);
        Title = "Код документа";         DesktopLanguagePresentation.Mark(this, Window.TitleProperty); WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.WidthAndHeight;
        FontFamily = new FontFamily("Microsoft Sans Serif"); FontSize = 11;
        AutomationProperties.SetAutomationId(this, "Found.DocumentIds.Window");
        var panel = new Canvas { Width = 256, Height = 136, Background = InterfaceBrushes.Control }; Content = panel;
        void Put(FrameworkElement control, int x, int y, int width, int height, string id)
        { control.Width = width; control.Height = height; Canvas.SetLeft(control, x); Canvas.SetTop(control, y); AutomationProperties.SetAutomationId(control, id); panel.Children.Add(control); }
        Put(DialogCaptions.Static(new TextBlock { Text = "Код документа:" }, TextBlock.TextProperty), 8, 8, 88, 16, "Found.DocumentIds.Label");
        var input = new TextBox { MaxLength = 32 }; Put(input, 96, 5, 88, 20, "Found.DocumentIds.Input");
        DialogCaptions.Name(input, "Код документа");
        var columns = new GridView(); columns.Columns.Add(new GridViewColumn
        {
            Header = "Номер",
            Width = 155,
            DisplayMemberBinding = new System.Windows.Data.Binding(".")
        });
        var list = new ListView { SelectionMode = SelectionMode.Single, View = columns }; TypeSelectionWindow.Virtualize(list);
        Put(list, 8, 32, 176, 56, "Found.DocumentIds.List");
        var add = DialogCaptions.Static(new Button { Content = "Добавить" }, ContentControl.ContentProperty); Put(add, 188, 5, 65, 23, "Found.DocumentIds.Add");
        var remove = DialogCaptions.Static(new Button { Content = "Удалить", IsEnabled = false }, ContentControl.ContentProperty); Put(remove, 188, 32, 65, 23, "Found.DocumentIds.Delete");
        var error = new TextBlock { Foreground = InterfaceBrushes.Firebrick, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 9 };
        Put(error, 8, 88, 240, 11, "Found.DocumentIds.Error");
        var ok = new Button { Content = "OK", IsDefault = true }; Put(ok, 96, 104, 75, 23, "Found.DocumentIds.OK");
        var cancel = DialogCaptions.Static(new Button { Content = "Отмена", IsCancel = true }, ContentControl.ContentProperty); Put(cancel, 176, 104, 75, 23, "Found.DocumentIds.Cancel");
        void Publish() { list.ItemsSource = draft.Items; input.Text = draft.Pending; add.IsEnabled = input.Text.Trim().Length > 0; }
        void Apply(Action action)
        { try { action(); error.Text = ""; } catch (ArgumentException problem) { error.Text = problem.Message; error.ToolTip = problem.Message; } }
        input.TextChanged += (_, _) => { draft.Pending = input.Text; add.IsEnabled = input.Text.Trim().Length > 0; };
        list.SelectionChanged += (_, _) => remove.IsEnabled = list.SelectedIndex >= 0;
        add.Click += (_, _) => Apply(() => { draft.Add(); Publish(); });
        remove.Click += (_, _) => Apply(() => { if (list.SelectedIndex >= 0) draft.Remove(list.SelectedIndex); Publish(); });
        ok.Click += (_, _) => Apply(() => { result = new Dictionary<string, string> { ["value"] = draft.Value() }; Close(); });
        cancel.Click += (_, _) => Close(); Closed += (_, _) => completion.TrySetResult(result); Publish();
    }
    /// <summary>Возвращается только после фактического закрытия; вызывающая сторона перепроверяет зафиксированный исходный XML до применения.</summary>
    internal Task<IReadOnlyDictionary<string, string>?> EditAsync() { Show(); return completion.Task; }
    /// <inheritdoc />
    public Task CloseOwnedAsync() { Close(); return completion.Task; }
}
