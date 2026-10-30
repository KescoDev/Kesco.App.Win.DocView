using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Source SearchOptionsDialog shell: category headers, condition checkboxes, splitter, query summary and footer.</summary>
/// <remarks>Client baseline is 560×446. Results belong exclusively to the main DocGrid. Owned condition and save
/// Views are supplied by composition and edit detached drafts. This window awaits controller operations and
/// drains children/controller before closing. It performs no XML parsing, SQL, search predicates or I/O itself.</remarks>
internal sealed class SourceSearchWindow : Window, IOwnedLookupWindow
{
    private readonly FoundSearchViewModel controller;
    private readonly Func<Window, SearchCriterionEditSession, Task<IReadOnlyDictionary<string, string>?>> edit;
    private readonly Func<Window, FoundSearchViewModel, Task<bool>> save;
    private readonly string initialXml;
    private readonly bool reviewOnly;
    private readonly bool savedEdit;
    private readonly TabControl categories;
    private readonly ListBox options, summary;
    private readonly CheckBox inFound, addFound;
    private readonly Button clear, search, saveAs;
    private readonly TextBlock status;
    private readonly TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private SearchEditorDocument? rendered;
    private bool synchronizing, childOpen, closing, allowClose;
    /// <summary>Only a confirmed successful search closes with this receipt; main selects its own Found root.</summary>
    internal FoundSearchReceipt? SearchReceipt { get; private set; }
    /// <summary>Reviewed nested-picker query; this completion never updates the persisted Found set.</summary>
    internal FoundCriteriaSearch? ReadQuery { get; private set; }
    /// <summary>Confirmed save completion returns to the tree query identity, without writing Found.</summary>
    internal int? SavedQueryId { get; private set; }
    /// <summary>Original/current draft retained for the next search and the source zero-results retry flow.</summary>
    internal string DraftXml => controller.CriteriaDocument?.Xml ?? initialXml;
    /// <summary>Bounded displayed summary retained by a nested chooser after this window and controller close.</summary>
    internal string SummaryText => string.Join(Environment.NewLine, summary.Items.Cast<SummaryRow>().Select(x => x.Caption));
    /// <summary>Owns the modeless lifetime; completion follows child/controller drain and actual Closed.</summary>
    internal Task ShowAsync() { Show(); return completion.Task; }

