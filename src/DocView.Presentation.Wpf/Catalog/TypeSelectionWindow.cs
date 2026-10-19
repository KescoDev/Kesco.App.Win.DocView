using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Общий контракт управляемого закрытия и завершения представлений справочников для владельца поискового окна.</summary>
internal interface IOwnedLookupWindow
{
    /// <summary>Отменяет собственные чтения и дочерние окна и завершается только после фактического Closed.</summary>
    Task CloseOwnedAsync();
}

/// <summary>Исходная компоновка ТипДокументаSearchForm: выбранный список, выбор и удаление справа, унаследованные OK/Cancel снизу.</summary>
/// <remarks>The B08 criterion opens this detached editor. An empty draft immediately opens SelectTypeDialog's
/// replacement; this parent hides until that child closes. Visible selected names load in bounded chunks.
/// Lists virtualize, no XML changes before OK, and close drains the owned chooser/controller before completion.</remarks>
internal sealed class TypeSelectionWindow : Window, IOwnedLookupWindow
{
    private readonly LookupViewModel controller;
    private readonly ListBox selected;
    private readonly Button choose, remove, apply;
    private readonly TextBlock status;
    private readonly HashSet<int> requestedNames = [];
    private readonly TaskCompletionSource<string?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private DocumentTypePickerWindow? child;
    private bool closing, allowClose, loadingNames, initialized;
    private string? result;
    internal TypeSelectionWindow(LookupViewModel controller)
    {
        this.controller = controller; Title = "Тип документа"; DesktopLanguagePresentation.Mark(this, Window.TitleProperty); Width = 426; Height = 190; MinWidth = 426; MinHeight = 190;
        FontFamily = new FontFamily("Microsoft Sans Serif"); FontSize = 11; Background = InterfaceBrushes.Control; ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterOwner; LegacyDialogFrame.HideResizeButtons(this);
        AutomationProperties.SetAutomationId(this, "Lookup.Types.Window");
        var layout = new Grid(); layout.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star) }); layout.RowDefinitions.Add(new() { Height = GridLength.Auto }); Content = layout;
        var body = new Grid(); body.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) }); body.ColumnDefinitions.Add(new() { Width = new GridLength(82) }); layout.Children.Add(body);
        selected = new ListBox { ItemsSource = controller.Selected, DisplayMemberPath = nameof(LookupSelection.DisplayCaption), SelectionMode = SelectionMode.Extended, Margin = new Thickness(8, 8, 8, 8) };
        AutomationProperties.SetAutomationId(selected, "Lookup.Selected"); Virtualize(selected); body.Children.Add(selected);
        var rowStyle = new Style(typeof(ListBoxItem)); rowStyle.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty, new Binding(nameof(LookupSelection.Id)) { StringFormat = "Lookup.Selected.{0}" }));
        rowStyle.Setters.Add(new Setter(AutomationProperties.NameProperty, new Binding(nameof(LookupSelection.DisplayCaption)))); CompletedDialogVisuals.FullCaption(rowStyle, nameof(LookupSelection.DisplayCaption)); selected.ItemContainerStyle = rowStyle;
        var actions = new StackPanel { Margin = new Thickness(0, 8, 7, 0) }; Grid.SetColumn(actions, 1); body.Children.Add(actions);
        choose = Action("Выбрать", "Lookup.Choose", ShowPickerAsync); actions.Children.Add(choose);
        remove = Action("Удалить", "Lookup.Remove", () => { foreach (var item in selected.SelectedItems.Cast<LookupSelection>().ToArray()) controller.Remove(item); return Task.CompletedTask; }); remove.Margin = new Thickness(0, 9, 0, 0); actions.Children.Add(remove);
        var footer = new Grid(); footer.RowDefinitions.Add(new() { Height = GridLength.Auto }); footer.RowDefinitions.Add(new() { Height = new GridLength(40) }); Grid.SetRow(footer, 1); layout.Children.Add(footer);
        status = new TextBlock { Margin = new Thickness(8, 2, 8, 2), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center }; CompletedDialogVisuals.BoundedText(status); AutomationProperties.SetAutomationId(status, "Lookup.Status"); footer.Children.Add(status);
        var footerActions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 7, 9) }; Grid.SetRow(footerActions, 1); footer.Children.Add(footerActions);
        apply = Action("OK", "Lookup.Apply", () => { try { result = controller.BuildValue(); Close(); } catch (ArgumentException error) { status.Text = error.Message; } return Task.CompletedTask; }); apply.IsDefault = true; footerActions.Children.Add(apply);
        var cancel = Action("Отмена", "Lookup.Cancel", () => { Close(); return Task.CompletedTask; }); cancel.IsCancel = true; cancel.Margin = new Thickness(5, 0, 0, 0); footerActions.Children.Add(cancel);
        selected.SelectionChanged += (_, _) => Update();
        selected.ItemContainerGenerator.StatusChanged += async (_, _) => { if (selected.ItemContainerGenerator.Status == GeneratorStatus.ContainersGenerated) await ResolveVisibleNamesAsync(); };
        selected.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(async (_, _) => await ResolveVisibleNamesAsync()));
        controller.PropertyChanged += Changed; Closed += (_, _) => completion.TrySetResult(result);
        Loaded += async (_, _) => { if (initialized) return; initialized = true; if (controller.Selected.Count == 0) await ShowPickerAsync(); else await ResolveVisibleNamesAsync(); }; Update();
    }
    /// <summary>Показывает собственный отделённый редактор выбранных типов и ожидает фактическое закрытие.</summary>
    internal Task<string?> PickAsync() { Show(); return completion.Task; }
    private Button Action(string caption, string id, Func<Task> run)
    { var button = new Button { Content = caption, Width = 75, Height = 23 }; DesktopLanguagePresentation.Mark(button, System.Windows.Controls.Button.ContentProperty); AutomationProperties.SetAutomationId(button, id); button.Click += async (_, _) => { if (!closing) await run(); }; return button; }
    private async Task ShowPickerAsync()
    {
        if (closing || child is not null) return; var picker = new DocumentTypePickerWindow(controller.CreateTypePicker()) { Owner = this }; child = picker; Hide(); Update();
        try { var choice = await picker.PickAsync(); if (!closing && choice is not null) controller.AddType(choice); }
        finally { child = null; if (!closing) { Show(); Activate(); Update(); await ResolveVisibleNamesAsync(); } }
    }
    /// <summary>Обходит только созданные контейнеры списка; чтение имён не перечисляет и не загружает весь справочник и набор выбранных названий.</summary>
    private async Task ResolveVisibleNamesAsync()
    {
        if (closing || loadingNames || !IsVisible) return;
        var visible = Realized(selected).Where(x => x.Id is > 0 && !requestedNames.Contains(x.Id.Value)).Take(100).ToArray(); if (visible.Length == 0) return;
        foreach (var item in visible) requestedNames.Add(item.Id!.Value); loadingNames = true;
        try { await controller.ResolveTypeNamesAsync(visible); } finally { loadingNames = false; }
    }
    private static IEnumerable<LookupSelection> Realized(DependencyObject visual)
    { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(visual); i++) { var child = VisualTreeHelper.GetChild(visual, i); if (child is ListBoxItem item && item.Content is LookupSelection selection) yield return selection; else foreach (var value in Realized(child)) yield return value; } }
    internal static void Virtualize(ItemsControl list)
    { VirtualizingPanel.SetIsVirtualizing(list, true); VirtualizingPanel.SetVirtualizationMode(list, VirtualizationMode.Recycling); VirtualizingPanel.SetCacheLength(list, new VirtualizationCacheLength(0)); ScrollViewer.SetCanContentScroll(list, true); }
    private void Changed(object? sender, PropertyChangedEventArgs args) => Update();
    private void Update() { choose.IsEnabled = !closing && child is null; remove.IsEnabled = !closing && child is null && selected.SelectedItems.Count > 0; apply.IsEnabled = !closing && child is null; selected.ToolTip = controller.Status; }
    /// <inheritdoc />
    public async Task CloseOwnedAsync() { if (!closing) Close(); await completion.Task; }
    /// <summary>Закрытие владельца сначала отменяет собственный выбор скрытого родителя; позднее завершение ребёнка не открывает его заново.</summary>
    protected override async void OnClosing(CancelEventArgs args)
    {
        base.OnClosing(args); if (allowClose) return; args.Cancel = true; if (closing) return; closing = true; IsEnabled = false;
        try { if (child is { } owned) await owned.CloseOwnedAsync(); await controller.DisposeAsync(); controller.PropertyChanged -= Changed; }
        finally { await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); }, System.Windows.Threading.DispatcherPriority.Background); }
    }
}
