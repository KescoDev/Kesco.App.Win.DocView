using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using DocView.Presentation.Core;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Проверка реального архивного вывода; переносимое состояние владеет исходными данными, технические интерфейсы — всеми действиями SQL и файлов.</summary>
/// <remarks>Parent awaits actual close after command/stream/worker cleanup. Failure retains the same visible model
/// and original audit identity; no replacement owner or implicit resubmission.</remarks>
internal sealed class ArchiveImageOutputWindow : Window, IOwnedLookupWindow
{
    private readonly ArchiveImageDiskOutputViewModel model;
    private readonly ILogger logger;
    private readonly TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TextBlock closeStatus = new() { TextWrapping = TextWrapping.Wrap };
    private bool closing, allowClose;
    private Task shutdown = Task.CompletedTask;

    internal ArchiveImageOutputWindow(ArchiveImageDiskOutputViewModel model, ILogger logger)
    {
        this.model = model; this.logger = logger; DataContext = model;
        LegacyParityVisuals.Dialog(this);
        Title = "Сохранение изображений из архива";         DesktopLanguagePresentation.Mark(this, Window.TitleProperty); Width = 850; Height = 600; MinWidth = 650; MinHeight = 450;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        AutomationProperties.SetAutomationId(this, "ArchiveOutput.Window");
        var root = new DockPanel { Margin = new Thickness(12) }; Content = root;
        var footer = new StackPanel(); DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap }; status.SetBinding(TextBlock.TextProperty, new Binding(nameof(model.Status))); footer.Children.Add(status);
        AutomationProperties.SetAutomationId(status, "ArchiveOutput.Status"); footer.Children.Add(closeStatus);
        var receipts = new ListBox { MaxHeight = 100 }; receipts.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(model.Receipts))); footer.Children.Add(receipts);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; footer.Children.Add(actions);
        Add(actions, "Связанные", nameof(model.Related)); Add(actions, "Сохранить", nameof(model.Save)); Add(actions, "Отменить операцию", nameof(model.Cancel)); Add(actions, "Освободить ресурсы", nameof(model.Recover));
        var close = LegacyParityVisuals.ActionButton(new Button { Content = "Закрыть", MinWidth = 85, Margin = new Thickness(4) }); close.Click += (_, _) => Close(); actions.Children.Add(close);
        AutomationProperties.SetAutomationId(close, "ArchiveOutput.Close");
        var header = new StackPanel(); DockPanel.SetDock(header, Dock.Top); root.Children.Add(header);
        header.Children.Add(DialogCaptions.Static(new TextBlock { Text = "Выберите изображения. Для одного изображения можно задать порядок страниц: 3,1,2.", TextWrapping = TextWrapping.Wrap }, TextBlock.TextProperty));
        var inputs = new StackPanel(); inputs.SetBinding(IsEnabledProperty, new Binding(nameof(model.CanEdit))); header.Children.Add(inputs);
        Field(inputs, "Папка назначения:", nameof(model.Directory)); Field(inputs, "Причина сохранения:", nameof(model.Reason)); Field(inputs, "Страницы (пусто — все):", nameof(model.Pages));
        Check(inputs, "Папка на локальном NTFS-диске, вне облачной синхронизации", nameof(model.ConfirmedLocal));
        Check(inputs, "Разрешённая сетевая папка UNC", nameof(model.ConfirmedNetwork));
        Check(inputs, "Сохранить исходный формат каждого изображения", nameof(model.KeepFormat));
        Check(inputs, "PDF при изменении формата (иначе TIFF)", nameof(model.Pdf));
        inputs.Children.Add(DialogCaptions.Static(new TextBlock { Text = "Если файл с таким именем существует:" }, TextBlock.TextProperty));
        var collisions = new ComboBox
        {
            ItemsSource = new[]
            {
                new CollisionChoice(DiskOutputCollisionIntent.CopyName, "Сохранить копию под новым именем"),
                new CollisionChoice(DiskOutputCollisionIntent.Replace, "Заменить существующий файл"),
                new CollisionChoice(DiskOutputCollisionIntent.Skip, "Пропустить этот файл"),
                new CollisionChoice(DiskOutputCollisionIntent.Cancel, "Остановить сохранение остальных файлов")
            },
            SelectedValuePath = nameof(CollisionChoice.Value)
        };
        DialogCaptions.StaticChoices(collisions, nameof(CollisionChoice.Caption));
        collisions.SetBinding(ComboBox.SelectedValueProperty, Edit(nameof(model.Collision)));
        AutomationProperties.SetAutomationId(collisions, "ArchiveOutput.Collision"); DialogCaptions.Name(collisions, "Действие при совпадении имени файла"); inputs.Children.Add(collisions);
        var grid = new DataGrid
        {
            AutoGenerateColumns = false,
            CanUserAddRows = false,
            CanUserDeleteRows = false,
            CanUserSortColumns = false,
            EnableRowVirtualization = true,
            EnableColumnVirtualization = true
        };
        grid.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(model.Items))); grid.SetBinding(IsEnabledProperty, new Binding(nameof(model.CanEdit)));
        grid.Columns.Add(DialogCaptions.Static(new DataGridCheckBoxColumn { Header = "Выбор", Binding = Edit(nameof(ArchiveDiskOutputRow.Selected)) }, System.Windows.Controls.DataGridColumn.HeaderProperty));
        grid.Columns.Add(DialogCaptions.Static(new DataGridTextColumn { Header = "Изображение", Binding = new Binding(nameof(ArchiveDiskOutputRow.Caption)), IsReadOnly = true, Width = new(1, DataGridLengthUnitType.Star) }, System.Windows.Controls.DataGridColumn.HeaderProperty));
        grid.Columns.Add(DialogCaptions.Static(new DataGridTextColumn { Header = "Имя без расширения (пусто — автоматически)", Binding = Edit(nameof(ArchiveDiskOutputRow.RequestedName)), Width = new(240) }, System.Windows.Controls.DataGridColumn.HeaderProperty));
        AutomationProperties.SetAutomationId(grid, "ArchiveOutput.Items"); root.Children.Add(grid);
        Closed += (_, _) => closed.TrySetResult();
        Loaded += async (_, _) => await model.Load.ExecuteAsync();
    }
    /// <summary>Завершается только после фактического закрытия видимой проверки и собственной очистки результатов.</summary>
    internal Task ShowAsync() { Show(); return closed.Task; }
    private static Binding Edit(string name) => new(name) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged };
    private sealed record CollisionChoice(DiskOutputCollisionIntent Value, string Caption);
    private static void Add(Panel panel, string caption, string command)
    {
        var button = LegacyParityVisuals.ActionButton(new Button { Content = CommandIcons.Content("ArchiveOutput." + command, caption), Margin = new Thickness(4), Padding = new Thickness(7, 4, 7, 4) });
        AutomationProperties.SetName(button, caption);
        DesktopLanguagePresentation.Mark(button, AutomationProperties.NameProperty);
        button.SetBinding(Button.CommandProperty, new Binding(command)); AutomationProperties.SetAutomationId(button, "ArchiveOutput." + command); panel.Children.Add(button);
    }
    private void Field(Panel panel, string caption, string property)
    {
        var label = DialogCaptions.Text(caption); panel.Children.Add(label); var input = new TextBox { MaxLength = 2048, Margin = new Thickness(0, 0, 0, 5) };
        DialogCaptions.Associate(input, label, caption);
        input.SetBinding(TextBox.TextProperty, Edit(property)); AutomationProperties.SetAutomationId(input, "ArchiveOutput." + property);
        panel.Children.Add(property == nameof(model.Directory)
            ? FilesystemPathField.WithFolderPicker(this, input, "ArchiveOutput.BrowseDirectory") : input);
    }
    private static void Check(Panel panel, string caption, string property)
    {
        var input = new CheckBox { Content = caption, Margin = new Thickness(0, 3, 0, 3) }; input.SetBinding(CheckBox.IsCheckedProperty, Edit(property));
        DesktopLanguagePresentation.Mark(input, ContentControl.ContentProperty);
        AutomationProperties.SetAutomationId(input, "ArchiveOutput." + property); panel.Children.Add(input);
    }
    /// <inheritdoc />
    public async Task CloseOwnedAsync()
    {
        if (allowClose) { await closed.Task; return; }
        if (!closing) Close(); await shutdown;
        if (!allowClose) throw new InvalidOperationException("Archive output cleanup is incomplete.");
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
            await model.DisposeAsync(); allowClose = true;
            // Даже синхронная очистка должна выйти из исходного отменённого OnClosing до повторного Close.
            // WPF отказывает при повторном входе в Close, иначе оставляя allowClose=true с незавершённым подтверждением закрытия.
            await Dispatcher.InvokeAsync(Close, System.Windows.Threading.DispatcherPriority.Background);
        }
        catch (Exception error)
        {
            logger.LogWarning("Archive output close failed: {ExceptionType}", error.GetType().Name);
            closeStatus.Text = "Ресурсы ещё удерживаются. Повторите закрытие для освобождения.";
        }
        finally { if (!allowClose) { closing = false; IsEnabled = true; } }
    }
}
