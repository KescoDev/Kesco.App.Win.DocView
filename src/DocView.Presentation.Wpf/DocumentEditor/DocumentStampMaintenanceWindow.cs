using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media.Imaging;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Собственный административный диалог обрезки; закрытие отменяет единственную команду записи и дожидается её.</summary>
internal sealed class DocumentStampMaintenanceWindow : Window, IOwnedLookupWindow
{
    private readonly DocumentStampMaintenanceViewModel model;
    private readonly TaskCompletionSource finished = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Task? close;
    private bool allowClose;
    internal DocumentStampMaintenanceWindow(DocumentStampMaintenanceViewModel model, byte[] bmp)
    {
        this.model = model; DataContext = model; Title = "Создать или изменить штамп";
        Width = 560; Height = 510; MinWidth = 440; MinHeight = 360; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        DesktopLanguagePresentation.Mark(this, TitleProperty);
        AutomationProperties.SetAutomationId(this, "Stamp.Maintenance.Window");
        var root = new DockPanel { Margin = new Thickness(12) }; Content = root;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        DockPanel.SetDock(buttons, Dock.Bottom); root.Children.Add(buttons);
        var accept = new Button { Content = "Сохранить", IsDefault = true, Command = model.Accept, MinWidth = 100, Margin = new Thickness(4) };
        AutomationProperties.SetAutomationId(accept, "Stamp.Maintenance.Accept"); buttons.Children.Add(accept);
        DesktopLanguagePresentation.Mark(accept, Button.ContentProperty);
        var cancel = new Button { Content = "Закрыть", IsCancel = true, MinWidth = 100, Margin = new Thickness(4) };
        AutomationProperties.SetAutomationId(cancel, "Stamp.Maintenance.Cancel"); cancel.Click += (_, _) => Close(); buttons.Children.Add(cancel);
        DesktopLanguagePresentation.Mark(cancel, Button.ContentProperty);
        var fields = new StackPanel(); DockPanel.SetDock(fields, Dock.Top); root.Children.Add(fields);
        var hint = new TextBlock { Text = "Заменить существующий штамп (без выбора — создать новый):", TextWrapping = TextWrapping.Wrap };
        DesktopLanguagePresentation.Mark(hint, TextBlock.TextProperty); fields.Children.Add(hint);
        var catalog = new ComboBox { ItemsSource = model.Catalog, DisplayMemberPath = "Name", Margin = new Thickness(0, 4, 0, 8) };
        catalog.SetBinding(ComboBox.SelectedItemProperty, new Binding("Selected") { Mode = BindingMode.TwoWay });
        AutomationProperties.SetAutomationId(catalog, "Stamp.Maintenance.Catalog"); fields.Children.Add(catalog);
        AddName(fields, "Название:", "Name"); AddName(fields, "English name:", "NameEn");
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8) };
        status.SetBinding(TextBlock.TextProperty, new Binding("Status")); AutomationProperties.SetAutomationId(status, "Stamp.Maintenance.Status"); fields.Children.Add(status);
        var source = new BitmapImage(); source.BeginInit(); source.CacheOption = BitmapCacheOption.OnLoad;
        using (var stream = new MemoryStream(bmp, writable: false)) { source.StreamSource = stream; source.EndInit(); } source.Freeze();
        root.Children.Add(new Image { Source = source, Stretch = System.Windows.Media.Stretch.Uniform });
        model.Accept.PropertyChanged += CommandChanged;
        Closed += (_, _) => { model.Accept.PropertyChanged -= CommandChanged; finished.TrySetResult(); };
    }
    private void CommandChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (!model.Accept.IsRunning && model.Result?.Outcome == DocView.Application.StampMaintenanceOutcome.Completed) Close();
    }
    private static void AddName(Panel parent, string label, string property)
    {
        var caption = new TextBlock { Text = label }; DesktopLanguagePresentation.Mark(caption, TextBlock.TextProperty); parent.Children.Add(caption);
        var field = new TextBox { MaxLength = 50, Margin = new Thickness(0, 4, 0, 8) };
        field.SetBinding(TextBox.TextProperty, new Binding(property) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
        AutomationProperties.SetAutomationId(field, "Stamp.Maintenance." + property); AutomationProperties.SetName(field, label); parent.Children.Add(field);
    }
    internal async Task ShowOwnedAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); Show();
        using var registration = token.Register(() => Dispatcher.BeginInvoke(new Action(Close)));
        await finished.Task;
    }
    public Task CloseOwnedAsync() => close ??= CloseCoreAsync();
    private async Task CloseCoreAsync()
    {
        IsEnabled = false; await model.DisposeAsync();
        await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); });
    }
    protected override void OnClosing(CancelEventArgs args)
    {
        base.OnClosing(args); if (allowClose) return; args.Cancel = true; _ = CloseOwnedAsync();
    }
}
