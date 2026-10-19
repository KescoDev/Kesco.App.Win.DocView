using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using DocView.Application;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Отдельная таблица документов исходной компоновки над отложенно загружаемой таблицей изображений с явными OK/Cancel.</summary>
/// <remarks>The save desktop owns the modeless window and finite request; the portable model owns reads
/// and fresh acceptance. This view performs no catalog queries, editing disposition, save or deletion.
/// Cancel/X/Escape returns no selection and observes actual read/command drain before HWND closure.</remarks>
internal sealed class DocumentSaveTargetWindow : Window, IOwnedLookupWindow
{
    private readonly DocumentSaveTargetViewModel model;
    private readonly ILogger logger;
    private readonly TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool allowClose;
    private Task? shutdown;
    internal DocumentSaveTargetSelection? Selection { get; private set; }

    internal DocumentSaveTargetWindow(DocumentSaveTargetViewModel model, ILoggerFactory logging)
    {
        this.model = model; logger = logging.CreateLogger<DocumentSaveTargetWindow>(); DataContext = model; Title = "Выбор документа и изображения"; DesktopLanguagePresentation.Mark(this, Window.TitleProperty);         Width = 760; Height = 570; MinWidth = 540; MinHeight = 400;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
        Background = InterfaceBrushes.Control; Id(this, "Window");
        var root = new DockPanel { Margin = new Thickness(8) }; Content = root;
        var actions = new DockPanel { Margin = new Thickness(0, 6, 0, 0) }; DockPanel.SetDock(actions, Dock.Bottom); root.Children.Add(actions);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        DockPanel.SetDock(buttons, Dock.Right); actions.Children.Add(buttons);
        var accept = Button("OK", "Accept"); var cancel = Button("Отмена", "Cancel");
        // Команда закрепляет допуск; явное закрытие следует только за её только что принятым выбором.
        accept.Command = model.AcceptCommand;
        model.AcceptCommand.PropertyChanged += Accepted;
        cancel.Click += (_, _) => Close(); buttons.Children.Add(accept); buttons.Children.Add(cancel);
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 8, 0) };
        status.SetBinding(TextBlock.TextProperty, new Binding(nameof(model.Status))); Id(status, "Status"); actions.Children.Add(status);
        var paging = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        DockPanel.SetDock(paging, Dock.Top); root.Children.Add(paging);
        foreach (var choice in new[] { ("Обновить", "Refresh", model.LoadCommand), ("Назад", "Previous", model.PreviousCommand), ("Далее", "Next", model.NextCommand) })
        { var button = Button(choice.Item1, choice.Item2); button.Command = choice.Item3; paging.Children.Add(button); }
        var body = new Grid(); body.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star) });
        body.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star) }); root.Children.Add(body);
        var documents = Rows("Documents", nameof(model.Documents), nameof(model.SelectedDocument));
        Column(documents, "Код", "DocumentId", 65); Column(documents, "Название", "Values.Name", 240);
        Column(documents, "Номер", "Values.Number", 140); Column(documents, "Дата", "Values.Date", 105);
        documents.SelectionChanged += async (_, _) => await model.ReadDocumentCommand.ExecuteAsync();
        body.Children.Add(DialogCaptions.Static(new GroupBox { Header = "Документы", Content = documents, Margin = new Thickness(0, 0, 0, 5) }, System.Windows.Controls.HeaderedContentControl.HeaderProperty));
        var images = Rows("Images", nameof(model.Images), nameof(model.SelectedImage));
        Column(images, "Изображение", "ImageId", 110); Column(images, "Формат", "Format", 85);
        Column(images, "Страниц", "Pages", 85); Column(images, "Печатная форма", "PrintedFormName", 220);
        var imageGroup = DialogCaptions.Static(new GroupBox { Header = "Изображения", Content = images }, System.Windows.Controls.HeaderedContentControl.HeaderProperty); Grid.SetRow(imageGroup, 1); body.Children.Add(imageGroup);
        Loaded += async (_, _) => await model.LoadCommand.ExecuteAsync();
        PreviewKeyDown += (_, args) => { if (args.Key == Key.Escape) { args.Handled = true; Close(); } };
        Closed += (_, _) => { model.AcceptCommand.PropertyChanged -= Accepted; closed.TrySetResult(); };
    }
    private void Accepted(object? sender, PropertyChangedEventArgs args)
    {
        if (!model.AcceptCommand.IsRunning && model.Accepted is { } actual && !allowClose && shutdown is null)
        { Selection = actual; Close(); }
    }
    private DataGrid Rows(string id, string source, string selected)
    {
        var rows = new DataGrid
        {
            IsReadOnly = true,
            AutoGenerateColumns = false,
            CanUserAddRows = false,
            SelectionMode = DataGridSelectionMode.Single,
            SelectionUnit = DataGridSelectionUnit.FullRow,
            EnableRowVirtualization = true,
            EnableColumnVirtualization = true
        };
        VirtualizingPanel.SetVirtualizationMode(rows, VirtualizationMode.Recycling);
        DocumentRowSelection60.Apply(rows);
        rows.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(source));
        rows.SetBinding(DataGrid.SelectedItemProperty, new Binding(selected) { Mode = BindingMode.TwoWay });
        rows.SetBinding(IsEnabledProperty, new Binding(nameof(model.CanChoose))); Id(rows, id); return rows;
    }
    private static void Column(DataGrid rows, string caption, string path, double width) =>
        rows.Columns.Add(DialogCaptions.Static(new DataGridTextColumn { Header = caption, Binding = new Binding(path), Width = width }, DataGridColumn.HeaderProperty));
    private static Button Button(string caption, string id)
    { var button = LegacyParityVisuals.ActionButton(new Button { Content = caption, MinWidth = 80, Margin = new Thickness(4, 0, 0, 0), Padding = new Thickness(7, 4, 7, 4) }); Id(button, id); return button; }
    private static void Id(DependencyObject value, string suffix) => AutomationProperties.SetAutomationId(value, "Save.Target." + suffix);
    /// <summary>Наблюдает фактический немодальный срок жизни; отмену предоставляет собственный оконный запрос приложения.</summary>
    internal Task ShowAsync() { Show(); return closed.Task; }
    /// <inheritdoc />
    public Task CloseOwnedAsync()
    {
        if (shutdown is not null) return shutdown;
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); shutdown = completion.Task;
        _ = DrainAsync(completion); return completion.Task;
    }
    /// <summary>Завершает собственные чтения, затем откладывает закрытие HWND до выхода из незанятого синхронного Closing.</summary>
    private async Task DrainAsync(TaskCompletionSource completion)
    {
        try
        {
            await model.DisposeAsync();
            await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); });
            await closed.Task; completion.TrySetResult();
        }
        catch (Exception error) { shutdown = null; completion.TrySetException(error); }
    }
    protected override async void OnClosing(CancelEventArgs args)
    {
        base.OnClosing(args); if (allowClose) return; args.Cancel = true;
        try { await CloseOwnedAsync(); }
        catch (Exception error) { try { logger.LogWarning(new EventId(2446, "SaveOwnedWindowCloseFailure"), error, "Stand target close failed with {ExceptionType}", error.GetType().Name); } catch { } }
    }
}
