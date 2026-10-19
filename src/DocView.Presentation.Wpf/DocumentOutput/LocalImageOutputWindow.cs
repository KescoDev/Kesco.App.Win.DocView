using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Программная поверхность проверки локального вывода; подготовка и публикация принадлежат переносимой модели.</summary>
/// <remarks>Actual Closed completes only after owned commands and native resources drain. Failed cleanup
/// keeps the same visible owner and permits another close; the parent must await CloseOwnedAsync.</remarks>
internal sealed class LocalImageOutputWindow : Window
{
    private readonly LocalImageDiskOutputViewModel model;
    private readonly ILogger logger;
    private readonly TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TextBlock closeStatus = new() { TextWrapping = TextWrapping.Wrap };
    private bool closing, allowClose;
    private Task shutdown = Task.CompletedTask;
    internal LocalImageOutputWindow(LocalImageDiskOutputViewModel model, ILogger logger)
    {
        this.model = model; this.logger = logger; DataContext = model;
        LegacyParityVisuals.Dialog(this);
        Title = "Сохранение изображений с диска";         DesktopLanguagePresentation.Mark(this, Window.TitleProperty); Width = 1050; Height = 670; MinWidth = 800; MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        AutomationProperties.SetAutomationId(this, "DiskOutput.Window");
        var root = new DockPanel { Margin = new Thickness(10) }; Content = root;
        var footer = new StackPanel(); DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
        footer.Children.Add(closeStatus);
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 6) };
        AutomationProperties.SetAutomationId(status, "DiskOutput.Status");
        status.SetBinding(TextBlock.TextProperty, new Binding(nameof(model.Status))); footer.Children.Add(status);
        var receipts = new ListBox { Height = 110, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        receipts.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(model.Receipts)));
        AutomationProperties.SetAutomationId(receipts, "DiskOutput.Receipts"); footer.Children.Add(receipts);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        footer.Children.Add(actions);
        Button(actions, "Проверить", nameof(model.Review)); Button(actions, "Сохранить", nameof(model.Save));
        Button(actions, "Отменить операцию", nameof(model.Cancel)); Button(actions, "Проверить результат / освободить", nameof(model.Recover));
        var close = LegacyParityVisuals.ActionButton(new Button { Content = "Закрыть", MinWidth = 85, Margin = new Thickness(3), Padding = new Thickness(6) });
        AutomationProperties.SetAutomationId(close, "DiskOutput.Close"); close.Click += (_, _) => Close(); actions.Children.Add(close);
        var header = new StackPanel(); DockPanel.SetDock(header, Dock.Top); root.Children.Add(header);
        header.Children.Add(DialogCaptions.Static(new TextBlock { Text = "Выберите файлы и порядок. Страницы задаются включительным диапазоном. Совпавшие имена получают суффикс копии.", TextWrapping = TextWrapping.Wrap }, TextBlock.TextProperty));
        var tools = new StackPanel { Orientation = Orientation.Horizontal }; header.Children.Add(tools);
        Button(tools, "Добавить изображение…", nameof(model.Add)); Button(tools, "Выше", nameof(model.MoveUp)); Button(tools, "Ниже", nameof(model.MoveDown));
        var inputs = new StackPanel(); inputs.SetBinding(IsEnabledProperty, new Binding(nameof(model.CanEdit))); header.Children.Add(inputs);
        Field(inputs, "Причина сохранения:", nameof(model.Reason)); Field(inputs, "Существующая папка назначения:", nameof(model.Destination));
        var confirmation = DialogCaptions.Static(new CheckBox { Content = "Папка на локальном NTFS-диске, вне облачной синхронизации", Margin = new Thickness(0, 4, 0, 8) }, ContentControl.ContentProperty);
        confirmation.SetBinding(CheckBox.IsCheckedProperty, new Binding(nameof(model.ConfirmedUnsyncedLocal)) { Mode = BindingMode.TwoWay });
        AutomationProperties.SetAutomationId(confirmation, "DiskOutput.ConfirmedUnsyncedLocal"); inputs.Children.Add(confirmation);
        var grid = new DataGrid
        {
            AutoGenerateColumns = false,
            CanUserAddRows = false,
            CanUserDeleteRows = false,
            CanUserSortColumns = false,
            EnableRowVirtualization = true,
            EnableColumnVirtualization = true,
            SelectionMode = DataGridSelectionMode.Single
        };
        grid.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(model.Items)));
        grid.SetBinding(DataGrid.SelectedItemProperty, new Binding(nameof(model.SelectedRow)) { Mode = BindingMode.TwoWay });
        grid.SetBinding(IsEnabledProperty, new Binding(nameof(model.CanEdit))); AutomationProperties.SetAutomationId(grid, "DiskOutput.Items");
        grid.Columns.Add(DialogCaptions.Static(new DataGridCheckBoxColumn { Header = "Выбор", Binding = Edit(nameof(LocalImageOutputRow.Selected)) }, System.Windows.Controls.DataGridColumn.HeaderProperty));
        grid.Columns.Add(DialogCaptions.Static(new DataGridTextColumn { Header = "Источник", Binding = new Binding(nameof(LocalImageOutputRow.DisplayName)), IsReadOnly = true, Width = new(1, DataGridLengthUnitType.Star) }, System.Windows.Controls.DataGridColumn.HeaderProperty));
        grid.Columns.Add(DialogCaptions.Static(new DataGridTextColumn { Header = "Имя результата", Binding = Edit(nameof(LocalImageOutputRow.Name)), Width = 165 }, System.Windows.Controls.DataGridColumn.HeaderProperty));
        grid.Columns.Add(DialogCaptions.Static(new DataGridTextColumn { Header = "С", Binding = Edit(nameof(LocalImageOutputRow.FirstPage)), Width = 45 }, System.Windows.Controls.DataGridColumn.HeaderProperty));
        grid.Columns.Add(DialogCaptions.Static(new DataGridTextColumn { Header = "По", Binding = Edit(nameof(LocalImageOutputRow.LastPage)), Width = 45 }, System.Windows.Controls.DataGridColumn.HeaderProperty));
        grid.Columns.Add(DialogCaptions.Static(new DataGridTextColumn { Header = "Всего", Binding = new Binding(nameof(LocalImageOutputRow.PageCount)), IsReadOnly = true, Width = 50 }, System.Windows.Controls.DataGridColumn.HeaderProperty));
        Choice<EditingOutputFormat>("Формат", nameof(LocalImageOutputRow.Format));
        Choice<EditingColorMode>("Цвет", nameof(LocalImageOutputRow.Color));
        Choice<EditingAnnotationOutput>("Заметки", nameof(LocalImageOutputRow.Annotations));
        root.Children.Add(grid);
        Closed += (_, _) => closed.TrySetResult();
        void Choice<T>(string title, string property) where T : struct, Enum
        {
            var choiceStyle = new Style(typeof(ComboBox));
            choiceStyle.Setters.Add(new Setter(ItemsControl.ItemTemplateProperty, DialogCaptions.StaticChoiceTemplate("Value")));
            grid.Columns.Add(DialogCaptions.Static(new DataGridComboBoxColumn
            {
            Header = title,
            ItemsSource = Enum.GetValues<T>().Select(value => new KeyValuePair<T, string>(value, Caption(value.ToString()))),
            SelectedValuePath = "Key",
            ElementStyle = choiceStyle,
            EditingElementStyle = choiceStyle,
            SelectedValueBinding = Edit(property),
            Width = 105
            }, DataGridColumn.HeaderProperty));
        }
    }
    private static string Caption(string value) => value switch
    {
        "Pdf" => "PDF",
        "Tiff" => "TIFF",
        "Preserve" => "Исходный",
        "Color" => "Цветной",
        "Grayscale" => "Серый",
        "BlackWhite" => "Чёрно-белый",
        "Keep" => "Сохранить",
        "Burn" => "Встроить",
        "Remove" => "Удалить",
        _ => value
    };
    private static Binding Edit(string property) => new(property) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged, ValidatesOnExceptions = true };
    private static void Button(Panel panel, string title, string command)
    {
        var button = LegacyParityVisuals.ActionButton(new Button { Content = CommandIcons.Content("DiskOutput." + command, title), Margin = new Thickness(3), Padding = new Thickness(6), MinWidth = 65 });
        AutomationProperties.SetName(button, title);
        DesktopLanguagePresentation.Mark(button, AutomationProperties.NameProperty);
        button.SetBinding(System.Windows.Controls.Button.CommandProperty, new Binding(command));
        AutomationProperties.SetAutomationId(button, "DiskOutput." + command); panel.Children.Add(button);
    }
    private void Field(Panel panel, string title, string property)
    {
        var label = DialogCaptions.Text(title); label.Margin = new Thickness(0, 4, 0, 2); panel.Children.Add(label);
        var text = new TextBox { MaxLength = 2048 }; text.SetBinding(TextBox.TextProperty, Edit(property));
        DialogCaptions.Associate(text, label, title);
        AutomationProperties.SetAutomationId(text, "DiskOutput." + property);
        panel.Children.Add(property == nameof(model.Destination)
            ? FilesystemPathField.WithFolderPicker(this, text, "DiskOutput.BrowseDestination") : text);
    }
    internal async Task CloseOwnedAsync()
    {
        if (allowClose) { await closed.Task; return; }
        if (!closing) Close(); await shutdown;
        if (!allowClose) throw new InvalidOperationException("Output owner cleanup is incomplete.");
        await closed.Task;
    }
    protected override async void OnClosing(CancelEventArgs args)
    {
        base.OnClosing(args); if (allowClose) return; args.Cancel = true;
        if (closing) return; closing = true; IsEnabled = false;
        shutdown = CloseCoreAsync(); await shutdown;
    }
    private async Task CloseCoreAsync()
    {
        try
        {
            await model.DisposeAsync();
            await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); });
        }
        catch (Exception error)
        {
            logger.LogWarning("Local output close failed: {ExceptionType}", error.GetType().Name);
            DesktopLanguagePresentation.SetStatic(closeStatus, TextBlock.TextProperty, "Ресурсы ещё удерживаются. Повторите закрытие для освобождения.");
        }
        finally { if (!allowClose) { closing = false; IsEnabled = true; } }
    }
}
