using System.ComponentModel;
using System.Globalization;
using Condition = System.Windows.Condition;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Пассивная замена двухстолбцового InfoGrid в одном из трёх прежних положений сообщений MainWindow.</summary>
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
    /// <summary>Строит управление страницами и виртуализированные карточки; run — ожидаемая граница исключений окна-владельца.</summary>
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
        DocumentGridPresentation.InstallThemeResource();
        var list = new ListBox { BorderBrush = DocumentGridPresentation.BorderBrush, HorizontalContentAlignment = HorizontalAlignment.Stretch, AlternationCount = int.MaxValue };
        list.SetResourceReference(Control.BorderBrushProperty, DocumentGridPresentation.BorderResource);
        AutomationProperties.SetAutomationId(list, "Messages.List");
        list.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(controller.DisplayItems)));
        VirtualizingPanel.SetIsVirtualizing(list, true); VirtualizingPanel.SetVirtualizationMode(list, VirtualizationMode.Recycling);
        // Пиксельная прокрутка делает доступным всё содержимое, даже когда одно перенесённое сообщение выше области просмотра.
        VirtualizingPanel.SetScrollUnit(list, ScrollUnit.Pixel);
        ScrollViewer.SetCanContentScroll(list, true); ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        var style = new Style(typeof(ListBoxItem));
        style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(0)));
        style.Setters.Add(new Setter(MarginProperty, new Thickness(0, 4, 0, 0)));
        var first = new Trigger { Property = ItemsControl.AlternationIndexProperty, Value = 0 };
        first.Setters.Add(new Setter(MarginProperty, new Thickness(0))); style.Triggers.Add(first);
        style.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty, new Binding(nameof(DocumentMessage.Id)) { StringFormat = "Message.{0}" }));
        var unread = new DataTrigger { Binding = new Binding(nameof(DocumentMessage.IsRead)), Value = false };
        unread.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.Bold)); style.Triggers.Add(unread);
        style.Setters.Add(new Setter(Control.ForegroundProperty, new Binding(nameof(DocumentMessageDisplayRow.Tone)) { Converter = new MessageToneBrush() }));
        var selected = new MultiTrigger(); selected.Conditions.Add(new Condition(ListBoxItem.IsSelectedProperty, true));
        selected.Conditions.Add(new Condition(Selector.IsSelectionActiveProperty, true));
        selected.Setters.Add(new Setter(Control.ForegroundProperty, InterfaceBrushes.HighlightText)); style.Triggers.Add(selected);
        var inactive = new MultiTrigger(); inactive.Conditions.Add(new Condition(ListBoxItem.IsSelectedProperty, true));
        inactive.Conditions.Add(new Condition(Selector.IsSelectionActiveProperty, false));
        inactive.Setters.Add(new Setter(Control.ForegroundProperty, InterfaceBrushes.ControlText)); style.Triggers.Add(inactive);
        list.ItemContainerStyle = style;
        // InfoStyle использует 80 пикселей для сотрудников и растягиваемый столбец даты и сообщения.
        // Сохраняем отправителя и дату над получателями и текстом в тех же двух столбцах без новой панели команд карточки.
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
                cell.SetBinding(Control.ForegroundProperty, new Binding(nameof(Control.Foreground))
                { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(ListBoxItem), 1) });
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
    /// <summary>Снимает подписку представления после завершения контроллера владельцем.</summary>
    public void Dispose() => controller.PropertyChanged -= Changed;

    /// <summary>Исходные столбцы отправителя и тела по 80 DIP становятся вертикальными ячейками только для чтения в узких положениях с полным текстом и пиксельной прокруткой.</summary>
    private sealed class MessageColumns : Grid
    {
        private bool stacked;
        public MessageColumns()
        {
            ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star), MaxWidth = 80 });
            ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        }
        protected override Size MeasureOverride(Size constraint)
        {
            bool next = constraint.Width < 280;
            if (next != stacked)
            {
                stacked = next; RowDefinitions.Clear();
                RowDefinitions.Add(new() { Height = GridLength.Auto });
                if (stacked) RowDefinitions.Add(new() { Height = GridLength.Auto });
                ColumnDefinitions[0].Width = stacked ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
                for (int index = 0; index < Children.Count; index++)
                {
                    SetColumn(Children[index], stacked ? 1 : index); SetRow(Children[index], stacked ? index : 0);
                }
            }
            return base.MeasureOverride(constraint);
        }
    }
    /// <summary>Сопоставляет переносимые цветовые состояния только кистям WPF; выбранные и высококонтрастные строки сохраняют читаемые системные цвета.</summary>
    private sealed class MessageToneBrush : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => SystemParameters.HighContrast ? InterfaceBrushes.WindowText : value switch
        {
            MessageDisplayTone.Older => InterfaceBrushes.For(Brushes.Silver, "Secondary"),
            MessageDisplayTone.OtherUnread => InterfaceBrushes.For(Brushes.MediumBlue, "Accent"),
            MessageDisplayTone.OtherRead => InterfaceBrushes.CornflowerBlue,
            MessageDisplayTone.OwnRead => InterfaceBrushes.DimGray,
            _ => InterfaceBrushes.WindowText
        };
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }
}
