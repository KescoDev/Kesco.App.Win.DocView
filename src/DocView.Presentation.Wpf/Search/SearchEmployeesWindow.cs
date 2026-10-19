using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Исходные EmployeeList/TwoEmployeesLists с отложенными именами, историческими подсказками внутри строки и отделёнными правками XML.</summary>
/// <remarks>The external chooser is an injected owned-window interaction, because its source Web.UserDialog
/// composition depends on an external HTML baseline. This View does not substitute a generic window or navigate
/// to production itself. The callback must honor cancellation and complete after its owned child closes.
/// Shutdown cancels input/name reads, closes external children, drains the callback and only then completes.</remarks>
internal sealed class SearchEmployeesWindow : Window, IOwnedLookupWindow
{
    private readonly SearchEmployeeListDraft draft;
    private readonly List<SearchEmployeeInputViewModel> inputs = [];
    private readonly List<ListBox> selectedLists = [];
    private readonly List<Popup> popups = [];
    private readonly HashSet<SearchEmployeeDraftRow> requestedNames = [];
    private readonly TextBlock status = new() { TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Button ok = new() { Content = "OK" };
    private readonly CancellationTokenSource lifetime = new();
    private readonly TaskCompletionSource<IReadOnlyDictionary<string, string>?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private IReadOnlyDictionary<string, string>? result;
    private Task chooserTask = Task.CompletedTask;
    private bool choosing, loadingNames, closing, allowClose;

    internal SearchEmployeesWindow(SearchEditorOption option, CatalogBrowser browser,
        Func<Window, SearchEmployeeChooserRequest, CancellationToken, Task<IReadOnlyList<LookupEntry>?>> chooser)
    {
        draft = new(option, browser); Title = SearchSourceCatalog.Find(option.Name)!.Caption;
        SizeToContent = SizeToContent.WidthAndHeight; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; FontFamily = new FontFamily("Microsoft Sans Serif"); FontSize = 11;
        AutomationProperties.SetAutomationId(this, "Found.Employees.Window");
        int width = draft.TwoLists ? 346 : 482, height = draft.TwoLists ? 288 : 184;
        var panel = new Canvas { Width = width, Height = height, Background = InterfaceBrushes.Control }; Content = panel;
        void Put(FrameworkElement item, int x, int y, int w, int h, string id)
        { item.Width = w; item.Height = h; Canvas.SetLeft(item, x); Canvas.SetTop(item, y); AutomationProperties.SetAutomationId(item, id); panel.Children.Add(item); }
        void AddList(bool second, int y, int listWidth, int listHeight, int deleteX, int deleteY, int deleteWidth)
        {
            string suffix = second ? "Second" : "First";
            var list = new ListBox { DisplayMemberPath = nameof(SearchEmployeeDraftRow.Caption), ItemsSource = second ? draft.Second : draft.First };
            Put(list, 8, y, listWidth, listHeight, "Found.Employees." + suffix); selectedLists.Add(list); TypeSelectionWindow.Virtualize(list); CompletedDialogVisuals.RowCaptions(list, nameof(SearchEmployeeDraftRow.Caption));
            var delete = DialogCaptions.Static(new Button { Content = "Удалить", IsEnabled = false }, ContentControl.ContentProperty); Put(delete, deleteX, deleteY, deleteWidth, 24, "Found.Employees.Delete" + suffix);
            list.SelectionChanged += (_, _) => delete.IsEnabled = list.SelectedItem is SearchEmployeeDraftRow;
            delete.Click += (_, _) => { if (list.SelectedItem is SearchEmployeeDraftRow row) draft.Remove(row, second); };
            list.ItemContainerGenerator.StatusChanged += async (_, _) => { if (list.ItemContainerGenerator.Status == GeneratorStatus.ContainersGenerated) await ResolveNamesAsync(); };
            list.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(async (_, _) => await ResolveNamesAsync()));
        }
        void AddInput(bool second, int y, int inputWidth)
        {
            var input = new SearchEmployeeInputViewModel(browser, entries => draft.Add(entries, second)); inputs.Add(input);
            string suffix = second ? "Second" : "First";
            var block = new Grid(); block.ColumnDefinitions.Add(new() { Width = new GridLength(80) }); block.ColumnDefinitions.Add(new());
            Put(block, 8, y, inputWidth, 24, "Found.Employees.Input" + suffix);
            var browse = new Button { Content = draft.TwoLists ? second ? "Сотрудник…" : "От…" : "Поиск…", Width = 72, Height = 23, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top }; block.Children.Add(browse);
            var text = new TextBox { Height = 20, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 0, 0), MaxLength = 4000 }; Grid.SetColumn(text, 1); block.Children.Add(text);
            AutomationProperties.SetAutomationId(text, "Found.Employees.Text" + suffix); AutomationProperties.SetAutomationId(browse, "Found.Employees.Browse" + suffix);
            AutomationProperties.SetName(text, draft.TwoLists ? (second ? "Кому: сотрудник" : "От кого: сотрудник") : Title);
            AutomationProperties.SetName(browse, draft.TwoLists ? (second ? "Выбрать получателя" : "Выбрать отправителя") : "Выбрать сотрудника");
            var hints = new ListBox { DisplayMemberPath = nameof(LookupEntry.Caption), Width = inputWidth - 80, MaxHeight = 160, MinWidth = 220 }; TypeSelectionWindow.Virtualize(hints); CompletedDialogVisuals.RowCaptions(hints, nameof(LookupEntry.Caption));
            var popup = new Popup { PlacementTarget = text, Placement = PlacementMode.Bottom, StaysOpen = false, Child = new Border { Background = InterfaceBrushes.Window, BorderBrush = InterfaceBrushes.ActiveBorder, BorderThickness = new Thickness(1), Child = hints } }; popups.Add(popup);
            AutomationProperties.SetAutomationId(hints, "Found.Employees.Hints" + suffix);
            input.PropertyChanged += (_, _) =>
            {
                if (closing || choosing) return;
                hints.ItemsSource = input.Candidates;
                popup.IsOpen = !input.IsBusy && input.Candidates.Count > 0 && text.IsKeyboardFocusWithin;
                browse.ToolTip = input.HasMore ? "Показаны первые 8 кандидатов; остальные доступны в справочнике." : input.Status;
                Update();
            };
            text.TextChanged += async (_, _) => { if (!closing && !choosing) await input.InputAsync(text.Text); };
            text.PreviewKeyDown += async (_, args) =>
            {
                if (closing || choosing) return;
                if (args.Key == Key.Enter) { args.Handled = true; await input.InputAsync(text.Text, confirm: true); }
                else if (args.Key == Key.Down && popup.IsOpen) { args.Handled = true; hints.Focus(); if (hints.Items.Count > 0) hints.SelectedIndex = 0; }
            };
            void ChooseHint()
            {
                if (hints.SelectedItem is not LookupEntry entry || closing || choosing) return;
                try { input.Choose(entry); popup.IsOpen = false; }
                catch (ArgumentException error) { status.Text = error.Message; status.ToolTip = error.Message; }
            }
            hints.PreviewKeyDown += (_, args) => { if (args.Key == Key.Enter) { args.Handled = true; ChooseHint(); } };
            hints.MouseDoubleClick += (_, _) => ChooseHint();
            browse.Click += (_, _) =>
            {
                if (closing || choosing) return;
                choosing = true; foreach (var controller in inputs) controller.Cancel(); foreach (var p in popups) p.IsOpen = false;
                IsEnabled = false;
                chooserTask = ChooseExternalAsync(chooser, new(text.Text, draft.TwoLists, second));
            };
        }
        if (draft.TwoLists)
        {
            AddList(false, 48, 242, 69, 274, 48, 64); AddList(true, 168, 248, 69, 274, 168, 64);
            AddInput(false, 8, 330); AddInput(true, 128, 328);
        }
        else
        {
            AddList(false, 52, 376, 82, 402, 44, 72); AddInput(false, 8, 466);
            var any = DialogCaptions.Static(new RadioButton { Content = "Или", GroupName = "Mode", IsChecked = !draft.Every }, ContentControl.ContentProperty); Put(any, 402, 84, 48, 24, "Found.Employees.Any");
            var every = DialogCaptions.Static(new RadioButton { Content = "И", GroupName = "Mode", IsChecked = draft.Every }, ContentControl.ContentProperty); Put(every, 402, 108, 48, 24, "Found.Employees.Every");
            any.Checked += (_, _) => draft.Every = false; every.Checked += (_, _) => draft.Every = true;
        }
        Put(status, 8, height - 47, width - 16, 14, "Found.Employees.Status");
        Put(ok, width - 160, height - 32, 75, 23, "Found.Employees.OK");
        var cancel = DialogCaptions.Static(new Button { Content = "Отмена", IsCancel = true }, ContentControl.ContentProperty); Put(cancel, width - 80, height - 32, 75, 23, "Found.Employees.Cancel");
        ok.Click += (_, _) => { if (ok.IsEnabled) { result = draft.Attributes(); Close(); } };
        cancel.Click += (_, _) => Close(); draft.Changed += DraftChanged;
        Loaded += async (_, _) => await ResolveNamesAsync(); Closed += (_, _) => completion.TrySetResult(result); Update();
    }
    /// <summary>Владеет внешней задачей выбора; отмена и закрытие владельца не выдают запоздавший выбор.</summary>
    private async Task ChooseExternalAsync(Func<Window, SearchEmployeeChooserRequest, CancellationToken, Task<IReadOnlyList<LookupEntry>?>> chooser, SearchEmployeeChooserRequest request)
    {
        try { var entries = await chooser(this, request, lifetime.Token); if (!closing && entries is not null) draft.Add(entries, request.SecondList); }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception) { if (!closing) { status.Text = "Выбор сотрудников недоступен. Исходный список сохранён."; status.ToolTip = status.Text; } }
        finally { choosing = false; if (!closing) { IsEnabled = true; ok.IsEnabled = !inputs.Any(x => x.IsBusy); } }
    }
    /// <summary>Читает только созданные строки и запоминает предпринятые наборы против цикла повторов при недоступных именах.</summary>
    private async Task ResolveNamesAsync()
    {
        if (closing || loadingNames || !IsLoaded) return;
        loadingNames = true;
        try
        {
            while (!closing)
            {
                var visible = selectedLists.SelectMany(Realized).Where(x => x.Id is > 0 && !x.NameResolved && !requestedNames.Contains(x)).Distinct().Take(100).ToArray();
                if (visible.Length == 0) break;
                foreach (var row in visible) requestedNames.Add(row);
                await draft.ResolveNamesAsync(visible);
            }
        }
        finally { loadingNames = false; }
    }
    private static IEnumerable<SearchEmployeeDraftRow> Realized(DependencyObject visual)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(visual); i++)
        { var child = VisualTreeHelper.GetChild(visual, i); if (child is ListBoxItem { Content: SearchEmployeeDraftRow row }) yield return row; else foreach (var nested in Realized(child)) yield return nested; }
    }
    private void DraftChanged(object? sender, EventArgs args) => Update();
    private void Update()
    {
        if (closing) return; ok.IsEnabled = !choosing && !inputs.Any(x => x.IsBusy);
        status.Text = string.Join(" ", inputs.Select(x => x.Status).Append(draft.Status).Where(x => x.Length > 0).Distinct()); status.ToolTip = status.Text;
    }
    internal Task<IReadOnlyDictionary<string, string>?> EditAsync() { Show(); return completion.Task; }
    /// <inheritdoc />
    public Task CloseOwnedAsync() { if (!closing) Close(); return completion.Task; }
    protected override async void OnClosing(CancelEventArgs args)
    {
        base.OnClosing(args); if (allowClose) return; args.Cancel = true; if (closing) return;
        closing = true; IsEnabled = false; lifetime.Cancel(); draft.Changed -= DraftChanged;
        foreach (var popup in popups) popup.IsOpen = false;
        foreach (var input in inputs) await input.DisposeAsync();
        foreach (var child in OwnedWindows.Cast<Window>().ToArray())
        { if (child is IOwnedLookupWindow owned) await owned.CloseOwnedAsync(); else child.Close(); }
        await chooserTask; await draft.DisposeAsync(); lifetime.Dispose();
        await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); });
    }
}
