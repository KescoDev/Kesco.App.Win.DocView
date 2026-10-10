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

/// <summary>Source PersonListNewSearchForm visible composition: PersonBlock, OR/AND and footer, 282×336 client.</summary>
/// <remarks>The seven advanced source groups are hidden, including in Russian resources; their XML survives
/// untouched and disables simple-list editing. Core owns recent lookups/history and detached values. External
/// PersonDialog and person-card navigation are injected cancellable interactions, not invented production URLs.
/// The owner awaits closure; shutdown drains queries, the recent-use queue and owned external windows.</remarks>
internal sealed class SearchPersonsWindow : Window, IOwnedLookupWindow
{
    private readonly SearchPersonEditorViewModel controller;
    private readonly Func<Window, string, CancellationToken, Task<IReadOnlyList<LookupEntry>?>> chooser;
    private readonly Func<int, CancellationToken, Task> openCard;
    private readonly TextBox input = new() { MaxLength = 4000 };
    private readonly ListBox list = new() { DisplayMemberPath = nameof(SearchPersonDraftRow.Caption), SelectionMode = SelectionMode.Extended };
    private readonly ListBox hints = new() { DisplayMemberPath = nameof(LookupEntry.Caption), MaxHeight = 200, MinWidth = 176 };
    private readonly Button find = DialogCaptions.Static(new Button(){ Content = "Поиск…" }, ContentControl.ContentProperty), all = DialogCaptions.Static(new Button(){ Content = "Найти все" }, ContentControl.ContentProperty), delete = DialogCaptions.Static(new Button(){ Content = "Удалить" }, ContentControl.ContentProperty), ok = new() { Content = "OK" };
    private readonly RadioButton any = DialogCaptions.Static(new RadioButton(){ Content = "ИЛИ", GroupName = "Mode" }, ContentControl.ContentProperty), every = DialogCaptions.Static(new RadioButton(){ Content = "И", GroupName = "Mode" }, ContentControl.ContentProperty);
    private readonly TextBlock status = new() { TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Popup popup;
    private readonly CancellationTokenSource lifetime = new();
    private readonly HashSet<SearchPersonDraftRow> requested = [];
    private readonly TaskCompletionSource<IReadOnlyDictionary<string, string>?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private IReadOnlyDictionary<string, string>? result;
    private Task externalTask = Task.CompletedTask;
    private string viewError = "";
    private bool external, loadingNames, closing, allowClose;
    internal SearchPersonsWindow(SearchEditorOption option, CatalogBrowser browser,
        Func<Window, string, CancellationToken, Task<IReadOnlyList<LookupEntry>?>> chooser,
        Func<int, CancellationToken, Task> openCard)
    {
        this.chooser = chooser; this.openCard = openCard; controller = new(option, browser);
        Title = SearchSourceCatalog.Find(option.Name)!.Caption; ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false; FontFamily = new FontFamily("Microsoft Sans Serif"); FontSize = 11;
        AutomationProperties.SetAutomationId(this, "Found.Persons.Window");
        var panel = new Canvas { Width = 282, Height = 336, Background = SystemColors.ControlBrush }; Content = panel;
        void Put(FrameworkElement item, int x, int y, int width, int height, string id)
        { item.Width = width; item.Height = height; Canvas.SetLeft(item, x); Canvas.SetTop(item, y); AutomationProperties.SetAutomationId(item, id); panel.Children.Add(item); }
        Put(input, 8, 10, 176, 22, "Found.Persons.Input"); Put(list, 8, 34, 176, 250, "Found.Persons.Items");
        AutomationProperties.SetName(input, "Лицо-контрагент");
        Put(find, 189, 8, 80, 23, "Found.Persons.Find"); Put(all, 189, 39, 80, 23, "Found.Persons.FindAll"); Put(delete, 189, 72, 80, 23, "Found.Persons.Delete");
        Put(any, 208, 104, 48, 16, "Found.Persons.Any"); Put(every, 208, 128, 48, 16, "Found.Persons.Every");
        Put(status, 8, 288, 266, 14, "Found.Persons.Status"); Put(ok, 122, 304, 75, 23, "Found.Persons.OK");
        var cancel = DialogCaptions.Static(new Button { Content = "Отмена", IsCancel = true }, ContentControl.ContentProperty); Put(cancel, 202, 304, 75, 23, "Found.Persons.Cancel");
        list.ItemsSource = controller.Items; TypeSelectionWindow.Virtualize(list); TypeSelectionWindow.Virtualize(hints); CompletedDialogVisuals.RowCaptions(list, nameof(SearchPersonDraftRow.Caption)); CompletedDialogVisuals.RowCaptions(hints, nameof(LookupEntry.Caption));
        popup = new()
        {
            PlacementTarget = input,
            Placement = PlacementMode.Bottom,
            StaysOpen = false,
            Child = new Border { BorderBrush = SystemColors.ActiveBorderBrush, BorderThickness = new Thickness(1), Background = SystemColors.WindowBrush, Child = hints }
        };
        AutomationProperties.SetAutomationId(hints, "Found.Persons.Hints");
        input.TextChanged += async (_, _) => { if (!closing && !external) await controller.InputAsync(input.Text); };
        input.PreviewKeyDown += async (_, args) =>
        { if (closing || external) return; if (args.Key == Key.Enter) { args.Handled = true; await FindAsync(); } else if (args.Key == Key.Down && popup.IsOpen) { args.Handled = true; hints.Focus(); if (hints.Items.Count > 0) hints.SelectedIndex = 0; } };
        find.Click += async (_, _) => await FindAsync(); all.Click += (_, _) => OpenExternal();
        hints.PreviewKeyDown += async (_, args) => { if (args.Key == Key.Enter) { args.Handled = true; await ChooseHintAsync(); } };
        hints.MouseDoubleClick += async (_, _) => await ChooseHintAsync();
        list.SelectionChanged += (_, _) => Update(); delete.Click += (_, _) => controller.Remove(list.SelectedItems.Cast<SearchPersonDraftRow>());
        var menu = new ContextMenu { FontFamily = FontFamily, FontSize = FontSize }; var copy = DialogCaptions.Static(new MenuItem { Header = "Копировать имя" }, System.Windows.Controls.HeaderedItemsControl.HeaderProperty); menu.Items.Add(copy); list.ContextMenu = menu;
        menu.Opened += (_, _) => copy.IsEnabled = list.SelectedItems.Count == 1; copy.Click += (_, _) => CopyName();
        list.PreviewKeyDown += (_, args) => { if (args.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control) { args.Handled = true; CopyName(); } };
        list.MouseDoubleClick += (_, args) =>
        {
            if (external || closing || controller.IsBusy || args.OriginalSource is not DependencyObject target) return;
            var item = ItemsControl.ContainerFromElement(list, target) as ListBoxItem;
            if (item?.Content is SearchPersonDraftRow { Id: { } id }) { external = true; Update(); externalTask = OpenCardAsync(id); }
        };
        any.Checked += (_, _) => controller.Every = false; every.Checked += (_, _) => controller.Every = true;
        ok.Click += (_, _) => { if (ok.IsEnabled) { result = controller.Attributes(); Close(); } };
        cancel.Click += (_, _) => Close(); controller.PropertyChanged += Changed;
        list.ItemContainerGenerator.StatusChanged += async (_, _) => { if (list.ItemContainerGenerator.Status == GeneratorStatus.ContainersGenerated) await ResolveNamesAsync(); };
        list.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(async (_, _) => await ResolveNamesAsync()));
        Loaded += async (_, _) => await ResolveNamesAsync(); Closed += (_, _) => completion.TrySetResult(result); Update();
    }
    private async Task FindAsync()
    {
        if (closing || external || controller.IsBusy || controller.HasHiddenConstraints) return;
        viewError = "";
        long version = controller.SelectionVersion;
        bool? open = await controller.FindAsync(input.Text);
        if (closing) return;
        if (controller.SelectionVersion > version) input.Clear();
        if (open == true) OpenExternal(); else if (open == false && controller.Candidates.Count > 1) popup.IsOpen = true;
    }
    private async Task ChooseHintAsync()
    {
        if (closing || external || hints.SelectedItem is not LookupEntry entry) return;
        long version = controller.SelectionVersion; await controller.ChooseHintAsync(entry);
        if (!closing && controller.SelectionVersion > version) { popup.IsOpen = false; input.Clear(); }
    }
    /// <summary>Transfers interaction ownership to the source external chooser; no late hint can commit a selection.</summary>
    private void OpenExternal()
    {
        if (closing || external || controller.IsBusy || controller.HasHiddenConstraints) return;
        viewError = "";
        controller.CancelHints(); popup.IsOpen = false; external = true; IsEnabled = false;
        externalTask = ChooseExternalAsync(input.Text);
    }
    private async Task ChooseExternalAsync(string text)
    {
        try
        {
            var choices = await chooser(this, text, lifetime.Token);
            if (closing || choices is null) return;
            long version = controller.SelectionVersion; await controller.AddAsync(choices);
            if (!closing && controller.SelectionVersion > version) input.Clear();
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception) { if (!closing) viewError = "Справочник лиц недоступен. Уже выбранные лица сохранены в редакторе."; }
        finally { external = false; if (!closing) { IsEnabled = true; Update(); } }
    }
    private async Task OpenCardAsync(int id)
    {
        try { await openCard(id, lifetime.Token); }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception) { if (!closing) viewError = "Карточка лица недоступна."; }
        finally { external = false; if (!closing) Update(); }
    }
    private void CopyName()
    {
        if (list.SelectedItems.Count != 1 || list.SelectedItem is not SearchPersonDraftRow row) return;
        try { Clipboard.SetText(row.Caption); viewError = ""; }
        catch (System.Runtime.InteropServices.COMException) { viewError = "Буфер обмена недоступен. Повторите копирование."; }
        Update();
    }
    private async Task ResolveNamesAsync()
    {
        if (closing || loadingNames || !IsLoaded) return; loadingNames = true;
        try
        {
            while (!closing)
            {
                var rows = Realized(list).Where(x => x.Id is > 0 && !x.NameResolved && !requested.Contains(x)).Take(100).ToArray();
                if (rows.Length == 0) break; foreach (var row in rows) requested.Add(row); await controller.ResolveNamesAsync(rows);
            }
        }
        finally { loadingNames = false; }
    }
    private static IEnumerable<SearchPersonDraftRow> Realized(DependencyObject visual)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(visual); i++)
        { var child = VisualTreeHelper.GetChild(visual, i); if (child is ListBoxItem { Content: SearchPersonDraftRow row }) yield return row; else foreach (var nested in Realized(child)) yield return nested; }
    }
    private void Changed(object? sender, PropertyChangedEventArgs args) => Update();
    private void Update()
    {
        if (closing) return;
        bool editable = !external && !controller.IsBusy && !controller.HasHiddenConstraints;
        input.IsEnabled = list.IsEnabled = find.IsEnabled = all.IsEnabled = any.IsEnabled = every.IsEnabled = editable;
        delete.IsEnabled = editable && list.SelectedItems.Count > 0; ok.IsEnabled = !external && !controller.IsBusy;
        any.IsChecked = !controller.Every; every.IsChecked = controller.Every;
        hints.ItemsSource = controller.Candidates;
        popup.IsOpen = editable && !controller.HintsBusy && !controller.HasMore && controller.Candidates.Count > 1 && input.IsKeyboardFocusWithin;
        status.Text = viewError.Length > 0 ? viewError : controller.Status; status.ToolTip = status.Text;
    }
    internal Task<IReadOnlyDictionary<string, string>?> EditAsync() { Show(); return completion.Task; }
    /// <inheritdoc />
    public Task CloseOwnedAsync() { if (!closing) Close(); return completion.Task; }
    protected override async void OnClosing(CancelEventArgs args)
    {
        base.OnClosing(args); if (allowClose) return; args.Cancel = true; if (closing) return;
        closing = true; IsEnabled = false; popup.IsOpen = false; lifetime.Cancel(); controller.CancelHints(); controller.PropertyChanged -= Changed;
        foreach (var child in OwnedWindows.Cast<Window>().ToArray()) { if (child is IOwnedLookupWindow owned) await owned.CloseOwnedAsync(); else child.Close(); }
        var stopped = controller.DisposeAsync().AsTask(); await externalTask; await stopped; lifetime.Dispose();
        await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); });
    }
}