    internal SourceSearchWindow(FoundSearchViewModel controller, string initialXml,
        Func<Window, SearchCriterionEditSession, Task<IReadOnlyDictionary<string, string>?>> edit,
        Func<Window, FoundSearchViewModel, Task<bool>> save, bool reviewOnly = false, bool savedEdit = false)
    {
        this.controller = controller; this.initialXml = initialXml; this.edit = edit; this.save = save; this.reviewOnly = reviewOnly; this.savedEdit = savedEdit;
        Title = "Поиск документа";         DesktopLanguagePresentation.Mark(this, Window.TitleProperty); Width = 576; Height = 485; MinWidth = 528; MinHeight = 456;
        FontFamily = new FontFamily("Microsoft Sans Serif"); FontSize = 11;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display); UseLayoutRounding = true; SnapsToDevicePixels = true;
        LegacyDialogFrame.HideResizeButtons(this);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        AutomationProperties.SetAutomationId(this, "Found.Window");
        var root = new Grid { Background = InterfaceBrushes.Control }; Content = root;
        status = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = InterfaceBrushes.Firebrick, Margin = new Thickness(4, 1, 4, 1) };
        var statusStyle = new Style(typeof(TextBlock));
        statusStyle.Triggers.Add(new Trigger { Property = TextBlock.TextProperty, Value = "", Setters = { new Setter(VisibilityProperty, Visibility.Collapsed) } });
        status.Style = statusStyle;
        root.RowDefinitions.Add(new() { Height = GridLength.Auto });
        root.RowDefinitions.Add(new() { Height = new GridLength(232), MinHeight = 60 });
        root.RowDefinitions.Add(new() { Height = new GridLength(3) });
        root.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star), MinHeight = 40 });
        root.RowDefinitions.Add(new() { Height = new GridLength(reviewOnly || savedEdit ? 0 : 24) });
        root.RowDefinitions.Add(new() { Height = new GridLength(40) });
        categories = new TabControl { BorderThickness = new Thickness(0), Padding = new Thickness(0) };
        // Source tabs occupy only their measured captions; no selected-content page is hosted here.
        var headers = new FrameworkElementFactory(typeof(SearchCategoryPanel), "Headers");
        headers.SetValue(Panel.IsItemsHostProperty, true);
        categories.Template = new ControlTemplate(typeof(TabControl)) { VisualTree = headers };
        AutomationProperties.SetAutomationId(categories, "Found.Categories"); root.Children.Add(categories);
        foreach (var group in SearchSourceCatalog.Categories)
        {
            var tab = new TabItem { Header = group.Caption, Tag = group.Id, Height = 18, Margin = new Thickness(0) };
            if (ExperimentalVisualTheme.Current == DocView.Infrastructure.InterfaceVariant.Legacy)
            {
                // Retain the header's measured size while positioning selected
                // and inactive captions through the existing theme template.
                var style = new Style(typeof(TabItem), tab.Style ?? TryFindResource(typeof(TabItem)) as Style);
                style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(6, 2, 6, 0)));
                style.Triggers.Add(new Trigger { Property = TabItem.IsSelectedProperty, Value = true,
                    Setters = { new Setter(Control.PaddingProperty, new Thickness(6, 0, 6, 2)) } });
                tab.Style = style;
            }
            else tab.Padding = new Thickness(6, 1, 6, 1);
            AutomationProperties.SetAutomationId(tab, $"Found.Category.{group.Id}"); categories.Items.Add(tab);
        }
        categories.SelectionChanged += async (_, args) =>
        {
            if (ReferenceEquals(args.Source, categories) && categories.Template.FindName("Headers", categories) is SearchCategoryPanel panel) panel.InvalidateArrange();
            if (!ReferenceEquals(args.Source, categories) || synchronizing || closing || childOpen || categories.SelectedItem is not TabItem { Tag: int id }) return;
            // Finish the native/UIA selection callback before busy state disables its owning selector.
            // A newer navigation supersedes this queued display-only request; no timer or polling is involved.
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
            if (closing || childOpen || controller.IsBusy || categories.SelectedItem is not TabItem { Tag: int current } || current != id) return;
            await controller.SelectCategoryAsync(id); Render(true);
        };
        options = new ListBox { BorderThickness = new Thickness(1), Background = InterfaceBrushes.Window };
        TypeSelectionWindow.Virtualize(options); CompletedDialogVisuals.WrapRows(options); AutomationProperties.SetAutomationId(options, "Found.Options"); var conditionsFrame = LegacySearchVisuals.ConditionsFrame(options); Grid.SetRow(conditionsFrame, 1); root.Children.Add(conditionsFrame);
        var checkbox = new FrameworkElementFactory(typeof(CheckBox));
        if (LegacySearchVisuals.CheckBoxStyle(conditionRow: true) is { } conditionCheckStyle)
            checkbox.SetValue(FrameworkElement.StyleProperty, conditionCheckStyle);
        checkbox.SetValue(Control.BackgroundProperty, InterfaceBrushes.Window);
        checkbox.SetBinding(ContentControl.ContentProperty, new Binding(nameof(ConditionRow.Caption)));
        checkbox.SetBinding(AutomationProperties.NameProperty, new Binding(nameof(ConditionRow.Caption)));
        checkbox.SetValue(ContentControl.ContentTemplateProperty, LegacyParityVisuals.WrappedCaption());
        checkbox.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, new Binding(nameof(ConditionRow.Selected)) { Mode = BindingMode.OneWay });
        checkbox.SetBinding(IsEnabledProperty, new Binding(nameof(ConditionRow.Editable)));
        checkbox.SetBinding(AutomationProperties.AutomationIdProperty, new Binding(nameof(ConditionRow.AutomationId)));
        // Source ListView rows measure 17px at 96 DPI. Retain growth for wrapped captions.
        var conditionStyle = new Style(typeof(ListBoxItem), options.ItemContainerStyle);
        conditionStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(0)));
        conditionStyle.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
        conditionStyle.Setters.Add(new Setter(FrameworkElement.MinHeightProperty, 17d));
        options.ItemContainerStyle = conditionStyle;
        checkbox.SetValue(FrameworkElement.MinHeightProperty, 17d);
        checkbox.SetValue(FrameworkElement.MarginProperty, new Thickness(4, 0, 0, 0));
        options.ItemTemplate = new DataTemplate { VisualTree = checkbox };
        // Observe state changes so keyboard, mouse and accessibility TogglePattern share the same workflow.
        // Binding initialization is ignored; only a change from the detached row snapshot edits the query.
        RoutedEventHandler conditionChanged = async (_, args) =>
        {
            if (synchronizing || closing || childOpen || controller.IsBusy || args.OriginalSource is not CheckBox { DataContext: ConditionRow row } control) return;
            bool selected = control.IsChecked == true;
            if (selected == row.Selected) return;
            await controller.SelectCriterionAsync(row.Name, selected); Render(true);
            status.Text = controller.CriteriaStatus;
            if (!closing && selected && !row.Selected && controller.CriteriaDocument?.Options.FirstOrDefault(x => x.Name == row.Name) is { } option)
                await EditAsync(option);
        };
        options.AddHandler(System.Windows.Controls.Primitives.ToggleButton.CheckedEvent, conditionChanged);
        options.AddHandler(System.Windows.Controls.Primitives.ToggleButton.UncheckedEvent, conditionChanged);
        var splitter = new GridSplitter { Height = 3, HorizontalAlignment = HorizontalAlignment.Stretch, ResizeDirection = GridResizeDirection.Rows, ResizeBehavior = GridResizeBehavior.PreviousAndNext };
        AutomationProperties.SetAutomationId(splitter, "Found.SummarySplitter"); Grid.SetRow(splitter, 2); root.Children.Add(splitter);
        DialogCaptions.Name(splitter, "Размер списка условий поиска");
        var description = new DockPanel { Background = InterfaceBrushes.Window }; Grid.SetRow(description, 3); root.Children.Add(description);
        CompletedDialogVisuals.BoundedText(status); AutomationProperties.SetAutomationId(status, "Found.Status"); DockPanel.SetDock(status, Dock.Bottom); description.Children.Add(status);
        summary = new ListBox { Background = InterfaceBrushes.Window, BorderThickness = new Thickness(1) };
        TypeSelectionWindow.Virtualize(summary); CompletedDialogVisuals.WrapRows(summary); AutomationProperties.SetAutomationId(summary, "Found.Summary"); description.Children.Add(LegacySearchVisuals.SummaryFrame(summary));
        var link = new FrameworkElementFactory(typeof(Button));
        link.SetBinding(ContentControl.ContentProperty, new Binding(nameof(SummaryRow.Caption)));
        link.SetBinding(AutomationProperties.NameProperty, new Binding(nameof(SummaryRow.Caption)));
        link.SetValue(ContentControl.ContentTemplateProperty, LegacyParityVisuals.WrappedCaption());
        link.SetBinding(AutomationProperties.AutomationIdProperty, new Binding(nameof(SummaryRow.AutomationId)));
        link.SetBinding(IsEnabledProperty, new Binding(nameof(SummaryRow.Editable)));
        link.SetValue(Control.BorderThicknessProperty, new Thickness(0)); link.SetValue(Control.BackgroundProperty, Brushes.Transparent);
        link.SetValue(Control.ForegroundProperty, InterfaceBrushes.Blue); link.SetValue(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch);
        var genericSummary = new DataTemplate { VisualTree = link };
        var code = new FrameworkElementFactory(typeof(SearchCodeSummaryView));
        code.SetBinding(SearchCodeSummaryView.SummaryProperty, new Binding(nameof(SummaryRow.CodeSummary)));
        code.SetBinding(SearchCodeSummaryView.CaptionProperty, new Binding(nameof(SummaryRow.Caption)));
        code.SetBinding(SearchCodeSummaryView.LinkIdProperty, new Binding(nameof(SummaryRow.AutomationId)));
        code.SetBinding(SearchCodeSummaryView.EditableProperty, new Binding(nameof(SummaryRow.Editable)));
        code.SetBinding(SearchCodeSummaryView.FixedProperty, new Binding(nameof(SummaryRow.Option) + ".Fixed"));
        summary.ItemTemplateSelector = new SummaryTemplateSelector(genericSummary, new DataTemplate { VisualTree = code });
        var summaryRows = new Style(typeof(ListBoxItem), summary.ItemContainerStyle);
        var codeRow = new DataTrigger { Binding = new Binding(nameof(SummaryRow.HasCodeSummary)), Value = true };
        codeRow.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(0)));
        codeRow.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
        codeRow.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(3)));
        summaryRows.Triggers.Add(codeRow); summary.ItemContainerStyle = summaryRows;
        summary.AddHandler(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, new RoutedEventHandler(async (_, args) =>
        { if (args.OriginalSource is Button { DataContext: SummaryRow row }) await EditAsync(row.Option); }));
        var modes = new Canvas(); Grid.SetRow(modes, 4); root.Children.Add(modes);
        inFound = DialogCaptions.Static(new CheckBox { Content = "Искать в найденном", Width = 140, Height = 24 }, ContentControl.ContentProperty);
        addFound = DialogCaptions.Static(new CheckBox { Content = "Добавить к найденному", Width = 160, Height = 24 }, ContentControl.ContentProperty);
        inFound.Style = addFound.Style = LegacySearchVisuals.CheckBoxStyle(conditionRow: false);
        inFound.Background = addFound.Background = InterfaceBrushes.Control;
        Canvas.SetLeft(inFound, 8); Canvas.SetLeft(addFound, 176); modes.Children.Add(inFound); modes.Children.Add(addFound);
        if (reviewOnly || savedEdit) modes.Visibility = Visibility.Collapsed;
        AutomationProperties.SetAutomationId(inFound, "Found.InFound"); AutomationProperties.SetAutomationId(addFound, "Found.AddFound");
        inFound.Checked += (_, _) => { addFound.IsChecked = false; controller.InvalidateXmlReview(); };
        addFound.Checked += (_, _) => { inFound.IsChecked = false; controller.InvalidateXmlReview(); };
        inFound.Unchecked += (_, _) => controller.InvalidateXmlReview(); addFound.Unchecked += (_, _) => controller.InvalidateXmlReview();
        var footer = new Grid(); Grid.SetRow(footer, 5); root.Children.Add(footer);
        clear = Action("Очистить", "Found.ClearCriteria", async () => { await controller.ClearCriteriaAsync(); Render(); });
        clear.Width = 75; clear.HorizontalAlignment = HorizontalAlignment.Left; clear.Margin = new Thickness(8, 0, 0, 0); footer.Children.Add(clear);
        var actions = new Canvas { Width = savedEdit ? 174 : 302, HorizontalAlignment = HorizontalAlignment.Right }; footer.Children.Add(actions);
        saveAs = Action("Сохранить запрос", savedEdit ? "Found.Save" : "Found.SaveAs", SaveAsync); Place(saveAs, savedEdit ? 91 : 174, savedEdit ? 75 : 120);
        search = Action("Искать", "Found.Search", SearchAsync); search.IsDefault = true; Place(search, 8, 75);
        var cancel = Action("Отмена", "Found.Close", () => { Close(); return Task.CompletedTask; }); cancel.IsCancel = true; Place(cancel, savedEdit ? 8 : 91, 75);
        if (savedEdit) { search.Visibility = Visibility.Collapsed; search.IsDefault = false; saveAs.IsDefault = true; }
        void Place(Button button, int x, int width) { button.Width = width; Canvas.SetLeft(button, x); Canvas.SetTop(button, 8); actions.Children.Add(button); }
        controller.PropertyChanged += Changed; Closed += (_, _) => completion.TrySetResult();
        Loaded += async (_, _) =>
        {
            await controller.LoadCriteriaAsync(initialXml); Render(true);
            if (controller.CriteriaDocument is null) status.Text = controller.CriteriaStatus;
            else if (controller.CriteriaDocument.RootAttributes.GetValueOrDefault("title") is { Length: > 0 } title) Title = title;
            if (!closing && controller.CriteriaDocument?.Options.FirstOrDefault(x => x.Attributes.GetValueOrDefault("open") == "true") is { } opened)
            {
                await controller.ApplyCriterionAsync(opened.Index, opened.Name, new Dictionary<string, string> { ["open"] = "false" });
                if (!closing && controller.CriteriaDocument?.Options.FirstOrDefault(x => x.Index == opened.Index) is { } current) await EditAsync(current);
            }
        };
    }

    private sealed record ConditionRow(string Name, string Caption, bool Selected, bool Editable)
    { public string AutomationId => "Found.Option." + Name; }
    private sealed record SummaryRow(SearchEditorOption Option, string Caption, bool Editable, SearchDocumentCodeSummary? CodeSummary = null)
    { public string AutomationId => "Found.Summary." + Option.Index; public bool HasCodeSummary => CodeSummary is not null; }
    private sealed class SummaryTemplateSelector(DataTemplate generic, DataTemplate code) : DataTemplateSelector
    { public override DataTemplate SelectTemplate(object item, DependencyObject container) => item is SummaryRow { HasCodeSummary: true } ? code : generic; }
    private Button Action(string caption, string id, Func<Task> action)
    {
        var button = new Button { Content = caption, Height = 23 }; DesktopLanguagePresentation.Mark(button, System.Windows.Controls.Button.ContentProperty);
        AutomationProperties.SetAutomationId(button, id);
        button.Click += async (_, _) => { if (!closing && !childOpen) await action(); };
        return LegacySearchVisuals.SearchAction(button);
    }
    private void Changed(object? sender, PropertyChangedEventArgs args) => Render();
    /// <summary>Rebuilds bounded row models only on a changed draft; virtualized controls realize visible rows lazily.</summary>
    private void Render(bool force = false)
    {
        if (closing) return;
        bool enabled = !childOpen && !controller.IsBusy;
        bool hasConditions = controller.CriteriaDocument is { Options.Count: > 0 };
        categories.IsEnabled = options.IsEnabled = summary.IsEnabled = enabled;
        clear.IsEnabled = enabled && hasConditions;
        search.IsEnabled = enabled && controller.CriteriaDocument is not null && (controller.RequiresReconciliation || controller.CanSearch && hasConditions);
        search.Content = controller.RequiresReconciliation ? "Проверить" : "Искать";
        saveAs.IsEnabled = enabled && controller.SupportsSavedQueries && (savedEdit || hasConditions || controller.SavedRequiresReconciliation);
        inFound.IsEnabled = addFound.IsEnabled = enabled && hasConditions;
        saveAs.Content = controller.SavedRequiresReconciliation ? "Проверить" : savedEdit ? "Сохранить" : controller.OpenedQuery is null ? "Сохранить запрос" : "Сохранить как ...";
        if (!force && ReferenceEquals(rendered, controller.CriteriaDocument)) return;
        rendered = controller.CriteriaDocument;
        synchronizing = true;
        try
        {
            categories.SelectedIndex = controller.CriteriaCategory;
            options.ItemsSource = SearchSourceCatalog.InCategory(controller.CriteriaCategory).Select(source =>
                new ConditionRow(source.Name, source.Caption, rendered?.Options.Any(x => x.Name == source.Name) == true,
                    rendered?.Options.Any(x => x.Name == source.Name && x.Fixed) != true)).ToArray();
            summary.ItemsSource = rendered?.Options.Select(option =>
            {
                var source = SearchSourceCatalog.Find(option.Name);
                var descriptor = SearchCriterionCatalog.Find(option.Name);
                if (SearchDocumentCodeSummaryFormatter.TryFormat(option) is { } codeSummary)
                    return new SummaryRow(option, (option.Fixed ? "🔒 " : "") + codeSummary.Caption,
                        !option.Fixed && source?.LegacyEditor is not null, codeSummary);
                string fields = string.Join("; ", (descriptor?.Fields ?? []).Where(field => option.Attributes.TryGetValue(field.Attribute, out var value) && value.Length > 0)
                    .Select(field =>
                    {
                        string value = option.Attributes[field.Attribute];
                        string display = field.Choices?.FirstOrDefault(x => x.Value == value)?.Caption ?? value;
                        return field.Caption + ": " + (display.Length > 160 ? display[..160] + "…" : display);
                    }));
                return new SummaryRow(option, (option.Fixed ? "🔒 " : "") + (source?.Caption ?? option.Name) + (fields.Length == 0 ? "" : ": " + fields),
                    !option.Fixed && source?.LegacyEditor is not null);
            }).ToArray();
        }
        finally { synchronizing = false; }
    }
    private async Task EditAsync(SearchEditorOption option)
    {
        if (closing || childOpen || controller.IsBusy || SearchSourceCatalog.Find(option.Name)?.LegacyEditor is null || controller.BeginCriterionEdit(option.Index) is not { } session) return;
        childOpen = true; Render();
        try
        {
            var patch = await edit(this, session);
            if (!closing && patch is not null) await controller.CompleteCriterionEditAsync(session, patch);
        }
        finally { childOpen = false; if (!closing) { Render(true); status.Text = controller.CriteriaStatus; } }
    }
    private async Task SearchAsync()
    {
        if (controller.RequiresReconciliation && !controller.IsBusy)
        { await controller.RefreshAsync(); if (!closing) { status.Text = controller.Status; Render(); } return; }
        if (!controller.CanSearch) return;
        var mode = inFound.IsChecked == true ? FoundSearchMode.Intersect : addFound.IsChecked == true ? FoundSearchMode.Add : FoundSearchMode.Replace;
        if (reviewOnly) await controller.ReviewXmlForSelectionAsync(DraftXml);
        else await controller.SearchXmlAsync(DraftXml, mode);
        if (closing) return;
        if (controller.CanConfirmXml)
        {
            childOpen = true; Render();
            bool answer;
            try { answer = await new SearchDecisionWindow(controller.Status, controller.XmlReview) { Owner = this }.AskAsync(); }
            finally { childOpen = false; Render(); }
            if (closing) return;
            if (answer) await controller.ConfirmXmlSearchAsync(); else controller.InvalidateXmlReview();
        }
        if (!closing && reviewOnly && controller.ReviewedReadQuery is { } query)
        { ReadQuery = query; Close(); }
        else if (!closing && !reviewOnly && controller.Receipt is { } receipt && !controller.RequiresReconciliation)
        { SearchReceipt = receipt; Close(); }
        else if (!closing) status.Text = controller.Status;
    }
    private async Task SaveAsync()
    {
        if (controller.SavedRequiresReconciliation) { await controller.RefreshSavedAsync(); status.Text = controller.SavedStatus; Render(); return; }
        childOpen = true; Render();
        try
        {
            bool saved;
            if (savedEdit)
            {
                long version = controller.SavedWriteVersion;
                if (controller.OpenedQuery is not { } source) { status.Text = "Запрос изменён или удалён. Откройте его заново."; return; }
                await controller.SaveQueryAsync(source.Name, DraftXml);
                if (!closing && controller.CanConfirmSavedChange && await new SearchDecisionWindow(controller.SavedStatus) { Owner = this }.AskAsync())
                    await controller.ConfirmSavedChangeAsync();
                saved = controller.SavedWriteVersion > version && !controller.SavedRequiresReconciliation;
            }
            else saved = await save(this, controller);
            if (saved && !closing && controller.OpenedQuery is { } query)
            { SavedQueryId = query.Id; Close(); }
        }
        finally { childOpen = false; if (!closing) { status.Text = controller.SavedStatus; Render(); } }
    }
    /// <summary>Drains all owned dialogs and the serialized search before releasing subscriptions; no late child reopens the window.</summary>
    protected override async void OnClosing(CancelEventArgs args)
    {
        base.OnClosing(args); if (allowClose) return; args.Cancel = true; if (closing) return;
        activationReturn ??= new(this); activationReturn.Capture();
        closing = true; IsEnabled = false; controller.Cancel();
        foreach (var child in OwnedWindows.Cast<Window>().ToArray())
        { if (child is IOwnedLookupWindow owned) await owned.CloseOwnedAsync(); else child.Close(); }
        await controller.DisposeAsync(); controller.PropertyChanged -= Changed;
        await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); });
    }
    /// <inheritdoc />
    public Task CloseOwnedAsync() { if (!closing) Close(); return completion.Task; }
    private OwnedSearchActivation? activationReturn;
    protected override void OnClosed(EventArgs args)
    { base.OnClosed(args); activationReturn?.ReturnAfterClosed(); }
}
