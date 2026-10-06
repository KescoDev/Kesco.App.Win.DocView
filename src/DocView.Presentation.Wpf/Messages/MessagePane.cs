using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Passive two-column InfoGrid replacement in one of MainWindow's three legacy message placements.</summary>
/// <remarks>Each message preserves its own underlined sender/time header and recipients/body row, including
/// the legacy separate headers caused by unchanged oldSender/oldSent in InfoGrid. Virtualization and paging bound creation.
/// The main window awaits actions and owns subscription cleanup; no data access, writes or timers live here.</remarks>
internal sealed class MessagePane : DockPanel, IDisposable
{
    private readonly MessageViewModel controller;
    private readonly Button previous, next;
    private readonly StackPanel toolbar;
    private readonly TextBlock status;
    private readonly TextBlock pageCounter;
    /// <summary>Builds page controls and virtualized cards; run is the owning window's awaited exception boundary.</summary>
    internal MessagePane(MessageViewModel controller, Func<Func<Task>, Task> run)
    {
        this.controller = controller; DataContext = controller; Margin = new Thickness(0);
        AutomationProperties.SetAutomationId(this, "Messages.Pane");
        toolbar = new StackPanel { Orientation = Orientation.Horizontal, Height = 18 };
        Button Button(string text, string id, int direction)
        {
            var button = new Button
            {
                Content = CommandIcons.Create(direction < 0 ? "Preview.Previous" : "Preview.Next"),
                ToolTip = text,
                Width = 21,
                Height = 18,
                Padding = new Thickness(2, 0, 2, 0),
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent
            };
            AutomationProperties.SetAutomationId(button, id);
            AutomationProperties.SetName(button, text);
            button.Click += async (_, _) => await run(() => controller.ChangePageAsync(direction)); return button;
        }
        previous = Button("Назад", "Messages.Previous", -1); next = Button("Далее", "Messages.Next", 1);
        toolbar.Children.Add(previous); toolbar.Children.Add(next); SetDock(toolbar, Dock.Top); Children.Add(toolbar);
        pageCounter = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(3, 0, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
        AutomationProperties.SetAutomationId(pageCounter, "Messages.PageCounter"); toolbar.Children.Add(pageCounter);
        status = new TextBlock { Margin = new Thickness(2), TextWrapping = TextWrapping.Wrap };
        status.SetBinding(TextBlock.TextProperty, new Binding(nameof(controller.Status)));
        AutomationProperties.SetAutomationId(status, "Messages.Status"); SetDock(status, Dock.Bottom); Children.Add(status);
        var list = new ListBox { BorderBrush = Brushes.LightGray, HorizontalContentAlignment = HorizontalAlignment.Stretch, AlternationCount = int.MaxValue };
        AutomationProperties.SetAutomationId(list, "Messages.List");
        list.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(controller.Items)));
        VirtualizingPanel.SetIsVirtualizing(list, true); VirtualizingPanel.SetVirtualizationMode(list, VirtualizationMode.Recycling);
        // Pixel scrolling makes the full body reachable even when a single wrapped message is taller than its viewport.
        VirtualizingPanel.SetScrollUnit(list, ScrollUnit.Pixel);
        ScrollViewer.SetCanContentScroll(list, true); ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        var style = new Style(typeof(ListBoxItem));
        style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(0)));
        style.Setters.Add(new Setter(MarginProperty, new Thickness(0, 4, 0, 0)));
        var first = new Trigger { Property = ItemsControl.AlternationIndexProperty, Value = 0 };
        first.Setters.Add(new Setter(MarginProperty, new Thickness(0))); style.Triggers.Add(first);
        style.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty, new Binding(nameof(DocumentMessage.Id)) { StringFormat = "Message.{0}" }));
        var unread = new DataTrigger { Binding = new Binding(nameof(DocumentMessage.IsRead)), Value = false };
        unread.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.Bold)); style.Triggers.Add(unread); list.ItemContainerStyle = style;
        // InfoStyle uses 80 px employees and a stretching date/message column.
        // Keep sender/date above recipients/body in those same two columns, without a new card toolbar.
        var card = new FrameworkElementFactory(typeof(StackPanel));
        void Pair(string leftProperty, string rightProperty, bool header)
        {
            var row = new FrameworkElementFactory(typeof(MessageColumns));
            var left = new FrameworkElementFactory(typeof(TextBox));
            var right = new FrameworkElementFactory(typeof(TextBox));
            right.SetValue(Grid.ColumnProperty, 1);
            foreach (var cell in new[] { left, right })
            {
                cell.SetValue(TextBox.IsReadOnlyProperty, true); cell.SetValue(TextBox.TextWrappingProperty, TextWrapping.Wrap);
                cell.SetValue(Control.BorderThicknessProperty, new Thickness(0)); cell.SetValue(Control.BackgroundProperty, Brushes.Transparent);
                cell.SetValue(Control.PaddingProperty, new Thickness(0)); if (header) cell.SetValue(TextBox.TextDecorationsProperty, TextDecorations.Underline);
            }
            left.SetBinding(TextBox.TextProperty, new Binding(leftProperty) { Mode = BindingMode.OneWay });
            right.SetBinding(TextBox.TextProperty, new Binding(rightProperty) { Mode = BindingMode.OneWay, StringFormat = header ? "{0:dd.MM.yyyy HH:mm}" : null });
            row.AppendChild(left); row.AppendChild(right); card.AppendChild(row);
        }
        Pair(nameof(DocumentMessage.Sender), nameof(DocumentMessage.SentAt), true);
        Pair(nameof(DocumentMessage.Recipients), nameof(DocumentMessage.Body), false);
        list.ItemTemplate = new DataTemplate { VisualTree = card }; Children.Add(list);
        controller.PropertyChanged += Changed; Update();
    }
    private void Changed(object? sender, PropertyChangedEventArgs e) => Update();
    private void Update()
    {
        Visibility = controller.IsVisible ? Visibility.Visible : Visibility.Collapsed;
        previous.IsEnabled = !controller.IsBusy && controller.Offset >= 100;
        next.IsEnabled = !controller.IsBusy && controller.HasMore;
        pageCounter.Text = controller.Items.Count == 0 ? "" : $"{controller.Offset + 1}–{controller.Offset + controller.Items.Count}";
        pageCounter.ToolTip = pageCounter.Text.Length > 0 ? "Сообщения " + pageCounter.Text : null;
        toolbar.Visibility = controller.Offset > 0 || controller.HasMore ? Visibility.Visible : Visibility.Collapsed;
        status.Visibility = controller.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }
    /// <summary>Detaches view subscription after the owner has drained the controller.</summary>
    public void Dispose() => controller.PropertyChanged -= Changed;

    /// <summary>Preserves the source 80-DIP employee column while reserving a readable body in a narrow message placement.</summary>
    /// <remarks>Only WPF column measurement is adapted: the left column is capped at80 and otherwise uses40% of
    /// the available row. Text, readonly controls, bindings, virtualization, selection and message ownership are unchanged.</remarks>
    private sealed class MessageColumns : Grid
    {
        public MessageColumns()
        {
            ColumnDefinitions.Add(new() { Width = new GridLength(2, GridUnitType.Star), MaxWidth = 80 });
            ColumnDefinitions.Add(new() { Width = new GridLength(3, GridUnitType.Star) });
        }
    }
}
