using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Programmatic WPF composer preserving common/personal text, recipients, lists and Send/SendAndDel commands.</summary>
/// <remarks>MainWindow owns this modeless window and its queue controller. One optional list-creation child is owned
/// explicitly; closing drains both controllers. Providers and business validation remain outside event handlers.</remarks>
internal sealed class MessageSendWindow : Window, IOwnedLookupWindow
{
    private readonly MessageSendViewModel controller; private readonly Func<MailingListViewModel> mailingFactory;
    private readonly TextBox common, search; private readonly TextBlock status; private readonly DataGrid recipients;
    private readonly ListBox employees, lists; private readonly Button send, sendRemove, add, remove, addList, createList, find, searchPrevious, searchNext, listPrevious, listNext;
    private readonly CheckBox checkAll; private MailingListEditorWindow? child; private MailingListViewModel? childViewModel;
    private bool closing, allowClose;
    private Task? closeTask;
    /// <summary>Actual user close before owner shutdown; cancellation/owner drain never manufactures a user Cancel.</summary>
    internal bool UserCloseRequested { get; private set; }
    internal MessageSendWindow(MessageSendViewModel controller, Func<MailingListViewModel> mailingFactory)
    {
        LegacyParityVisuals.Dialog(this);
        this.controller = controller; this.mailingFactory = mailingFactory;
        Title = "Отправить сообщение";         DesktopLanguagePresentation.Mark(this, Window.TitleProperty); Width = 1020; Height = 690; MinWidth = 760; MinHeight = 540; ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        AutomationProperties.SetAutomationId(this, "Send.Window");
        // The lower commands/status stay visible while the bounded recipient grid scrolls independently.
        var layout = new DockPanel { Margin = new Thickness(12) };
        status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8) }; AutomationProperties.SetAutomationId(status, "Send.Status");
        DockPanel.SetDock(status, Dock.Bottom); layout.Children.Add(status);
        var commands = new WrapPanel(); send = Button("Отправить (F7)", "Send.Send", () => SendAsync(false)); sendRemove = Button("Отправить и удалить из работы", "Send.SendRemove", () => SendAsync(true));
        commands.Children.Add(send); commands.Children.Add(sendRemove); commands.Children.Add(Button("Закрыть", "Send.Close", () => { Close(); return Task.CompletedTask; }));
        DockPanel.SetDock(commands, Dock.Bottom); layout.Children.Add(commands);
        var commonPanel = new StackPanel(); commonPanel.Children.Add(DialogCaptions.Static(new TextBlock { Text = "Общее сообщение выбранным адресатам", Margin = new Thickness(0, 0, 0, 6) }, TextBlock.TextProperty));
        common = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxLength = 1000, Height = 115 };
        common.Text = controller.CommonText;
        AutomationProperties.SetAutomationId(common, "Send.Common"); common.TextChanged += (_, _) => controller.CommonText = common.Text; commonPanel.Children.Add(common);
        AutomationProperties.SetName(common, "Общее сообщение выбранным адресатам");
        DockPanel.SetDock(commonPanel, Dock.Top); layout.Children.Add(commonPanel);
        // Recipient intent stays on the left; explicit directory/list pickers on the right never preload all employees.
        var body = new Grid { Margin = new Thickness(0, 10, 0, 0) }; body.ColumnDefinitions.Add(new() { Width = new GridLength(2, GridUnitType.Star) }); body.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        var left = new DockPanel { Margin = new Thickness(0, 0, 10, 0) }; Grid.SetColumn(left, 0); body.Children.Add(left);
        var selection = new WrapPanel(); checkAll = DialogCaptions.Static(new CheckBox { Content = "Выбрать всех, кроме себя", Margin = new Thickness(4) }, ContentControl.ContentProperty); AutomationProperties.SetAutomationId(checkAll, "Send.CheckAll"); checkAll.Click += (_, _) => controller.CheckAll(checkAll.IsChecked == true); selection.Children.Add(checkAll);
        remove = Button("Убрать выбранного", "Send.RemoveRecipient", RemoveSelectedAsync); selection.Children.Add(remove);
        createList = Button("Создать список…", "Send.CreateList", CreateListAsync); selection.Children.Add(createList); DockPanel.SetDock(selection, Dock.Top); left.Children.Add(selection);
        recipients = new DataGrid { AutoGenerateColumns = false, CanUserAddRows = false, CanUserDeleteRows = false, SelectionMode = DataGridSelectionMode.Single, EnableRowVirtualization = true, ItemsSource = controller.Recipients };
        AutomationProperties.SetAutomationId(recipients, "Send.Recipients");
        var check = new FrameworkElementFactory(typeof(CheckBox)); check.SetBinding(CheckBox.IsCheckedProperty, new Binding(nameof(MessageRecipientRow.Common)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
        check.SetBinding(AutomationProperties.AutomationIdProperty, new Binding(nameof(MessageRecipientRow.Id)) { StringFormat = "Send.CommonRecipient.{0}" });
        check.SetValue(AutomationProperties.NameProperty, "Использовать общее сообщение для адресата");
        recipients.Columns.Add(new DataGridTemplateColumn { Header = "Общее", CellTemplate = new DataTemplate { VisualTree = check }, Width = 60 });
        recipients.Columns.Add(DialogCaptions.Static(new DataGridTextColumn { Header = "Адресат", Binding = new Binding(nameof(MessageRecipientRow.Name)), IsReadOnly = true, Width = new DataGridLength(1, DataGridLengthUnitType.Star) }, System.Windows.Controls.DataGridColumn.HeaderProperty));
        if (controller.CanUsePersonal)
        {
            var style = new Style(typeof(TextBox)); style.Setters.Add(new Setter(TextBox.MaxLengthProperty, 1000));
            style.Setters.Add(new Setter(TextBox.AcceptsReturnProperty, true)); style.Setters.Add(new Setter(TextBox.TextWrappingProperty, TextWrapping.Wrap));
            style.Setters.Add(new Setter(TextBox.MaxHeightProperty, 120d)); style.Setters.Add(new Setter(TextBox.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Auto));
            recipients.Columns.Add(DialogCaptions.Static(new DataGridTextColumn { Header = "Персональное сообщение", Binding = new Binding(nameof(MessageRecipientRow.PersonalText)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged }, EditingElementStyle = style, Width = new DataGridLength(1, DataGridLengthUnitType.Star) }, System.Windows.Controls.DataGridColumn.HeaderProperty));
        }
        var rows = new Style(typeof(DataGridRow)); rows.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty, new Binding(nameof(MessageRecipientRow.Id)) { StringFormat = "Send.Recipient.{0}" })); recipients.RowStyle = rows;
        recipients.SelectionChanged += (_, _) => Update(); left.Children.Add(recipients);
        var right = new Grid(); right.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star) }); right.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star) }); Grid.SetColumn(right, 1); body.Children.Add(right);
        var picker = new DockPanel(); picker.Children.Add(DockTop(DialogCaptions.Static(new TextBlock { Text = "Сотрудники" }, TextBlock.TextProperty)));
        search = new TextBox { MaxLength = 200, Margin = new Thickness(0, 5, 0, 5) }; AutomationProperties.SetAutomationId(search, "Send.Search"); picker.Children.Add(DockTop(search));
        AutomationProperties.SetName(search, "Поиск сотрудника");
        find = Button("Найти", "Send.Find", () => controller.SearchAsync(search.Text)); picker.Children.Add(DockTop(find));
        var ep = new WrapPanel(); searchPrevious = Button("Назад", "Send.EmployeePrevious", () => controller.SearchAsync(controller.SearchText, Math.Max(0, controller.SearchOffset - 100))); searchNext = Button("Далее", "Send.EmployeeNext", () => controller.SearchAsync(controller.SearchText, controller.SearchOffset + 100));
        add = Button("Добавить", "Send.AddEmployee", AddSelectedEmployeeAsync); ep.Children.Add(searchPrevious); ep.Children.Add(searchNext); ep.Children.Add(add); DockPanel.SetDock(ep, Dock.Bottom); picker.Children.Add(ep);
        employees = List("Send.Employees", nameof(MessageEmployee.Name), nameof(MessageEmployee.Id), "Send.Employee.{0}"); picker.Children.Add(employees); right.Children.Add(picker);
        var listPicker = new DockPanel { Margin = new Thickness(0, 10, 0, 0) }; Grid.SetRow(listPicker, 1); right.Children.Add(listPicker); listPicker.Children.Add(DockTop(DialogCaptions.Static(new TextBlock { Text = "Списки рассылки" }, TextBlock.TextProperty)));
        var lp = new WrapPanel(); listPrevious = Button("Назад", "Send.ListPrevious", () => controller.ListsAsync(Math.Max(0, controller.ListOffset - 100))); listNext = Button("Далее", "Send.ListNext", () => controller.ListsAsync(controller.ListOffset + 100));
        addList = Button("Добавить список", "Send.AddList", AddSelectedListAsync);
        lp.Children.Add(listPrevious); lp.Children.Add(listNext); lp.Children.Add(addList); DockPanel.SetDock(lp, Dock.Bottom); listPicker.Children.Add(lp);
        lists = List("Send.Lists", nameof(MailingListSummary.Name), nameof(MailingListSummary.Id), "Send.List.{0}"); listPicker.Children.Add(lists);
        layout.Children.Add(body); Content = layout; controller.PropertyChanged += Changed; Loaded += async (_, _) => await controller.LoadAsync();
        PreviewKeyDown += async (_, e) =>
        {
            if (e.Key == Key.Escape) { e.Handled = true; Close(); }
            else if (e.Key == Key.F7 || (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control)) { e.Handled = true; await SendAsync(e.Key == Key.F7 && Keyboard.Modifiers == ModifierKeys.Control); }
            else if (e.Key == Key.F4) { e.Handled = true; checkAll.IsChecked = checkAll.IsChecked != true; controller.CheckAll(checkAll.IsChecked == true); }
        };
        Update();
    }
    private Task RemoveSelectedAsync() { if (recipients.SelectedItem is MessageRecipientRow row) controller.Remove(row.Id); return Task.CompletedTask; }
    private Task AddSelectedEmployeeAsync() { if (employees.SelectedItem is MessageEmployee employee) controller.AddEmployee(employee.Id); return Task.CompletedTask; }
    private Task AddSelectedListAsync() => lists.SelectedItem is MailingListSummary list ? controller.AddListAsync(list.Id) : Task.CompletedTask;
    private Task SendAsync(bool remove) { recipients.CommitEdit(DataGridEditingUnit.Cell, true); recipients.CommitEdit(DataGridEditingUnit.Row, true); return controller.SendAsync(remove); }
    /// <summary>Creates a normal owned mailing-list editor from checked common recipients, without sending or changing the draft.</summary>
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
    /// <summary>Lets MainWindow await the entire composer/list-editor shutdown before disposing shared services and logs.</summary>
    internal Task CloseOwnedAsync()
    {
        if (closeTask is not null) return closeTask;
        // Publish before cancellation callbacks can reenter the owner or the post-save completion observer.
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); closeTask = completion.Task;
        _ = CloseObservedAsync(completion); return closeTask;
    }
    Task IOwnedLookupWindow.CloseOwnedAsync() => CloseOwnedAsync();
    /// <summary>Observes one drain and transfers its failure to every owner; no second shutdown is started on reentry.</summary>
    private async Task CloseObservedAsync(TaskCompletionSource completion)
    {
        try { await CloseCoreAsync(); completion.TrySetResult(); }
        catch (Exception error) { completion.TrySetException(error); }
    }
    private async Task CloseCoreAsync()
    {
        closing = true; IsEnabled = false;
        if (child is { } editor) await editor.CloseOwnedAsync(); await controller.DisposeAsync(); controller.PropertyChanged -= Changed;
        await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); });
    }
    protected override async void OnClosing(CancelEventArgs e)
    { base.OnClosing(e); if (allowClose) return; if (!closing) UserCloseRequested = true; e.Cancel = true; await CloseOwnedAsync(); }
}
