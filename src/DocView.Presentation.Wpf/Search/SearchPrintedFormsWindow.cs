using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using DocView.Application;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Исходный ТипПечатнойФормыSearchForm: выбранные имена, Select/Delete, OR/AND и нижняя область, клиентская область 402×166.</summary>
/// <remarks>Owns one optional SelectPrintingFormDialog replacement. Empty drafts open it on load as legacy does.
/// Core owns token semantics; this editor returns a detached patch only on OK and closes/drains its child.</remarks>
internal sealed class SearchPrintedFormsWindow : Window, IOwnedLookupWindow
{
    private readonly SearchPrintedFormListDraft draft;
    private readonly ListBox list = new() { SelectionMode = SelectionMode.Extended, DisplayMemberPath = nameof(Row.Caption) };
    private readonly TextBlock status = new() { TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TaskCompletionSource<IReadOnlyDictionary<string, string>?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private IReadOnlyDictionary<string, string>? result;
    private PrintedFormPickerWindow? child;
    private Task childTask = Task.CompletedTask;
    private bool closing, allowClose;
    private sealed record Row(int Index, string Caption);

    internal SearchPrintedFormsWindow(SearchEditorOption option, CatalogBrowser browser)
    {
        draft = new(option); Title = SearchSourceCatalog.Find(option.Name)!.Caption;
        SizeToContent = SizeToContent.WidthAndHeight; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
        FontFamily = new FontFamily("Microsoft Sans Serif"); FontSize = 11;
        AutomationProperties.SetAutomationId(this, "Found.PrintForms.Window");
        var panel = new Canvas { Width = 402, Height = 166, Background = InterfaceBrushes.Control }; Content = panel;
        void Put(FrameworkElement item, int x, int y, int width, int height, string id)
        { item.Width = width; item.Height = height; Canvas.SetLeft(item, x); Canvas.SetTop(item, y); AutomationProperties.SetAutomationId(item, id); panel.Children.Add(item); }
        CompletedDialogVisuals.RowCaptions(list, nameof(Row.Caption)); Put(list, 8, 8, 305, 108, "Found.PrintForms.Items");
        VirtualizingPanel.SetIsVirtualizing(list, true); VirtualizingPanel.SetVirtualizationMode(list, VirtualizationMode.Recycling); ScrollViewer.SetCanContentScroll(list, true);
        var select = DialogCaptions.Static(new Button { Content = "Выбрать" }, ContentControl.ContentProperty); Put(select, 322, 8, 75, 23, "Found.PrintForms.Select");
        var delete = DialogCaptions.Static(new Button { Content = "Удалить" }, ContentControl.ContentProperty); Put(delete, 322, 37, 75, 23, "Found.PrintForms.Delete");
        var any = DialogCaptions.Static(new RadioButton { Content = "Или", GroupName = "Mode", IsChecked = !draft.Every }, ContentControl.ContentProperty); Put(any, 322, 66, 48, 21, "Found.PrintForms.Any");
        var every = DialogCaptions.Static(new RadioButton { Content = "И", GroupName = "Mode", IsChecked = draft.Every }, ContentControl.ContentProperty); Put(every, 322, 90, 48, 21, "Found.PrintForms.Every");
        Put(status, 8, 118, 386, 14, "Found.PrintForms.Status");
        var ok = new Button { Content = "OK", IsDefault = true }; Put(ok, 242, 134, 75, 23, "Found.PrintForms.OK");
        var cancel = DialogCaptions.Static(new Button { Content = "Отмена", IsCancel = true }, ContentControl.ContentProperty); Put(cancel, 322, 134, 75, 23, "Found.PrintForms.Cancel");
        void Render() { list.ItemsSource = draft.Items.Select((name, index) => new Row(index, name.Length == 0 ? "(пустое исходное имя)" : name)).ToArray(); delete.IsEnabled = list.SelectedItems.Count > 0; }
        void Select()
        {
            if (closing || child is not null) return;
            child = new(new PrintedFormPickerViewModel(browser)) { Owner = this }; IsEnabled = false;
            childTask = ChooseAsync(Render);
        }
        select.Click += (_, _) => Select();
        delete.Click += (_, _) => { draft.Remove(list.SelectedItems.Cast<Row>().Select(r => r.Index)); Render(); };
        list.SelectionChanged += (_, _) => delete.IsEnabled = list.SelectedItems.Count > 0;
        ok.Click += (_, _) => { draft.Every = every.IsChecked == true; result = draft.Attributes(); Close(); };
        cancel.Click += (_, _) => Close(); Loaded += (_, _) => { if (draft.Items.Count == 0) Select(); };
        Closed += (_, _) => completion.TrySetResult(result); Render();
    }
    /// <summary>Владеет задачей результата ребёнка, применяет имена только при активном родителе и наблюдает ошибки редактора.</summary>
    private async Task ChooseAsync(Action render)
    {
        try
        {
            var names = await child!.ChooseAsync();
            if (closing || names is null) return;
            draft.Add(names); render();
        }
        catch (ArgumentException error) { status.Text = error.Message; status.ToolTip = error.Message; }
        finally { child = null; if (!closing) IsEnabled = true; }
    }
    internal Task<IReadOnlyDictionary<string, string>?> EditAsync() { Show(); return completion.Task; }
    /// <inheritdoc />
    public Task CloseOwnedAsync() { if (!closing) Close(); return completion.Task; }
    protected override async void OnClosing(CancelEventArgs args)
    {
        base.OnClosing(args); if (allowClose) return; args.Cancel = true; if (closing) return;
        closing = true; IsEnabled = false;
        if (child is { } owned) await owned.CloseOwnedAsync();
        await childTask; await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); });
    }
}
