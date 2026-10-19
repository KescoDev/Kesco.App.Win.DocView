using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Исходный AddDB существующего документа: реквизиты и лица только для чтения слева, изображение, описание и связи справа.</summary>
/// <remarks>Created only by the standalone rendition adapter with an exact captured target. The borrowed
/// ViewModel owns save/recovery/source registration; this window joins it before actual HWND close.
/// No image pixels, files, provider calls or target substitution live in control handlers.</remarks>
internal sealed class DocumentRenditionSaveWindow : Window, IOwnedLookupWindow
{
    private readonly DocumentRenditionSaveViewModel model;
    private readonly ILogger logger;
    private readonly bool hasMain;
    private readonly TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Button accept = new() { Content = "OK", MinWidth = 87 };
    private readonly Button recovery = DialogCaptions.Static(new Button(){ Content = "Проверить…", MinWidth = 87 }, ContentControl.ContentProperty);
    private readonly CheckBox main = DialogCaptions.Static(new CheckBox(){ Content = "Сделать основным", Margin = new Thickness(5, 6, 0, 0) }, ContentControl.ContentProperty);
    private readonly ComboBox storage = new() { MinWidth = 150, SelectedValuePath = "Tag" };
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, MaxWidth = 360 };
    private bool closing, allowClose, rendering;
    private Task? shutdown;
    private readonly OwnedSaveDirectoryPicker? directoryPicker;
    private readonly Button chooseStorage = DialogCaptions.Static(new Button(){ Content = "Выбрать…" }, ContentControl.ContentProperty);

    internal DocumentRenditionSaveWindow(DocumentRenditionSaveViewModel model, DocumentMergeFacts target,
        ILoggerFactory logging, IReadOnlyList<LookupEntry> types, IReadOnlyList<LookupEntry> persons, bool nativeDirectories = false,
        IReadOnlyList<LookupEntry>? storages = null, PagedSaveDirectoryViewModel? directories = null)
    {
        target.Validate(); this.model = model; logger = logging.CreateLogger<DocumentRenditionSaveWindow>();
        if (directories is not null && !nativeDirectories) throw new ArgumentException("Native picker requires native directories.");
        directoryPicker = directories is null ? null : new(this, directories, logger);
        bool replacement = model.Captured.Intent.Mode == DocumentSaveMode.ReplaceImage;
        hasMain = !replacement && target.MainImageId is not null;
        if (replacement) main.Visibility = Visibility.Collapsed;
        if (model.IsSimulator == nativeDirectories || model.Captured.DestinationOrigin != target.Origin ||
            model.Captured.DestinationBaseline is not { } baseline || !baseline.HasSameRevision(target.Properties))
            throw new ArgumentException("Rendition view requires its exact captured target and directory provenance.");
        LegacyParityVisuals.Dialog(this);
        Title = replacement ? "Сохранение изменений изображения" : "Сохранение изображения в документ"; Width = 730; SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false; Background = InterfaceBrushes.Control;
        Id(this, "Window");
        var root = new DockPanel { Margin = new Thickness(6) }; Content = root;
        var footer = new DockPanel { Margin = new Thickness(0, 8, 0, 0) }; DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom };
        DockPanel.SetDock(actions, Dock.Right); footer.Children.Add(actions); footer.Children.Add(status);
        var cancel = LegacyParityVisuals.ActionButton(new Button { Content = "Отмена", MinWidth = 87 });
        foreach (var button in new[] { recovery, accept, cancel })
        { LegacyParityVisuals.ActionButton(button); button.Margin = new Thickness(5, 0, 0, 0); actions.Children.Add(button); }
        Id(accept, "Accept"); Id(cancel, "Cancel"); Id(recovery, "Recover"); Id(status, "Status"); Id(main, "Main");
        accept.Click += async (_, _) =>
        {
            if (model.State == DocumentSaveDialogState.Completed) Close();
            else
            {
                await model.SaveCommand.ExecuteAsync();
                if (model.CapturedRequest is not null) Close();
            }
        };
        recovery.Command = model.RecoverCommand; cancel.Click += (_, _) => Close();

        // Expanded AddDB's recognizable two columns, with no requisites-edit RPC masquerading as image insertion.
        var body = new Grid(); body.ColumnDefinitions.Add(new() { Width = new GridLength(326) }); body.ColumnDefinitions.Add(new() { Width = new GridLength(365) }); root.Children.Add(body);
        var left = new StackPanel(); var right = new StackPanel { Margin = new Thickness(6, 0, 0, 0) };
        body.Children.Add(left); Grid.SetColumn(right, 1); body.Children.Add(right);
        var values = target.Properties.Values;
        var fields = new StackPanel { Margin = new Thickness(6) };
        fields.Children.Add(ReadonlyLine("Документ:", target.Properties.DocumentId.ToString()));
        fields.Children.Add(ReadonlyLine("Тип:", types.SingleOrDefault(value => value.Id == values.TypeId)?.Caption ?? values.TypeId.ToString()));
        fields.Children.Add(ReadonlyLine("Название:", values.Name)); fields.Children.Add(ReadonlyLine("Номер:", values.Number));
        fields.Children.Add(ReadonlyLine("Дата:", values.Date?.ToString("dd.MM.yyyy") ?? ""));
        left.Children.Add(DialogCaptions.Static(new GroupBox { Header = "Документ", Content = fields, MinHeight = 197 }, System.Windows.Controls.HeaderedContentControl.HeaderProperty));
        var people = new ListBox
        {
            MaxHeight = 105,
            MinHeight = 105,
            ItemsSource = target.Properties.Persons.Select(person => persons.SingleOrDefault(value => value.Id == person.PersonId)?.Caption ?? $"Лицо {person.PersonId}").ToArray()
        };
        VirtualizingPanel.SetIsVirtualizing(people, true); VirtualizingPanel.SetVirtualizationMode(people, VirtualizationMode.Recycling);
        ScrollViewer.SetCanContentScroll(people, true); Id(people, "Persons");
        left.Children.Add(DialogCaptions.Static(new GroupBox { Header = "Лица", Content = people, Margin = new Thickness(0, 3, 0, 0) }, System.Windows.Controls.HeaderedContentControl.HeaderProperty)); left.Children.Add(main);
        var description = new TextBox
        {
            Text = values.Description,
            IsReadOnly = true,
            MinHeight = 62,
            MaxHeight = 62,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        DialogCaptions.Name(description, "Описание");
        right.Children.Add(DialogCaptions.Static(new GroupBox { Header = "Описание", Content = description }, System.Windows.Controls.HeaderedContentControl.HeaderProperty));
        var image = new StackPanel { Margin = new Thickness(6) };
        image.Children.Add(new TextBlock { Text = $"Формат: {(model.Captured.Selection.Format == EditingOutputFormat.Pdf ? "PDF" : "TIF")}" });
        var form = model.Captured.Intent.PrintedFormId;
        var matching = form is null ? 0 : target.Images.Count(value => value.PrintedFormId == form);
        image.Children.Add(new TextBlock
        {
            Text = replacement ? $"Замена изображения {model.Captured.Intent.ImageId}. Черновик сохраняется отдельно." : form is null ? "Добавление нового изображения" : matching == 0
            ? $"Первое изображение печатной формы {form}" : $"Печатная форма {form}: замена всех изображений ({matching})",
            TextWrapping = TextWrapping.Wrap
        });
        right.Children.Add(DialogCaptions.Static(new GroupBox { Header = "Изображение", Content = image, Margin = new Thickness(0, 3, 0, 0) }, System.Windows.Controls.HeaderedContentControl.HeaderProperty));
        if (!replacement && (storages is { Count: > 0 } || directoryPicker is not null))
        {
            storage.Items.Add(DialogCaptions.Static(new ComboBoxItem { Content = "Без оригинала", Tag = null }, ContentControl.ContentProperty));
            foreach (var item in storages ?? []) storage.Items.Add(new ComboBoxItem { Content = item.Caption, Tag = item.Id == 0 ? null : item.Id });
            storage.SelectedIndex = 0; Id(storage, "OriginalStorage"); DialogCaptions.Name(storage, "Место хранения оригинала");
            storage.SelectionChanged += (_, _) => { if (!rendering) model.OriginalStorageId = storage.SelectedValue as int?; };
            var storagePanel = new DockPanel(); DockPanel.SetDock(chooseStorage, Dock.Right);
            chooseStorage.Visibility = directoryPicker is null ? Visibility.Collapsed : Visibility.Visible;
            Id(chooseStorage, "ChooseStorage"); storagePanel.Children.Add(chooseStorage); storagePanel.Children.Add(storage);
            chooseStorage.Click += async (_, _) =>
            {
                if (closing || !model.CanSubmit || directoryPicker is null) return;
                var selected = await directoryPicker.StorageAsync(model.OriginalStorageId);
                if (selected is null || closing || !model.CanSubmit) return;
                rendering = true;
                try
                {
                    storage.Items.Clear(); storage.Items.Add(DialogCaptions.Static(new ComboBoxItem { Content = "Без оригинала", Tag = null }, ContentControl.ContentProperty));
                    storage.Items.Add(new ComboBoxItem { Content = selected.Caption, Tag = selected.Id }); storage.SelectedValue = selected.Id;
                }
                finally { rendering = false; }
                model.OriginalStorageId = selected.Id;
            };
            right.Children.Add(DialogCaptions.Static(new GroupBox { Header = "Хранилище оригинала", Content = storagePanel, Margin = new Thickness(0, 3, 0, 0) }, System.Windows.Controls.HeaderedContentControl.HeaderProperty));
        }
        right.Children.Add(DialogCaptions.Static(new GroupBox { Header = "Связи", Content = DialogCaptions.Static(new TextBlock { Text = "Связи документа сохраняются.", Margin = new Thickness(6) }, TextBlock.TextProperty), MinHeight = 95, Margin = new Thickness(0, 3, 0, 0) }, System.Windows.Controls.HeaderedContentControl.HeaderProperty));
        main.Checked += (_, _) => { if (!rendering) model.MakeMain = true; };
        main.Unchecked += (_, _) => { if (!rendering) model.MakeMain = false; };
        model.PropertyChanged += ModelChanged;
        Closed += (_, _) => closed.TrySetResult();
        PreviewKeyDown += (_, args) => { if (args.Key == Key.Escape) { args.Handled = true; if (!DialogEscape.ClosePopup(this)) Close(); } };
        Render();
    }

    private static void Id(DependencyObject value, string name) => AutomationProperties.SetAutomationId(value, "Save.Rendition." + name);
    private static FrameworkElement ReadonlyLine(string caption, string text)
    {
        var line = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
        var label = DialogCaptions.Text(caption); label.MinWidth = 78; label.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(label, Dock.Left);
        var input = new TextBox { Text = text, IsReadOnly = true }; DialogCaptions.Associate(input, label, caption);
        line.Children.Add(label); line.Children.Add(input); return line;
    }
    private void ModelChanged(object? sender, PropertyChangedEventArgs args) => Render();
    private void Render()
    {
        rendering = true;
        try
        {
            status.Text = model.Status; main.IsChecked = model.MakeMain; main.IsEnabled = model.CanSubmit && hasMain;
            storage.IsEnabled = model.CanSubmit;
            chooseStorage.IsEnabled = model.CanSubmit;
            accept.Content = model.State == DocumentSaveDialogState.Completed ? "Закрыть" : "OK";
            accept.IsEnabled = model.CanSubmit || model.State == DocumentSaveDialogState.Completed;
            recovery.Visibility = model.State == DocumentSaveDialogState.ReconciliationRequired ? Visibility.Visible : Visibility.Collapsed;
        }
        finally { rendering = false; }
    }
    internal Task ShowAsync() { Show(); return closed.Task; }

    /// <inheritdoc />
    public async Task CloseOwnedAsync()
    {
        Dispatcher.VerifyAccess(); if (allowClose) { await closed.Task; return; }
        if (!closing) Close(); if (shutdown is not null) await shutdown;
        if (!allowClose) throw new DocumentContentException("Закрытие сохранения изображения не завершено. Повторите закрытие.");
        await closed.Task;
    }
    protected override async void OnClosing(CancelEventArgs args)
    {
        base.OnClosing(args); if (allowClose) return; args.Cancel = true; if (closing) return;
        closing = true; IsEnabled = false; shutdown = CloseCoreAsync(); await shutdown;
    }
    /// <summary>Дожидается отмены, собственных предупреждений и однократного сохранения до закрытия HWND; ошибка сохраняет владельца для повтора.</summary>
    private async Task CloseCoreAsync()
    {
        try
        {
            if (directoryPicker is not null) await directoryPicker.DisposeAsync();
            model.CancelCurrent(); await model.DisposeAsync(); model.PropertyChanged -= ModelChanged;
            await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); });
        }
        catch (Exception error)
        {
            try { logger.LogWarning(new EventId(2446, "SaveOwnedWindowCloseFailure"), error, "Rendition window close failed with {ExceptionType}", error.GetType().Name); } catch { }
            status.Text = "Окно не удалось закрыть. Повторите закрытие.";
        }
        finally { if (!allowClose) { closing = false; IsEnabled = true; } }
    }
}
