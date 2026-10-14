using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

internal sealed partial class MessageSendWindow
{
    private Popup employeePicker = null!, listPicker = null!;

    // SendMessageDialog.resx: 584x382 client area, fixed width and vertically resizable.
    // Borrow the existing commands/controllers: changing layout must not create another send path.
    private void ApplyLegacyComposition()
    {
        Title = "Отправка сообщения"; Width = MinWidth = MaxWidth = 600; Height = MinHeight = 416;
        var root = new DockPanel();
        var top = new Grid { Height = 56 };
        void Place(Grid panel, FrameworkElement element, double x, double y, double width, double height, bool right = false)
        {
            Detach(element); element.Width = width; element.Height = height; element.MinWidth = 0;
            element.Margin = new Thickness(x, y, right ? 4 : 0, 0);
            element.HorizontalAlignment = right ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            element.VerticalAlignment = VerticalAlignment.Top;
            if (element is Control control) control.Padding = new Thickness(2, 0, 2, 0);
            panel.Children.Add(element);
        }
        send.Content = "Отправить"; send.ToolTip = "Отправить (F7)";
        sendRemove.Content = "Отправить и удалить из работы";
        Place(top, send, 8, 6, 72, 23); Place(top, sendRemove, 88, 6, 184, 23);
        Place(top, Button("Отмена", "Send.Close", () => { Close(); return Task.CompletedTask; }), 0, 6, 65, 23, true);
        find.Content = "…"; find.ToolTip = "Выбрать сотрудника";
        Place(top, find, 8, 32, 25, 24); Place(top, search, 35, 32, 375, 24);
        var browse = Button("Из списка рассылки", "Send.BrowseLists", () => { listPicker.IsOpen = true; return controller.ListsAsync(controller.ListOffset); });
        Place(top, browse, 424, 33, 156, 23);
        root.Children.Add(DockTop(top));
        var message = new Grid { Height = 80 };
        Place(message, CommandIcons.Create("Send.CommonHeader")!, 8, 8, 24, 20);
        Place(message, DialogCaptions.Static(new TextBlock { Text = "Общее сообщение:" }, TextBlock.TextProperty), 32, 12, 300, 20);
        Place(message, common, 4, 32, 574, 48); root.Children.Add(DockTop(message));
        var footer = new DockPanel { MinHeight = 45 };
        Detach(createList); createList.Content = "Создать список рассылки"; createList.Width = 164; createList.Height = 23;
        createList.Margin = new Thickness(4, 11, 4, 11); DockPanel.SetDock(createList, Dock.Right); footer.Children.Add(createList);
        Detach(status); status.Margin = new Thickness(8, 4, 4, 4); footer.Children.Add(status);
        DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
        var headers = new Grid { Height = 28 };
        Place(headers, CommandIcons.Create("Send.RecipientsHeader")!, 8, 6, 24, 20);
        var personalIcon = CommandIcons.Create("Send.PersonalHeader")!;
        personalIcon.Visibility = controller.CanUsePersonal ? Visibility.Visible : Visibility.Collapsed;
        Place(headers, personalIcon, 260, 6, 24, 20);
        Place(headers, CommandIcons.Create("Send.SelectionHeader")!, 474, 6, 24, 20);
        Place(headers, DialogCaptions.Static(new TextBlock { Text = "Работают с документом" }, TextBlock.TextProperty), 32, 6, 230, 20);
        Place(headers, DialogCaptions.Static(new TextBlock { Text = "Личное сообщение", Visibility = controller.CanUsePersonal ? Visibility.Visible : Visibility.Collapsed }, TextBlock.TextProperty), 282, 6, 186, 20);
        checkAll.Content = "Выд. всех"; Place(headers, checkAll, 506, 6, 74, 20); root.Children.Add(DockTop(headers));
        Detach(recipients); recipients.HeadersVisibility = DataGridHeadersVisibility.None;
        recipients.GridLinesVisibility = DataGridGridLinesVisibility.None; recipients.BorderThickness = new Thickness(0);
        recipients.CanUserResizeColumns = recipients.CanUserReorderColumns = false;
        var commonColumn = recipients.Columns[0]; recipients.Columns.RemoveAt(0);
        recipients.Columns[0].Width = 250;
        commonColumn.Width = 78; recipients.Columns.Add(commonColumn);
        var delete = new FrameworkElementFactory(typeof(Button)); delete.SetValue(ContentControl.ContentProperty, "×");
        delete.SetValue(FrameworkElement.ToolTipProperty, "Удалить адресата");
        var style = new Style(typeof(Button)); var subscriber = new System.Windows.DataTrigger { Binding = new System.Windows.Data.Binding(nameof(MessageRecipientRow.Subscriber)), Value = true };
        subscriber.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Hidden)); style.Triggers.Add(subscriber);
        delete.SetValue(FrameworkElement.StyleProperty, style);
        delete.AddHandler(System.Windows.Controls.Button.ClickEvent, new RoutedEventHandler((sender, _) => {
            if (((FrameworkElement)sender).DataContext is MessageRecipientRow row && !row.Subscriber && controller.CanEdit) controller.Remove(row.Id);
        }));
        recipients.Columns.Insert(0, new DataGridTemplateColumn { Width = 28, CellTemplate = new DataTemplate { VisualTree = delete } });
        root.Children.Add(recipients);
        employeePicker = Picker(search, employees, searchPrevious, searchNext, add);
        listPicker = Picker(browse, lists, listPrevious, listNext, addList);
        find.Click += (_, _) => employeePicker.IsOpen = true;
        add.Click += (_, _) => employeePicker.IsOpen = false; addList.Click += (_, _) => listPicker.IsOpen = false;
        search.KeyDown += async (_, e) => { if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None) { e.Handled = true; employeePicker.IsOpen = true; await controller.SearchAsync(search.Text); } };
        employees.MouseDoubleClick += async (_, _) => { await AddSelectedEmployeeAsync(); employeePicker.IsOpen = false; };
        lists.MouseDoubleClick += async (_, _) => { await AddSelectedListAsync(); listPicker.IsOpen = false; };
        Content = root;
    }

    private static void Detach(FrameworkElement element)
    {
        if (element.Parent is Panel panel) panel.Children.Remove(element);
    }

    private static Popup Picker(FrameworkElement target, ListBox choices, params Button[] buttons)
    {
        var body = new DockPanel { Width = 390, Height = 220, Background = InterfaceBrushes.Window };
        var bar = new WrapPanel(); foreach (var button in buttons) { Detach(button); bar.Children.Add(button); }
        DockPanel.SetDock(bar, Dock.Bottom); body.Children.Add(bar); Detach(choices); body.Children.Add(choices);
        return new Popup { PlacementTarget = target, Placement = PlacementMode.Bottom, StaysOpen = false,
            Child = new Border { BorderBrush = InterfaceBrushes.ControlDark, BorderThickness = new Thickness(1), Child = body } };
    }
}
