using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Собственное представление списка правил взамен PropertiesFolderRuleViewDialog с его списком и группировкой команд.</summary>
/// <remarks>Created from an authorized non-root work folder. The portable controller owns all reads/writes;
/// this View owns modeless editor/scope children, virtualizes the current page and drains them on close.</remarks>
internal sealed class FolderRulesWindow : Window, IOwnedLookupWindow
{
    private readonly FolderRulesViewModel controller;
    private readonly Func<LookupKind, string, LookupViewModel> lookup;
    private readonly Func<Window, string, CancellationToken, Task<DocumentDetails?>> chooseDocument;
    private readonly DataGrid rules = new();
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button create, edit, delete, apply, previous, next, refresh;
    private readonly TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private IOwnedLookupWindow? child;
    private Task childTask = Task.CompletedTask;
    private bool closing, allowClose;

    internal FolderRulesWindow(FolderRulesViewModel controller, Func<LookupKind, string, LookupViewModel> lookup,
        Func<Window, string, CancellationToken, Task<DocumentDetails?>> chooseDocument)
    {
        this.controller = controller; this.lookup = lookup; this.chooseDocument = chooseDocument;
        Title = $"Правила папки «{controller.Caption}»"; Width = 423; Height = 359; MinWidth = 423; MinHeight = 300;
        ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        LegacyParityVisuals.Dialog(this);
        AutomationProperties.SetAutomationId(this, "FolderRules.Window");
        var body = new DockPanel { Margin = new Thickness(8) }; Content = body;
        var heading = new TextBlock { Text = $"Правила размещения документов в папке «{controller.Caption}»", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
        CompletedDialogVisuals.BoundedText(heading); DockPanel.SetDock(heading, Dock.Top); body.Children.Add(heading);
        var footer = new StackPanel(); DockPanel.SetDock(footer, Dock.Bottom); body.Children.Add(footer);
        var paging = new WrapPanel { Margin = new Thickness(0, 8, 0, 4) }; footer.Children.Add(paging);
        refresh = Button("Обновить", "FolderRules.Refresh", () => controller.LoadAsync(controller.Offset));
        previous = Button("Предыдущие", "FolderRules.Previous", () => controller.LoadAsync(Math.Max(0, controller.Offset - 100)));
        next = Button("Следующие", "FolderRules.Next", () => controller.LoadAsync(controller.Offset + 100));
        paging.Children.Add(refresh); paging.Children.Add(previous); paging.Children.Add(next);
        CompletedDialogVisuals.BoundedText(status); AutomationProperties.SetAutomationId(status, "FolderRules.Status"); footer.Children.Add(status);
        var commands = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) }; footer.Children.Add(commands);
        create = Button("Создать…", "FolderRules.Create", () => OpenEditorAsync(null));
        edit = Button("Изменить…", "FolderRules.Edit", () => OpenEditorAsync(rules.SelectedItem as FolderRuleSnapshot));
        delete = Button("Удалить", "FolderRules.Delete", DeleteAsync);
        apply = Button("Применить…", "FolderRules.Apply", OpenApplyAsync);
        foreach (var button in new[] { create, edit, delete, apply }) commands.Children.Add(button);
        commands.Children.Add(Button("Закрыть", "FolderRules.Close", () => { Close(); return Task.CompletedTask; }));
        rules.AutoGenerateColumns = false; rules.IsReadOnly = true; rules.SelectionMode = DataGridSelectionMode.Extended;
        rules.EnableRowVirtualization = true; rules.EnableColumnVirtualization = true;
        rules.CanUserAddRows = false; rules.CanUserDeleteRows = false; rules.CanUserSortColumns = false;
        VirtualizingPanel.SetVirtualizationMode(rules, VirtualizationMode.Recycling); VirtualizingPanel.SetCacheLength(rules, new VirtualizationCacheLength(0));
        ScrollViewer.SetCanContentScroll(rules, true); AutomationProperties.SetAutomationId(rules, "FolderRules.List");
        rules.Columns.Add(DialogCaptions.Static(new DataGridTextColumn { Header = "Правило", Binding = new Binding("Definition.Name"), ElementStyle = CompletedDialogVisuals.CaptionCell("Definition.Name"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) }, System.Windows.Controls.DataGridColumn.HeaderProperty));
        rules.Columns.Add(DialogCaptions.Static(new DataGridTextColumn { Header = "Режим", Binding = new Binding("Definition.Mode") { Converter = new ModeCaption() }, Width = 110 }, System.Windows.Controls.DataGridColumn.HeaderProperty));
        var style = new Style(typeof(DataGridRow)); style.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty,
            new Binding(nameof(FolderRuleSnapshot.Id)) { StringFormat = "FolderRule.Item.{0}" })); rules.RowStyle = style;
        style.Setters.Add(new Setter(AutomationProperties.NameProperty, new Binding("Definition.Name")));
        body.Children.Add(rules); rules.SelectionChanged += (_, _) => Render();
        rules.MouseDoubleClick += async (_, _) => { if (edit.IsEnabled) await TrackChildAsync(() => OpenEditorAsync(rules.SelectedItem as FolderRuleSnapshot)); };
        controller.PropertyChanged += Changed; Loaded += async (_, _) => await controller.LoadAsync();
        Closed += (_, _) => completion.TrySetResult(); Render();
    }
    internal Task ShowAsync() { Show(); return completion.Task; }
    public Task CloseOwnedAsync() { if (!closing) Close(); return completion.Task; }
    private Button Button(string caption, string id, Func<Task> action)
    {
        var button = new Button { Content = caption, Padding = new Thickness(5, 2, 5, 2), MinHeight = 23, Margin = new Thickness(0, 0, 3, 3) }; DesktopLanguagePresentation.Mark(button, System.Windows.Controls.Button.ContentProperty);
        AutomationProperties.SetAutomationId(button, id);
        button.Click += async (_, _) => { if (!closing && child is null) await TrackChildAsync(action); }; return button;
    }
    private async Task TrackChildAsync(Func<Task> action)
    {
        childTask = RunAsync(); await childTask;
        async Task RunAsync()
        { try { await action(); } catch (Exception) { if (!closing) status.Text = "Не удалось открыть действие. Обновите список."; } finally { Render(); } }
    }
    private async Task OpenEditorAsync(FolderRuleSnapshot? original)
    {
        var draft = controller.BeginEdit(original);
        var view = new FolderRuleEditorWindow(controller, draft, lookup, chooseDocument) { Owner = this };
        child = view; Render();
        try { await view.ShowAsync(); } finally { child = null; controller.CancelEdit(draft); }
    }
    private async Task OpenApplyAsync()
    {
        if (rules.SelectedItem is not FolderRuleSnapshot rule) return;
        await controller.BeginApplyAsync(rule); if (closing) { controller.CancelApply(); return; }
        var view = new FolderRuleApplyWindow(controller) { Owner = this }; child = view; Render();
        try { await view.ShowAsync(); } finally { child = null; controller.CancelApply(); }
    }
    private async Task DeleteAsync()
    {
        var selected = rules.SelectedItems.Cast<FolderRuleSnapshot>().ToArray(); if (selected.Length == 0) return;
        var confirm = new SearchDecisionWindow($"Удалить выбранные правила ({selected.Length})? Документы останутся в папках.") { Owner = this };
        child = confirm; Render();
        try { if (await confirm.AskAsync() && !closing) await controller.DeleteAsync(selected); }
        finally { child = null; }
    }
    private void Changed(object? sender, PropertyChangedEventArgs args) => Render();
    private void Render()
    {
        if (!ReferenceEquals(rules.ItemsSource, controller.Items)) rules.ItemsSource = controller.Items;
        status.Text = controller.IsBusy ? "Выполняется операция…" : controller.Status;
        bool idle = !closing && child is null && !controller.IsBusy;
        create.IsEnabled = idle && !controller.IsUncertain; edit.IsEnabled = apply.IsEnabled = create.IsEnabled && rules.SelectedItems.Count == 1;
        delete.IsEnabled = create.IsEnabled && rules.SelectedItems.Count > 0; refresh.IsEnabled = idle;
        previous.IsEnabled = idle && controller.Offset > 0; next.IsEnabled = idle && controller.HasMore;
    }
    protected override async void OnClosing(CancelEventArgs args)
    {
        base.OnClosing(args); if (allowClose) return; args.Cancel = true; if (closing) return;
        closing = true; IsEnabled = false; controller.CancelCurrent();
        try { if (child is not null) await child.CloseOwnedAsync(); await childTask; await controller.DisposeAsync(); controller.PropertyChanged -= Changed; }
        finally { await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); }); }
    }
    /// <summary>Форматирует переносимое направление для списка без сериализации правила и изменения условий.</summary>
    private sealed class ModeCaption : IValueConverter
    {
        public object Convert(object value, Type target, object parameter, System.Globalization.CultureInfo culture) =>
            value is FolderRuleMode.Sent ? "Отправка" : "Получение";
        public object ConvertBack(object value, Type target, object parameter, System.Globalization.CultureInfo culture) => throw new NotSupportedException();
    }
}
