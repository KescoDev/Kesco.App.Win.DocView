using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Passive, selectable message cards beneath the document tabs. ArchiveViewModel owns the controller and its async queue.</summary>
/// <remarks>Each card preserves sender/time, recipients and complete text. Virtualization plus server paging bounds visual creation.
/// The main window awaits actions and owns subscription cleanup; no data access, writes or timers live here.</remarks>
internal sealed class MessagePane : DockPanel, IDisposable
{
    private readonly MessageController controller;
    private readonly Button previous, next;
    /// <summary>Builds page controls and virtualized cards; run is the owning window's awaited exception boundary.</summary>
    internal MessagePane(MessageController controller, Func<Func<Task>, Task> run)
    {
        this.controller = controller; DataContext = controller; Margin = new Thickness(6); Height = 240;
        AutomationProperties.SetAutomationId(this, "Messages.Pane");
        var toolbar = new StackPanel { Orientation = Orientation.Horizontal };
        toolbar.Children.Add(new TextBlock { Text = "Сообщения", FontWeight = FontWeights.SemiBold, Margin = new Thickness(4, 6, 12, 4) });
        Button Button(string text, string id, int direction)
        {
            var button = new Button { Content = text, Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(3) };
            AutomationProperties.SetAutomationId(button, id);
            button.Click += async (_, _) => await run(() => controller.ChangePageAsync(direction)); return button;
        }
        previous = Button("Назад", "Messages.Previous", -1); next = Button("Далее", "Messages.Next", 1);
        toolbar.Children.Add(previous); toolbar.Children.Add(next); SetDock(toolbar, Dock.Top); Children.Add(toolbar);
        var status = new TextBlock { Margin = new Thickness(4), TextWrapping = TextWrapping.Wrap };
        status.SetBinding(TextBlock.TextProperty, new Binding(nameof(controller.Status)));
        AutomationProperties.SetAutomationId(status, "Messages.Status"); SetDock(status, Dock.Bottom); Children.Add(status);
        var list = new ListBox { BorderBrush = Brushes.LightGray, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetAutomationId(list, "Messages.List");
        list.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(controller.Items)));
        VirtualizingPanel.SetIsVirtualizing(list, true); VirtualizingPanel.SetVirtualizationMode(list, VirtualizationMode.Recycling);
        ScrollViewer.SetCanContentScroll(list, true); ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        var style = new Style(typeof(ListBoxItem));
        style.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty, new Binding(nameof(DocumentMessage.Id)) { StringFormat = "Message.{0}" }));
        var unread = new DataTrigger { Binding = new Binding(nameof(DocumentMessage.IsRead)), Value = false };
        unread.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.Bold)); style.Triggers.Add(unread); list.ItemContainerStyle = style;
        // C# templates keep logical card sections together; read-only TextBox permits selection/copy of the complete message.
        var card = new FrameworkElementFactory(typeof(StackPanel));
        var header = new FrameworkElementFactory(typeof(TextBlock));
        var binding = new MultiBinding { StringFormat = "{0} · {1:dd.MM.yyyy HH:mm}" };
        binding.Bindings.Add(new Binding(nameof(DocumentMessage.Sender))); binding.Bindings.Add(new Binding(nameof(DocumentMessage.SentAt)));
        header.SetBinding(TextBlock.TextProperty, binding); card.AppendChild(header);
        var recipients = new FrameworkElementFactory(typeof(TextBlock));
        recipients.SetBinding(TextBlock.TextProperty, new Binding(nameof(DocumentMessage.Recipients)) { StringFormat = "Кому: {0}" });
        recipients.SetValue(TextBlock.TextWrappingProperty, TextWrapping.Wrap); card.AppendChild(recipients);
        var body = new FrameworkElementFactory(typeof(TextBox)); body.SetValue(TextBox.IsReadOnlyProperty, true);
        body.SetValue(TextBox.TextWrappingProperty, TextWrapping.Wrap); body.SetValue(Control.BorderThicknessProperty, new Thickness(0));
        body.SetValue(Control.BackgroundProperty, Brushes.Transparent); body.SetValue(MarginProperty, new Thickness(0, 3, 0, 8));
        body.SetBinding(TextBox.TextProperty, new Binding(nameof(DocumentMessage.Body)) { Mode = BindingMode.OneWay }); card.AppendChild(body);
        list.ItemTemplate = new DataTemplate { VisualTree = card }; Children.Add(list);
        controller.PropertyChanged += Changed; Update();
    }
    private void Changed(object? sender, PropertyChangedEventArgs e) => Update();
    private void Update()
    {
        Visibility = controller.IsVisible ? Visibility.Visible : Visibility.Collapsed;
        previous.IsEnabled = !controller.IsBusy && controller.Offset >= 100;
        next.IsEnabled = !controller.IsBusy && controller.HasMore;
    }
    /// <summary>Detaches view subscription after the owner has drained the controller.</summary>
    public void Dispose() => controller.PropertyChanged -= Changed;
}
