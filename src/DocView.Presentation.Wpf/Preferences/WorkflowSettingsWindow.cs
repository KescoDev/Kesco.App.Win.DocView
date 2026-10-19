using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DocView.Application;
using DocView.Presentation.Core;
using DocView.Infrastructure;

namespace DocView.Presentation.Wpf;

/// <summary>Отделённый исходный выбор оператора; только явный Apply записывает изменённые поля.</summary>
internal sealed class WorkflowSettingsWindow : Window
{
    internal async Task CloseOwnedAsync()
    {
        printerLifetime.Cancel();
        if (printerLoading is not null) await printerLoading;
        if (saving is not null) await saving;
        Close();
    }
    private readonly WorkflowSettingsViewModel? model;
    private readonly CultureInfo culture;
    private readonly CheckBox refresh, personal, barcode, news;
    private readonly TextBox minutes;
    private readonly ComboBox printer;
    private readonly ComboBox interfaceVariant;
    private bool savingPreferences;
    private string appearanceIssue = "";
    private readonly CancellationTokenSource printerLifetime = new();
    private Task? printerLoading;
    private string printerIssue = "";
    private sealed record PrinterChoice(string Name, string Caption);
    private string PrinterName => printer.SelectedValue as string ?? "";
    private readonly TextBlock status;
    private readonly Button apply, defaults, cancel;
    private Task? saving;
    internal WorkflowSettingsWindow(WorkflowSettingsViewModel? model, Func<CancellationToken, Task<IReadOnlyList<string>>>? listPrinters = null)
    {
        this.model = model; culture = DesktopLanguagePresentation.Culture(Dispatcher);
        LegacyParityVisuals.Dialog(this); Title = "Дополнительно"; Width = 540; Height = 540; MinWidth = 450; MinHeight = 450;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        AutomationProperties.SetAutomationId(this, "Settings.Workflow.Window"); DesktopLanguagePresentation.Mark(this, TitleProperty);
        var root = new DockPanel { Margin = new Thickness(12) }; Content = root;
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
        Button Action(string caption, string id)
        {
            var button = LegacyParityVisuals.ActionButton(new Button { Content = caption, MinWidth = 80, Margin = new Thickness(3) });
            AutomationProperties.SetAutomationId(button, "Settings.Workflow." + id); DesktopLanguagePresentation.Mark(button, ContentControl.ContentProperty);
            footer.Children.Add(button); return button;
        }
        defaults = Action("По умолчанию", "Defaults"); apply = Action("OK", "Apply"); apply.IsDefault = true;
        cancel = Action("Отмена", "Cancel"); cancel.IsCancel = true;
        status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 6) };
        AutomationProperties.SetAutomationId(status, "Settings.Workflow.Status"); DockPanel.SetDock(status, Dock.Bottom); root.Children.Add(status);
        var body = new StackPanel(); root.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        CheckBox Check(string caption, string id)
        {
            var check = new CheckBox { Content = caption, Margin = new Thickness(0, 8, 0, 8) };
            AutomationProperties.SetAutomationId(check, "Settings.Workflow." + id); DesktopLanguagePresentation.Mark(check, ContentControl.ContentProperty); body.Children.Add(check); return check;
        }
        TextBox Field(string caption, string id)
        {
            var field = new TextBox { MaxLength = 512, MinWidth = 200 };
            AutomationProperties.SetAutomationId(field, "Settings.Workflow." + id); AutomationProperties.SetName(field, caption); DesktopLanguagePresentation.Mark(field, AutomationProperties.NameProperty);
            var label = new Label { Content = caption, Target = field }; DesktopLanguagePresentation.Mark(label, ContentControl.ContentProperty);
            body.Children.Add(label); body.Children.Add(field); return field;
        }
        refresh = Check("Автоматически обновлять папки запросов", "RefreshEnabled");
        minutes = Field("Интервал обновления, минуты", "RefreshMinutes");
        personal = Check("Личные списки рассылки показывать первыми", "PersonalListsFirst");
        barcode = Check("Открывать поиск по штрихкоду", "BarcodeSearch");
        news = Check("Показывать изменения при запуске", "ShowNews");
        printer = new ComboBox { MinWidth = 200, IsEditable = false, DisplayMemberPath = nameof(PrinterChoice.Caption), SelectedValuePath = nameof(PrinterChoice.Name) };
        AutomationProperties.SetAutomationId(printer, "Settings.Workflow.Printer"); AutomationProperties.SetName(printer, "Принтер");
        DesktopLanguagePresentation.Mark(printer, AutomationProperties.NameProperty);
        var printerLabel = new Label { Content = "Принтер", Target = printer }; DesktopLanguagePresentation.Mark(printerLabel, ContentControl.ContentProperty);
        body.Children.Add(printerLabel); body.Children.Add(printer);
        interfaceVariant = new ComboBox { MinWidth = 200, IsEditable = false, ItemsSource = Enum.GetValues<InterfaceVariant>(), SelectedItem = ExperimentalVisualTheme.Configured };
        AutomationProperties.SetAutomationId(interfaceVariant, "Settings.Workflow.InterfaceVariant");
        AutomationProperties.SetName(interfaceVariant, "Вариант интерфейса"); DesktopLanguagePresentation.Mark(interfaceVariant, AutomationProperties.NameProperty);
        var appearanceLabel = new Label { Content = "Вариант интерфейса", Target = interfaceVariant };
        DesktopLanguagePresentation.Mark(appearanceLabel, ContentControl.ContentProperty); body.Children.Add(appearanceLabel); body.Children.Add(interfaceVariant);
        var appearanceHint = new TextBlock { Text = "Изменение варианта интерфейса вступит в силу после перезапуска приложения.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
        DesktopLanguagePresentation.Mark(appearanceHint, TextBlock.TextProperty); body.Children.Add(appearanceHint);
        SetPrinterChoices([], model?.Current?.PersonPrinter ?? "");
        Restore(model?.Current ?? new());
        defaults.Click += (_, _) => { refresh.IsChecked = news.IsChecked = false; minutes.Text = 15.ToString(culture); personal.IsChecked = barcode.IsChecked = true; printer.SelectedValue = ""; interfaceVariant.SelectedItem = InterfaceVariant.Legacy; Update(); };
        cancel.Click += (_, _) => Close(); apply.Click += async (_, _) => { saving = SaveAsync(); await saving; };
        refresh.Checked += (_, _) => Update(); refresh.Unchecked += (_, _) => Update(); minutes.TextChanged += (_, _) => Update();
        printer.SelectionChanged += (_, _) => Update();
        interfaceVariant.SelectionChanged += (_, _) => { appearanceIssue = ""; Update(); };
        if (model is not null) model.PropertyChanged += Changed;
        Loaded += (_, _) => { Update(); if (listPrinters is not null && printerLoading is null) printerLoading = LoadPrintersAsync(listPrinters); };
        Closing += (_, e) => { if (saving is { IsCompleted: false }) e.Cancel = true; };
        Closed += (_, _) => { if (model is not null) model.PropertyChanged -= Changed; printerLifetime.Cancel(); };
    }
    private void Restore(WorkflowPreferences value)
    {
        refresh.IsChecked = value.FolderRefreshMinutes > 0;
        minutes.Text = (value.FolderRefreshMinutes is > 0 ? value.FolderRefreshMinutes.Value : 15).ToString(culture);
        personal.IsChecked = value.PersonalMailingListsFirst; barcode.IsChecked = value.BarcodeMultipleDocuments; printer.SelectedValue = value.PersonPrinter;
        news.IsChecked = value.ShowNews;
    }
    private void Changed(object? sender, PropertyChangedEventArgs args) => Update();
    private bool ValidMinutes(out byte value) => byte.TryParse(minutes.Text, NumberStyles.Integer, culture, out value) && value > 0;
    private void Update()
    {
        bool busy = savingPreferences || model?.IsBusy == true;
        bool ready = model?.Current is not null && !busy && !model.RequiresReload;
        refresh.IsEnabled = personal.IsEnabled = barcode.IsEnabled = news.IsEnabled = printer.IsEnabled = ready;
        interfaceVariant.IsEnabled = defaults.IsEnabled = !busy;
        minutes.IsEnabled = ready && refresh.IsChecked == true; cancel.IsEnabled = !busy;
        bool appearanceChanged = interfaceVariant.SelectedItem is InterfaceVariant variant && variant != ExperimentalVisualTheme.Configured;
        apply.IsEnabled = !busy && (ready ? (refresh.IsChecked != true || ValidMinutes(out _)) && !PrinterName.Any(char.IsControl) : appearanceChanged);
        DesktopLanguagePresentation.SetStatic(status, TextBlock.TextProperty, appearanceIssue.Length > 0 ? appearanceIssue :
            model?.RequiresReload == true ? "Настройки оператора недоступны. Закройте и откройте окно для повторного чтения." : printerIssue);
    }
    private async Task SaveAsync()
    {
        if (savingPreferences || interfaceVariant.SelectedItem is not InterfaceVariant variant) return;
        savingPreferences = true; appearanceIssue = ""; Update();
        try
        {
            if (model is { Current: { } current, RequiresReload: false })
            {
                if (refresh.IsChecked == true && !ValidMinutes(out _) || PrinterName.Any(char.IsControl)) return;
                byte? cadence = refresh.IsChecked == true ? byte.Parse(minutes.Text, culture) : current.FolderRefreshMinutes is > 0 ? (byte)0 : current.FolderRefreshMinutes;
                if (!await model.SaveAsync(current with { FolderRefreshMinutes = cadence, PersonalMailingListsFirst = personal.IsChecked == true,
                    BarcodeMultipleDocuments = barcode.IsChecked == true, ShowNews = news.IsChecked == true, PersonPrinter = PrinterName })) return;
            }
            // The local preference is independent of the presence/availability of operator SQL settings.
            if (variant != ExperimentalVisualTheme.Configured) await ExperimentalVisualTheme.SaveAsync(variant);
            saving = null; Close();
        }
        catch (Exception error) when (error is System.IO.IOException or System.IO.InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException)
        { appearanceIssue = "Не удалось сохранить вариант интерфейса в appsettings.json. Проверьте доступ к файлу."; }
        finally { savingPreferences = false; Update(); }
    }
    private void SetPrinterChoices(IReadOnlyList<string> names, string selected)
    {
        var choices = new List<PrinterChoice> { new("", "По умолчанию") };
        choices.AddRange(names.Where(name => name.Length is > 0 and <= 512 && !name.Any(char.IsControl)).Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.CurrentCultureIgnoreCase).Take(128).Select(name => new PrinterChoice(name, name)));
        if (selected.Length > 0 && !choices.Any(choice => choice.Name == selected)) choices.Add(new(selected, selected));
        printer.ItemsSource = choices; printer.SelectedValue = selected;
    }
    private async Task LoadPrintersAsync(Func<CancellationToken, Task<IReadOnlyList<string>>> read)
    {
        try
        {
            var names = await read(printerLifetime.Token);
            if (!printerLifetime.IsCancellationRequested) SetPrinterChoices(names, PrinterName);
        }
        catch (OperationCanceledException) when (printerLifetime.IsCancellationRequested) { }
        catch (Exception) { if (!printerLifetime.IsCancellationRequested) printerIssue = "Не удалось получить список принтеров. Сохранённый выбор оставлен без изменений."; }
        if (!printerLifetime.IsCancellationRequested) Update();
    }
}
