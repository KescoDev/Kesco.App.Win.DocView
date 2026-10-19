using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Пассивное управление списками рассылки с прежними столбцами имени и автора, группой команд изменения и общего доступа и собственными дочерними редакторами.</summary>
/// <remarks>MainWindow owns this modeless view and its controller. Participant details load on selection;
/// directory/list pages are bounded. Closing drains the child and controller before releasing windows.</remarks>
internal sealed class MailingListWindow : Window
{
    private readonly MailingListViewModel controller;
    private readonly DataGrid lists;
    private readonly TextBlock details, status;
    private readonly Button create, edit, share, delete, refresh, previous, next;
    private readonly CheckBox sort;
    private MailingListEditorWindow? editor;
    private bool closing, allowClose;
    internal MailingListWindow(MailingListViewModel controller)
    {
        LegacyParityVisuals.Dialog(this);
        this.controller = controller; Title = "Списки рассылки"; DesktopLanguagePresentation.Mark(this, Window.TitleProperty); Width = 900; Height = 590; MinWidth = 650; MinHeight = 440;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false; AutomationProperties.SetAutomationId(this, "Mailing.Window");
        var layout = new DockPanel { Margin = new Thickness(12) };
        var commands = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        create = MailingUi.Button("Создать…", "Mailing.Create", () => OpenAsync(MailingListEditMode.Create));
        edit = MailingUi.Button("Изменить…", "Mailing.Edit", () => OpenAsync(MailingListEditMode.Members));
        share = MailingUi.Button("Общий доступ…", "Mailing.Share", () => OpenAsync(MailingListEditMode.Sharing));
        delete = MailingUi.Button("Удалить…", "Mailing.Delete", () => OpenAsync(MailingListEditMode.Delete));
        refresh = MailingUi.Button("Обновить", "Mailing.Refresh", () => controller.RefreshAsync());
        foreach (var button in new[] { create, edit, share, delete, refresh }) commands.Children.Add(button);
        sort = DialogCaptions.Static(new CheckBox { Content = "По автору", Margin = new Thickness(8), VerticalAlignment = VerticalAlignment.Center }, ContentControl.ContentProperty);
        AutomationProperties.SetAutomationId(sort, "Mailing.SortAuthor"); sort.Click += async (_, _) => await controller.RefreshAsync(0, sort.IsChecked == true); commands.Children.Add(sort);
        DockPanel.SetDock(commands, Dock.Top); layout.Children.Add(commands);
        status = new TextBlock { Margin = new Thickness(0, 8, 0, 8), TextWrapping = TextWrapping.Wrap }; AutomationProperties.SetAutomationId(status, "Mailing.Status");
        DockPanel.SetDock(status, Dock.Bottom); layout.Children.Add(status);
        var pages = new StackPanel { Orientation = Orientation.Horizontal };
        previous = MailingUi.Button("Назад", "Mailing.Previous", () => controller.RefreshAsync(Math.Max(0, controller.Offset - 100)));
        next = MailingUi.Button("Далее", "Mailing.Next", () => controller.RefreshAsync(controller.Offset + 100));
        pages.Children.Add(previous); pages.Children.Add(next); pages.Children.Add(MailingUi.Button("Закрыть", "Mailing.Close", () => { Close(); return Task.CompletedTask; }));
        DockPanel.SetDock(pages, Dock.Bottom); layout.Children.Add(pages);
        details = new TextBlock { Margin = new Thickness(0, 8, 0, 8), TextWrapping = TextWrapping.Wrap, MaxHeight = 100 };
        AutomationProperties.SetAutomationId(details, "Mailing.Details"); DockPanel.SetDock(details, Dock.Bottom); layout.Children.Add(details);
        lists = new DataGrid { AutoGenerateColumns = false, IsReadOnly = true, CanUserAddRows = false, CanUserDeleteRows = false, SelectionMode = DataGridSelectionMode.Single, EnableRowVirtualization = true };
        AutomationProperties.SetAutomationId(lists, "Mailing.Lists");
        lists.Columns.Add(DialogCaptions.Static(new DataGridTextColumn { Header = "Список рассылки", Binding = new Binding(nameof(MailingListSummary.Name)), Width = new DataGridLength(1, DataGridLengthUnitType.Star) }, System.Windows.Controls.DataGridColumn.HeaderProperty));
        lists.Columns.Add(DialogCaptions.Static(new DataGridTextColumn { Header = "Автор", Binding = new Binding(nameof(MailingListSummary.Author)), Width = new DataGridLength(1, DataGridLengthUnitType.Star) }, System.Windows.Controls.DataGridColumn.HeaderProperty));
        lists.Columns.Add(DialogCaptions.Static(new DataGridCheckBoxColumn { Header = "Общий", Binding = new Binding(nameof(MailingListSummary.HasShares)), Width = 65 }, System.Windows.Controls.DataGridColumn.HeaderProperty));
        var rowStyle = new Style(typeof(DataGridRow)); rowStyle.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty, new Binding(nameof(MailingListSummary.Id)) { StringFormat = "Mailing.Row.{0}" })); lists.RowStyle = rowStyle;
        lists.SelectionChanged += async (_, _) => { if (!closing && !controller.IsBusy && lists.SelectedItem is MailingListSummary item) await controller.SelectAsync(item.Id); };
        layout.Children.Add(lists); Content = layout;
        controller.PropertyChanged += Changed; Loaded += async (_, _) => await controller.RefreshAsync(); Update();
    }
    /// <summary>Открывает ровно одного ребёнка после фиксации и перепроверки запрошенного списка контроллером без блокировки Dispatcher.</summary>
    private async Task OpenAsync(MailingListEditMode mode)
    {
        if (closing || editor is not null || controller.IsBusy) return;
        if (mode == MailingListEditMode.Create) controller.BeginCreate();
        else if (lists.SelectedItem is MailingListSummary item) await controller.BeginAsync(item.Id, mode);
        if (closing || controller.Mode == MailingListEditMode.None) return;
        editor = new MailingListEditorWindow(controller) { Owner = this };
        editor.Closed += async (_, _) => { editor = null; IsEnabled = !closing; if (!closing) await controller.RefreshAsync(); Update(); };
        editor.Show(); IsEnabled = false;
    }
    private void Changed(object? sender, PropertyChangedEventArgs e) => Update();
    private void Update()
    {
        if (!ReferenceEquals(lists.ItemsSource, controller.Lists))
        {
            // WPF может сохранить равную запись при замене ItemsSource, хотя модель очистила Details.
            // Также очищаем пассивный выбор, чтобы повторный выбор той же строки после закрытия редактора вызвал свежее чтение.
            lists.SelectedItem = null; lists.ItemsSource = controller.Lists;
        }
        bool available = !closing && !controller.IsBusy && editor is null;
        lists.IsEnabled = sort.IsEnabled = refresh.IsEnabled = available; create.IsEnabled = available && !controller.RequiresRefresh;
        edit.IsEnabled = share.IsEnabled = delete.IsEnabled = available && !controller.RequiresRefresh && controller.Details?.List.CanEdit == true;
        previous.IsEnabled = available && controller.Offset > 0; next.IsEnabled = available && controller.HasMore;
        status.Text = controller.IsBusy ? "Загрузка / сохранение…" : controller.Status;
        details.Text = controller.Details is { } selected ? "Участники: " + string.Join(", ", selected.Members.Select(x => x.Name)) : "";
    }
    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e); if (allowClose) return; e.Cancel = true; if (closing) return;
        closing = true; IsEnabled = false; if (editor is { } child) await child.CloseOwnedAsync();
        await controller.DisposeAsync(); controller.PropertyChanged -= Changed;
        await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); });
    }
}

