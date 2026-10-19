using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Presentation.Wpf;

/// <summary>Пассивное немодальное представление поиска и размещений документа; вызывает контроллер MVVM без БД и предметной логики.</summary>
/// <remarks>Owns an optional folder-name child window. Closing asynchronously cancels/drains controller and child before unsubscribing.</remarks>
internal sealed class DocumentWorkWindow : Window, IOwnedLookupWindow
{
    private readonly DocumentWorkViewModel controller;
    private readonly ILogger logger;
    private readonly TextBox code;
    private readonly TextBlock title, status;
    private readonly ListBox targets, locations;
    private readonly Button load, add, create;
    private FolderNameWindow? child;
    private OwnedChildWindowClosure? childClosure;
    private Task childOutcome = Task.CompletedTask;
    private Exception? childFailure;
    private bool closing;
    private readonly SearchWindowShutdown shutdown;

    /// <summary>Целиком в C# строит поиск кода, текущие места только для чтения и элементы назначения и добавления.</summary>
    internal DocumentWorkWindow(DocumentWorkViewModel controller, int? documentId, ILogger? logger = null)
    {
        LegacyParityVisuals.Dialog(this);
        this.controller = controller; this.logger = logger ?? NullLogger<DocumentWorkViewModel>.Instance; DataContext = controller;
        shutdown = new(CleanupAsync, action => Dispatcher.BeginInvoke(action), Close);
        Closed += (_, _) => shutdown.NotifyClosed();
        Title = "Документ в работе";         DesktopLanguagePresentation.Mark(this, Window.TitleProperty); Width = 650; Height = 590; MinWidth = 500; MinHeight = 430;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
        AutomationProperties.SetAutomationId(this, "DocumentWork.Window");
        var layout = new DockPanel { Margin = new Thickness(16) };
        var lookup = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        load = Button("Найти / обновить", "Load"); DockPanel.SetDock(load, Dock.Right); lookup.Children.Add(load);
        lookup.Children.Add(DialogCaptions.Static(new TextBlock { Text = "Код документа: ", VerticalAlignment = VerticalAlignment.Center }, TextBlock.TextProperty));
        code = new TextBox { Text = documentId?.ToString(CultureInfo.InvariantCulture) ?? "", Padding = new Thickness(4), MaxLength = 10 };
        AutomationProperties.SetAutomationId(code, "DocumentWork.Code"); lookup.Children.Add(code);
        DialogCaptions.Name(code, "Код документа");
        DockPanel.SetDock(lookup, Dock.Top); layout.Children.Add(lookup);
        title = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) };
        AutomationProperties.SetAutomationId(title, "DocumentWork.Title"); DockPanel.SetDock(title, Dock.Top); layout.Children.Add(title);
        var footer = new StackPanel(); DockPanel.SetDock(footer, Dock.Bottom); layout.Children.Add(footer);
        status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 10) };
        AutomationProperties.SetAutomationId(status, "DocumentWork.Status"); footer.Children.Add(status);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        create = Button("Создать папку…", "CreateFolder"); add = Button("Добавить в работу", "Add"); var close = Button("Закрыть", "Close"); close.IsCancel = true;
        buttons.Children.Add(create); buttons.Children.Add(add); buttons.Children.Add(close); footer.Children.Add(buttons);
        var body = new Grid(); body.RowDefinitions.Add(new() { Height = GridLength.Auto }); body.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star) });
        body.RowDefinitions.Add(new() { Height = GridLength.Auto }); body.RowDefinitions.Add(new() { Height = new GridLength(2, GridUnitType.Star) });
        body.Children.Add(DialogCaptions.Static(new TextBlock { Text = "Текущие расположения", Margin = new Thickness(0, 0, 0, 4) }, TextBlock.TextProperty));
        locations = new ListBox(); AutomationProperties.SetAutomationId(locations, "DocumentWork.Locations"); Grid.SetRow(locations, 1); body.Children.Add(locations);
        var label = DialogCaptions.Static(new TextBlock { Text = "Папка для добавления", Margin = new Thickness(0, 10, 0, 4) }, TextBlock.TextProperty); Grid.SetRow(label, 2); body.Children.Add(label);
        targets = new ListBox { DisplayMemberPath = nameof(FolderDestination.Caption) }; AutomationProperties.SetAutomationId(targets, "DocumentWork.Targets");
        var style = new Style(typeof(ListBoxItem)); style.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty, new Binding(nameof(FolderDestination.AutomationId))));
        targets.ItemContainerStyle = style; Grid.SetRow(targets, 3); body.Children.Add(targets);
        foreach (var list in new[] { targets, locations }) { VirtualizingPanel.SetIsVirtualizing(list, true); VirtualizingPanel.SetVirtualizationMode(list, VirtualizationMode.Recycling); }
        layout.Children.Add(body); Content = layout;
        load.Click += async (_, _) => await controller.LoadAsync(code.Text);
        add.Click += async (_, _) => { if (targets.SelectedItem is FolderDestination target) await controller.AddAsync(target.Key); };
        create.Click += (_, _) => OpenCreate(); close.Click += (_, _) => Close();
        targets.SelectionChanged += (_, _) => UpdateState(); controller.PropertyChanged += Changed;
        Loaded += async (_, _) => { code.Focus(); if (documentId.HasValue) await controller.LoadAsync(code.Text); };
        UpdateState();
    }
    private static Button Button(string caption, string id)
    {
        var button = new Button { Content = caption, Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(5, 0, 0, 0) };
        AutomationProperties.SetAutomationId(button, "DocumentWork." + id); return button;
    }
    private void Changed(object? sender, PropertyChangedEventArgs args) => UpdateState();
    private void UpdateState()
    {
        if (!ReferenceEquals(targets.ItemsSource, controller.Destinations))
        {
            var selected = (targets.SelectedItem as FolderDestination)?.Key;
            targets.ItemsSource = controller.Destinations;
            targets.SelectedItem = controller.Destinations.FirstOrDefault(x => x.Key == selected);
        }
        locations.ItemsSource = controller.Locations; title.Text = controller.State?.Title ?? "";
        status.Text = controller.IsBusy ? "Выполняется операция…" : controller.Status;
        bool available = !closing && !controller.IsBusy && controller.FolderEditor is null;
        load.IsEnabled = code.IsEnabled = available;
        targets.IsEnabled = available && !controller.RequiresRefresh;
        add.IsEnabled = available && targets.SelectedItem is FolderDestination target && controller.CanAddTo(target.Key);
        create.IsEnabled = !closing && controller.CanCreateFolderAt((targets.SelectedItem as FolderDestination)?.Key);
    }
    /// <summary>Передаёт создание существующему редактору папок MVVM, затем наблюдает результат и перезагружает состояние назначения.</summary>
    private void OpenCreate()
    {
        if (targets.SelectedItem is not FolderDestination target) return;
        var editor = controller.BeginCreateFolder(target.Key);
        var window = new FolderNameWindow(editor, create: true, logger: logger) { Owner = this }; child = window;
        var closure = new OwnedChildWindowClosure(window.FinishAsync, window.Close,
            () => controller.CompleteCreateFolderAsync(editor)); childClosure = closure;
        window.Closed += ActualClosed;
        void ActualClosed(object? sender, EventArgs args) => closure.NotifyClosed();
        childOutcome = ObserveChildAsync();
        async Task ObserveChildAsync()
        {
            try
            {
                await closure.Closed;
                await closure.FinishAndCloseAsync();
                if (!closing && editor.SavedFolder is { } saved) targets.SelectedItem = controller.Destinations.FirstOrDefault(x => x.Key == saved.Key);
            }
            catch (Exception error) { childFailure = error; }
            finally
            {
                window.Closed -= ActualClosed;
                if (ReferenceEquals(child, window)) { child = null; childClosure = null; }
                if (!closing) { UpdateState(); if (childFailure is not null) status.Text = "Не удалось завершить окно папки. Обновите данные."; }
            }
        }
        window.Show(); UpdateState();
    }
    /// <summary>Наблюдает всю выполняемую работу и закрывает собственного ребёнка без блокировки Dispatcher.</summary>
    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e); if (!e.Cancel) e.Cancel = !shutdown.RequestClose();
    }
    /// <summary>Поиск-владелец ожидает завершение контроллера и фактическое закрытие ребёнка и окна до освобождения служб.</summary>
    public Task CloseOwnedAsync() { if (!closing) Close(); return shutdown.Completion; }
    /// <summary>Обычное пользовательское закрытие и закрытие владельцем предоставляют его наблюдателю одну задачу фактического закрытия и завершения.</summary>
    internal Task Completion => shutdown.Completion;
    private async Task CleanupAsync()
    {
        closing = true; IsEnabled = false; controller.PropertyChanged -= Changed;
        await SearchWindowShutdown.DrainAllAsync(() => controller.DisposeAsync().AsTask(),
            CloseChildAsync, async () => { await childOutcome; if (childFailure is { } failure) throw failure; });
    }
    private async Task CloseChildAsync()
    {
        if (childClosure is { } closure) await closure.FinishAndCloseAsync();
    }
}
