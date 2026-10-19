using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Пассивный немодальный редактор размещений и подтверждение завершения работы зафиксированных документов; все действия входят в очередь MVVM.</summary>
/// <remarks>C# visual tree, virtualized lists and tri-state checkbox binding. Owns one folder-name window;
/// closing drains controller operations before releasing both views. No SQL or image/message processing.</remarks>
internal sealed class WorkBatchWindow : Window
{
    private readonly WorkBatchViewModel controller;
    private readonly ILogger logger;
    private readonly ListBox documents, folders;
    private readonly TextBlock status;
    private readonly CheckBox read;
    private readonly Button apply, reload, create;
    private FolderNameWindow? child;
    private bool closing, allowClose;
    /// <summary>Строит узнаваемый диалог списка документов и выбора папок; завершение работы вместо этого показывает явное подтверждение и выбор сообщений.</summary>
    internal WorkBatchWindow(WorkBatchViewModel controller, ILogger logger, byte readOnEndWork = 2)
    {
        LegacyParityVisuals.Dialog(this);
        this.controller = controller; this.logger = logger; DataContext = controller; Title = controller.EndWork ? "Завершение работы" : "Расположения документов";
        Width = 700; Height = 620; MinWidth = 570; MinHeight = 450; ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        AutomationProperties.SetAutomationId(this, "WorkBatch.Window");
        var layout = new DockPanel { Margin = new Thickness(16) };
        var footer = new StackPanel(); DockPanel.SetDock(footer, Dock.Bottom); layout.Children.Add(footer);
        status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 10) };
        AutomationProperties.SetAutomationId(status, "WorkBatch.Status"); footer.Children.Add(status);
        read = DialogCaptions.Static(new CheckBox { Content = "Прочитать сообщения по выбранным документам", Margin = new Thickness(0, 0, 0, 10), Visibility = controller.EndWork ? Visibility.Visible : Visibility.Collapsed }, ContentControl.ContentProperty);
        AutomationProperties.SetAutomationId(read, "WorkBatch.ReadMessages");
        controller.ReadMessages = readOnEndWork == 0;
        read.SetBinding(CheckBox.IsCheckedProperty, new Binding(nameof(WorkBatchViewModel.ReadMessages)) { Source = controller, Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
        read.Visibility = controller.EndWork && readOnEndWork == 2 ? Visibility.Visible : Visibility.Collapsed;
        footer.Children.Add(read);
        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right }; footer.Children.Add(buttons);
        reload = Button("Обновить", "Reload"); create = Button("Создать папку…", "CreateFolder"); apply = Button(controller.EndWork ? "Да, завершить" : "Применить", "Apply");
        var cancel = Button("Закрыть / отмена", "Cancel"); cancel.IsCancel = true;
        foreach (var button in new[] { reload, create, apply, cancel }) buttons.Children.Add(button);
        var body = new Grid(); body.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star) });
        body.RowDefinitions.Add(new() { Height = new GridLength(controller.EndWork ? 0 : 2, GridUnitType.Star) });
        documents = new ListBox(); AutomationProperties.SetAutomationId(documents, "WorkBatch.Documents"); body.Children.Add(documents);
        folders = new ListBox { Margin = new Thickness(0, 12, 0, 0), Visibility = controller.EndWork ? Visibility.Collapsed : Visibility.Visible };
        AutomationProperties.SetAutomationId(folders, "WorkBatch.Folders"); Grid.SetRow(folders, 1); body.Children.Add(folders);
        var template = new DataTemplate(typeof(WorkFolderChoice));
        var check = new FrameworkElementFactory(typeof(CheckBox)); check.SetValue(CheckBox.IsThreeStateProperty, true);
        check.SetBinding(CheckBox.ContentProperty, new Binding(nameof(WorkFolderChoice.Caption)));
        check.SetBinding(CheckBox.IsCheckedProperty, new Binding(nameof(WorkFolderChoice.Present)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
        check.SetBinding(AutomationProperties.AutomationIdProperty, new Binding(nameof(WorkFolderChoice.AutomationId)));
        template.VisualTree = check; folders.ItemTemplate = template;
        var rows = new Style(typeof(ListBoxItem)); rows.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty,
            new Binding(nameof(WorkFolderChoice.AutomationId)) { StringFormat = "Row.{0}" })); folders.ItemContainerStyle = rows;
        foreach (var list in new[] { documents, folders }) { VirtualizingPanel.SetIsVirtualizing(list, true); VirtualizingPanel.SetVirtualizationMode(list, VirtualizationMode.Recycling); }
        layout.Children.Add(body); Content = layout;
        apply.Click += async (_, _) => await controller.ApplyAsync(); reload.Click += async (_, _) => await controller.LoadAsync();
        create.Click += (_, _) => OpenCreate(); cancel.Click += (_, _) => Close(); folders.SelectionChanged += (_, _) => UpdateState();
        controller.PropertyChanged += Changed; Loaded += async (_, _) => await controller.LoadAsync(); UpdateState();
    }
    private static Button Button(string caption, string id)
    { var button = new Button { Content = caption, Padding = new Thickness(9, 5, 9, 5), Margin = new Thickness(5, 0, 0, 0) }; AutomationProperties.SetAutomationId(button, "WorkBatch." + id); return button; }
    private void Changed(object? sender, PropertyChangedEventArgs e) => UpdateState();
    private void UpdateState()
    {
        documents.ItemsSource = controller.Documents;
        if (!ReferenceEquals(folders.ItemsSource, controller.Folders)) folders.ItemsSource = controller.Folders;
        status.Text = controller.IsBusy ? "Выполняется операция…" : controller.Status;
        bool available = !closing && !controller.IsBusy && controller.FolderEditor is null;
        apply.IsEnabled = available && controller.CanApply; reload.IsEnabled = available;
        folders.IsEnabled = read.IsEnabled = available && controller.CanApply;
        create.Visibility = controller.EndWork ? Visibility.Collapsed : Visibility.Visible;
        create.IsEnabled = !closing && controller.CanCreateFolderAt((folders.SelectedItem as WorkFolderChoice)?.Key);
    }
    /// <summary>Создание ребёнка сохраняет зафиксированные документы и отложенные изменения флажков в контроллере.</summary>
    private void OpenCreate()
    {
        if (folders.SelectedItem is not WorkFolderChoice target) return;
        var editor = controller.BeginCreateFolder(target.Key); child = new(editor, create: true, logger: logger) { Owner = this };
        child.Closed += async (_, _) => { child = null; await controller.CompleteCreateFolderAsync(editor); UpdateState(); }; child.Show(); UpdateState();
    }
    /// <summary>Отменяет и завершает без скрытой модальной синхронизации, затем откладывает окончательный Close против повторного входа закрытия.</summary>
    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e); if (allowClose) return; e.Cancel = true; if (closing) return; closing = true; IsEnabled = false;
        await controller.DisposeAsync(); child?.Close(); controller.PropertyChanged -= Changed;
        await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); });
    }
}
