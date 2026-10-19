using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Программный редактор сообщений WPF с общим и личным текстом, получателями, списками и командами Send/SendAndDel.</summary>
/// <remarks>MainWindow owns this modeless window and its queue controller. One optional list-creation child is owned
/// explicitly; closing drains both controllers. Providers and business validation remain outside event handlers.</remarks>
internal sealed partial class MessageSendWindow : Window, IOwnedLookupWindow
{
    private readonly MessageSendViewModel controller; private readonly Func<MailingListViewModel> mailingFactory;
    private readonly TextBox common, search; private readonly TextBlock status; private readonly DataGrid recipients;
    private readonly ListBox employees, lists; private readonly Button send, sendRemove, add, remove, addList, createList, find, searchPrevious, searchNext, listPrevious, listNext;
    private readonly CheckBox checkAll; private MailingListEditorWindow? child; private MailingListViewModel? childViewModel;
    private bool closing, allowClose;
    private Task? closeTask;
    /// <summary>Фактическое пользовательское закрытие до завершения владельца; отмена и завершение не выдумывают пользовательскую Cancel.</summary>
    internal bool UserCloseRequested { get; private set; }
    internal MessageSendWindow(MessageSendViewModel controller, Func<MailingListViewModel> mailingFactory)
    {
        LegacyParityVisuals.Dialog(this);
        this.controller = controller; this.mailingFactory = mailingFactory;
        DesktopLanguagePresentation.Mark(this, Window.TitleProperty); ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        AutomationProperties.SetAutomationId(this, "Send.Window");
        status = new TextBlock { TextWrapping = TextWrapping.Wrap }; AutomationProperties.SetAutomationId(status, "Send.Status");
        send = Button("Отправить", "Send.Send", () => SendAsync(false));
        sendRemove = Button("Отправить и удалить из работы", "Send.SendRemove", () => SendAsync(true));
        common = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxLength = 1000, Text = controller.CommonText };
        AutomationProperties.SetAutomationId(common, "Send.Common"); common.TextChanged += (_, _) => controller.CommonText = common.Text;
        DialogCaptions.Name(common, "Общее сообщение выбранным адресатам");
        checkAll = DialogCaptions.Static(new CheckBox { Content = "Выд. всех" }, ContentControl.ContentProperty);
        AutomationProperties.SetAutomationId(checkAll, "Send.CheckAll"); checkAll.Click += (_, _) => controller.CheckAll(checkAll.IsChecked == true);
        remove = Button("Убрать выбранного", "Send.RemoveRecipient", RemoveSelectedAsync);
        createList = Button("Создать список рассылки", "Send.CreateList", CreateListAsync);
        recipients = new DataGrid { AutoGenerateColumns = false, CanUserAddRows = false, CanUserDeleteRows = false,
            SelectionMode = DataGridSelectionMode.Single, EnableRowVirtualization = true, ItemsSource = controller.Recipients };
        AutomationProperties.SetAutomationId(recipients, "Send.Recipients");
        var check = new FrameworkElementFactory(typeof(CheckBox));
        check.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        check.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        check.SetBinding(CheckBox.IsCheckedProperty, new Binding(nameof(MessageRecipientRow.Common)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
        check.SetBinding(AutomationProperties.AutomationIdProperty, new Binding(nameof(MessageRecipientRow.Id)) { StringFormat = "Send.CommonRecipient.{0}" });
        check.SetValue(AutomationProperties.NameProperty, "Использовать общее сообщение для адресата");
        recipients.Columns.Add(new DataGridTemplateColumn { CellTemplate = new DataTemplate { VisualTree = check }, Width = 60 });
        recipients.Columns.Add(new DataGridTextColumn { Binding = new Binding(nameof(MessageRecipientRow.Name)), IsReadOnly = true, Width = 250 });
        if (controller.CanUsePersonal)
        {
            var personal = new FrameworkElementFactory(typeof(TextBox)); personal.SetValue(TextBox.MaxLengthProperty, 1000);
            personal.SetValue(TextBox.AcceptsReturnProperty, true); personal.SetValue(TextBox.TextWrappingProperty, TextWrapping.Wrap);
            personal.SetValue(FrameworkElement.MaxHeightProperty, 120d); personal.SetValue(TextBox.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Auto);
            personal.SetBinding(TextBox.TextProperty, new Binding(nameof(MessageRecipientRow.PersonalText)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
            personal.SetBinding(AutomationProperties.AutomationIdProperty, new Binding(nameof(MessageRecipientRow.Id)) { StringFormat = "Send.PersonalRecipient.{0}" });
            personal.SetValue(AutomationProperties.NameProperty, "Личное сообщение");
            recipients.Columns.Add(new DataGridTemplateColumn { CellTemplate = new DataTemplate { VisualTree = personal }, Width = 186 });
        }
        var rows = new Style(typeof(DataGridRow)); rows.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty, new Binding(nameof(MessageRecipientRow.Id)) { StringFormat = "Send.Recipient.{0}" })); recipients.RowStyle = rows;
        recipients.SelectionChanged += (_, _) => Update();
        search = new TextBox { MaxLength = 200 }; AutomationProperties.SetAutomationId(search, "Send.Search"); DialogCaptions.Name(search, "Поиск сотрудника");
        find = Button("…", "Send.Find", () => controller.SearchAsync(search.Text));
        searchPrevious = Button("Назад", "Send.EmployeePrevious", () => controller.SearchAsync(controller.SearchText, Math.Max(0, controller.SearchOffset - 100)));
        searchNext = Button("Далее", "Send.EmployeeNext", () => controller.SearchAsync(controller.SearchText, controller.SearchOffset + 100));
        add = Button("Добавить", "Send.AddEmployee", AddSelectedEmployeeAsync);
        employees = List("Send.Employees", nameof(MessageEmployee.Name), nameof(MessageEmployee.Id), "Send.Employee.{0}");
        listPrevious = Button("Назад", "Send.ListPrevious", () => controller.ListsAsync(Math.Max(0, controller.ListOffset - 100)));
        listNext = Button("Далее", "Send.ListNext", () => controller.ListsAsync(controller.ListOffset + 100));
        addList = Button("Добавить список", "Send.AddList", AddSelectedListAsync);
        lists = List("Send.Lists", nameof(MailingListSummary.Name), nameof(MailingListSummary.Id), "Send.List.{0}");
        controller.PropertyChanged += Changed; Loaded += async (_, _) => await controller.LoadAsync();
        PreviewKeyDown += async (_, e) =>
        {
            if (e.Key == Key.Escape) { e.Handled = true; Close(); }
            else if (e.Key == Key.F7 || (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control)) { e.Handled = true; await SendAsync(e.Key == Key.F7 && Keyboard.Modifiers == ModifierKeys.Control); }
            else if (e.Key == Key.F4) { e.Handled = true; checkAll.IsChecked = checkAll.IsChecked != true; controller.CheckAll(checkAll.IsChecked == true); }
        };
        ApplyLegacyComposition();
        Update();
    }
    private Task RemoveSelectedAsync() { if (recipients.SelectedItem is MessageRecipientRow row) controller.Remove(row.Id); return Task.CompletedTask; }
    private Task AddSelectedEmployeeAsync() { if (employees.SelectedItem is MessageEmployee employee) controller.AddEmployee(employee.Id); return Task.CompletedTask; }
    private Task AddSelectedListAsync() => lists.SelectedItem is MailingListSummary list ? controller.AddListAsync(list.Id) : Task.CompletedTask;
    private Task SendAsync(bool remove) { recipients.CommitEdit(DataGridEditingUnit.Cell, true); recipients.CommitEdit(DataGridEditingUnit.Row, true); return controller.SendAsync(remove); }
    /// <summary>Создаёт обычный собственный редактор рассылки по отмеченным общим получателям без отправки и изменения черновика.</summary>
    private Task CreateListAsync()
    {
        if (!controller.CanEdit || child is not null || controller.SelectedEmployees().Count == 0) return Task.CompletedTask;
        childViewModel = mailingFactory(); childViewModel.BeginCreate(controller.SelectedEmployees()); child = new(childViewModel) { Owner = this };
        child.Closed += async (_, _) => { child = null; await childViewModel.DisposeAsync(); childViewModel = null; IsEnabled = !closing; if (!closing) await controller.ListsAsync(0); Update(); };
        child.Show(); IsEnabled = false; return Task.CompletedTask;
    }
    private void Changed(object? sender, PropertyChangedEventArgs e) => Update();
    private void Update()
    {
        bool editable = !closing && child is null && controller.CanEdit;
        common.IsEnabled = recipients.IsEnabled = search.IsEnabled = find.IsEnabled = checkAll.IsEnabled = send.IsEnabled = add.IsEnabled = addList.IsEnabled = createList.IsEnabled = editable;
        sendRemove.IsEnabled = editable && controller.CanRemoveWork;
        remove.IsEnabled = editable && recipients.SelectedItem is MessageRecipientRow { Subscriber: false };
        searchPrevious.IsEnabled = editable && controller.SearchOffset > 0; searchNext.IsEnabled = editable && controller.SearchHasMore;
        listPrevious.IsEnabled = editable && controller.ListOffset > 0; listNext.IsEnabled = editable && controller.ListsHaveMore;
        employees.ItemsSource = controller.SearchResults; lists.ItemsSource = controller.Lists; employees.IsEnabled = lists.IsEnabled = editable;
        status.Text = controller.IsBusy ? "Выполняется операция…" : controller.Status;
    }
    private static FrameworkElement DockTop(FrameworkElement e) { DockPanel.SetDock(e, Dock.Top); return e; }
    private static Button Button(string text, string id, Func<Task> action) => MailingUi.Button(text, id, action);
    private static ListBox List(string id, string display, string key, string format)
    {
        var box = new ListBox { DisplayMemberPath = display }; AutomationProperties.SetAutomationId(box, id); VirtualizingPanel.SetIsVirtualizing(box, true);
        var style = new Style(typeof(ListBoxItem)); style.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty, new Binding(key) { StringFormat = format })); box.ItemContainerStyle = style; return box;
    }
    /// <summary>Позволяет MainWindow ожидать полное завершение редактора сообщения и списка до освобождения общих служб и журналов.</summary>
    internal Task CloseOwnedAsync()
    {
        if (closeTask is not null) return closeTask;
        // Публикуем до того, как обратные вызовы отмены смогут повторно войти во владельца или наблюдатель завершения после сохранения.
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); closeTask = completion.Task;
        _ = CloseObservedAsync(completion); return closeTask;
    }
    Task IOwnedLookupWindow.CloseOwnedAsync() => CloseOwnedAsync();
    /// <summary>Наблюдает единственное завершение и передаёт ошибку каждому владельцу; повторный вход не запускает второе завершение.</summary>
    private async Task CloseObservedAsync(TaskCompletionSource completion)
    {
        try { await CloseCoreAsync(); completion.TrySetResult(); }
        catch (Exception error) { completion.TrySetException(error); }
    }
    private async Task CloseCoreAsync()
    {
        closing = true; employeePicker.IsOpen = listPicker.IsOpen = false; IsEnabled = false;
        if (child is { } editor) await editor.CloseOwnedAsync(); await controller.DisposeAsync(); controller.PropertyChanged -= Changed;
        await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); });
    }
    protected override async void OnClosing(CancelEventArgs e)
    { base.OnClosing(e); if (allowClose) return; if (!closing) UserCloseRequested = true; e.Cancel = true; await CloseOwnedAsync(); }
}