/// <summary>Общая пассивная дочерняя компоновка редактирования участников, общего доступа и подтверждения удаления.</summary>
/// <remarks>The manager/controller own the draft. Name/member edits remain local until Save; close cancels and
/// observes the active operation. This window owns no provider or background task outside its close task.</remarks>
internal sealed class MailingListEditorWindow : Window
{
    private readonly MailingListViewModel controller;
    private readonly TextBlock status;
    private readonly Button save;
    private readonly TextBox? name, query;
    private readonly ListBox? members, found;
    private readonly Button? add, remove, search, previous, next;
    private readonly StackPanel? removal;
    private int[] pendingRemoval = [];
    private bool closing, allowClose;
    private Task? closeTask;
    internal MailingListEditorWindow(MailingListViewModel controller)
    {
        LegacyParityVisuals.Dialog(this);
        this.controller = controller; bool deleting = controller.Mode == MailingListEditMode.Delete, sharing = controller.Mode == MailingListEditMode.Sharing;
        Title = deleting ? "Удалить список рассылки" : sharing ? "Общий доступ к списку" : controller.Mode == MailingListEditMode.Create ? "Создать список рассылки" : "Изменить список рассылки";
        Width = deleting ? 530 : 850; Height = deleting ? 230 : 560; MinWidth = 500; MinHeight = deleting ? 230 : 430; WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
        AutomationProperties.SetAutomationId(this, "Mailing.Editor"); var layout = new DockPanel { Margin = new Thickness(16) };
        status = new TextBlock { Foreground = InterfaceBrushes.DarkRed, Margin = new Thickness(0, 8, 0, 8), TextWrapping = TextWrapping.Wrap }; AutomationProperties.SetAutomationId(status, "Mailing.EditorStatus");
        DockPanel.SetDock(status, Dock.Bottom); layout.Children.Add(status);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        save = MailingUi.Button(deleting ? "Да" : "Сохранить", "Mailing.Save", async () => { await controller.SaveAsync(deleting); if (controller.LastWriteSucceeded && !closing) await CloseOwnedAsync(); });
        var cancel = MailingUi.Button(deleting ? "Нет" : "Отмена", "Mailing.Cancel", CloseOwnedAsync); cancel.IsDefault = deleting;
        buttons.Children.Add(save); buttons.Children.Add(cancel); DockPanel.SetDock(buttons, Dock.Bottom); layout.Children.Add(buttons);
        if (deleting) layout.Children.Add(new TextBlock { Text = $"Удалить список «{controller.Name}»?\nУчастники и настройки общего доступа этого списка будут удалены.", TextWrapping = TextWrapping.Wrap });
        else
        {
            var heading = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            heading.Children.Add(new TextBlock { Text = sharing ? $"Список «{controller.Name}» — кому доступен" : "Название списка рассылки" });
            if (!sharing) { name = new TextBox { Text = controller.Name, MaxLength = 100, Margin = new Thickness(0, 5, 0, 0) }; AutomationProperties.SetAutomationId(name, "Mailing.Name"); name.TextChanged += (_, _) => controller.Name = name.Text; heading.Children.Add(name); }
            if (name is not null) DialogCaptions.Name(name, "Название списка рассылки");
            DockPanel.SetDock(heading, Dock.Top); layout.Children.Add(heading);
            removal = new StackPanel { Orientation = Orientation.Horizontal, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 8, 0, 8) };
            removal.Children.Add(DialogCaptions.Static(new TextBlock { Text = "Удалить выбранных сотрудников?", VerticalAlignment = VerticalAlignment.Center }, TextBlock.TextProperty));
            removal.Children.Add(MailingUi.Button("Да", "Mailing.RemoveConfirm", () => { controller.RemoveEmployees(pendingRemoval, true); removal.Visibility = Visibility.Collapsed; pendingRemoval = []; return Task.CompletedTask; }));
            removal.Children.Add(MailingUi.Button("Нет", "Mailing.RemoveDecline", () => { removal.Visibility = Visibility.Collapsed; pendingRemoval = []; return Task.CompletedTask; }));
            DockPanel.SetDock(removal, Dock.Bottom); layout.Children.Add(removal);
            var body = new Grid(); body.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) }); body.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
            var left = new DockPanel { Margin = new Thickness(0, 0, 8, 0) };
            var label = new TextBlock { Text = sharing ? "Общий доступ" : "Участники", Margin = new Thickness(0, 0, 0, 5) }; DockPanel.SetDock(label, Dock.Top); left.Children.Add(label);
            remove = MailingUi.Button("Удалить выбранных…", "Mailing.Remove", () => { pendingRemoval = members!.SelectedItems.Cast<MessageEmployee>().Select(x => x.Id).ToArray(); removal.Visibility = pendingRemoval.Length > 0 ? Visibility.Visible : Visibility.Collapsed; return Task.CompletedTask; }); DockPanel.SetDock(remove, Dock.Bottom); left.Children.Add(remove);
            members = MailingUi.Employees("Mailing.Members", "Mailing.Member.{0}"); members.SelectionMode = SelectionMode.Extended; members.ItemsSource = controller.Employees; members.SelectionChanged += (_, _) => Update(); left.Children.Add(members); body.Children.Add(left);
            var right = new DockPanel { Margin = new Thickness(8, 0, 0, 0) }; Grid.SetColumn(right, 1); body.Children.Add(right);
            var searchArea = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            search = MailingUi.Button("Найти", "Mailing.Search", () => controller.SearchAsync(query!.Text)); DockPanel.SetDock(search, Dock.Right); searchArea.Children.Add(search);
            query = new TextBox { MaxLength = 200, VerticalContentAlignment = VerticalAlignment.Center }; AutomationProperties.SetAutomationId(query, "Mailing.Query"); DialogCaptions.Name(query, "Имя или логин сотрудника");
            query.KeyDown += async (_, e) => { if (e.Key == System.Windows.Input.Key.Enter && !controller.IsBusy) { e.Handled = true; await controller.SearchAsync(query.Text); } }; searchArea.Children.Add(query); DockPanel.SetDock(searchArea, Dock.Top); right.Children.Add(searchArea);
            var paging = new WrapPanel(); previous = MailingUi.Button("Назад", "Mailing.SearchPrevious", () => controller.SearchAsync(controller.SearchText, Math.Max(0, controller.SearchOffset - 100)));
            next = MailingUi.Button("Далее", "Mailing.SearchNext", () => controller.SearchAsync(controller.SearchText, controller.SearchOffset + 100));
            add = MailingUi.Button("Добавить", "Mailing.Add", () => { if (found!.SelectedItem is MessageEmployee employee) controller.AddEmployee(employee); return Task.CompletedTask; });
            paging.Children.Add(previous); paging.Children.Add(next); paging.Children.Add(add); DockPanel.SetDock(paging, Dock.Bottom); right.Children.Add(paging);
            found = MailingUi.Employees("Mailing.Found", "Mailing.Found.{0}"); found.SelectionChanged += (_, _) => Update(); right.Children.Add(found); layout.Children.Add(body);
            Loaded += async (_, _) => await controller.SearchAsync("");
        }
        Content = layout; controller.PropertyChanged += Changed; Update();
    }
    private void Changed(object? sender, PropertyChangedEventArgs e) => Update();
    private void Update()
    {
        bool available = !closing && !controller.IsBusy; save.IsEnabled = available && !controller.RequiresRefresh && !controller.LastWriteSucceeded;
        status.Text = controller.IsBusy ? "Загрузка / сохранение…" : controller.Status;
        if (name is not null) name.IsEnabled = available;
        if (found is null) return;
        if (!ReferenceEquals(found.ItemsSource, controller.SearchResults)) found.ItemsSource = controller.SearchResults;
        found.IsEnabled = members!.IsEnabled = query!.IsEnabled = search!.IsEnabled = available;
        add!.IsEnabled = available && found.SelectedItem is not null; remove!.IsEnabled = available && members.SelectedItems.Count > 0;
        previous!.IsEnabled = available && controller.SearchOffset > 0; next!.IsEnabled = available && controller.SearchHasMore;
        if (removal is not null) removal.IsEnabled = available;
    }
    /// <summary>Завершение управления и закрытие ребёнка разделяют одну задачу завершения без синхронного ожидания диспетчера.</summary>
    internal Task CloseOwnedAsync() => closeTask ??= CloseCoreAsync();
    private async Task CloseCoreAsync()
    {
        closing = true; IsEnabled = false; await controller.CloseEditorAsync(); controller.PropertyChanged -= Changed;
        await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); });
    }
    protected override async void OnClosing(CancelEventArgs e)
    { base.OnClosing(e); if (allowClose) return; e.Cancel = true; await CloseOwnedAsync(); }
}

/// <summary>Программное построение только представления команд и списков, общее для управления и дочернего окна.</summary>
internal static class MailingUi
{
    internal static Button Button(string caption, string id, Func<Task> action)
    {
        var button = new Button { Content = caption, Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 6, 0) };
        AutomationProperties.SetAutomationId(button, id); button.Click += async (_, _) => await action(); return button;
    }
    internal static ListBox Employees(string id, string rowFormat)
    {
        var list = new ListBox { DisplayMemberPath = nameof(MessageEmployee.Name) }; AutomationProperties.SetAutomationId(list, id);
        var rows = new Style(typeof(ListBoxItem)); rows.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty, new Binding(nameof(MessageEmployee.Id)) { StringFormat = rowFormat })); list.ItemContainerStyle = rows;
        VirtualizingPanel.SetIsVirtualizing(list, true); VirtualizingPanel.SetVirtualizationMode(list, VirtualizationMode.Recycling); ScrollViewer.SetCanContentScroll(list, true); return list;
    }
}
