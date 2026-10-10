using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DocView.Application;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Detached original operator choices; only explicit Apply writes changed fields.</summary>
internal sealed class WorkflowSettingsWindow : Window
{
    internal async Task CloseOwnedAsync() { if (saving is not null) await saving; Close(); }
    private readonly WorkflowSettingsViewModel model;
    private readonly CultureInfo culture;
    private readonly CheckBox refresh, personal, barcode, news;
    private readonly TextBox minutes, printer;
    private readonly TextBlock status;
    private readonly Button apply, defaults, cancel;
    private Task? saving;
    internal WorkflowSettingsWindow(WorkflowSettingsViewModel model)
    {
        this.model = model; culture = DesktopLanguagePresentation.Culture(Dispatcher);
        LegacyParityVisuals.Dialog(this); Title = "Дополнительно"; Width = 540; Height = 480; MinWidth = 450; MinHeight = 450;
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
        var body = new StackPanel(); root.Children.Add(body);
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
        printer = Field("Принтер", "Printer");
        Restore(model.Current ?? new());
        defaults.Click += (_, _) => { refresh.IsChecked = news.IsChecked = false; minutes.Text = 15.ToString(culture); personal.IsChecked = barcode.IsChecked = true; printer.Text = ""; Update(); };
        cancel.Click += (_, _) => Close(); apply.Click += async (_, _) => { saving = SaveAsync(); await saving; };
        refresh.Checked += (_, _) => Update(); refresh.Unchecked += (_, _) => Update(); minutes.TextChanged += (_, _) => Update();
        printer.TextChanged += (_, _) => Update();
        model.PropertyChanged += Changed; Loaded += (_, _) => Update();
        Closing += (_, e) => { if (saving is { IsCompleted: false }) e.Cancel = true; };
        Closed += (_, _) => model.PropertyChanged -= Changed;
    }
    private void Restore(WorkflowPreferences value)
    {
        refresh.IsChecked = value.FolderRefreshMinutes > 0;
        minutes.Text = (value.FolderRefreshMinutes is > 0 ? value.FolderRefreshMinutes.Value : 15).ToString(culture);
        personal.IsChecked = value.PersonalMailingListsFirst; barcode.IsChecked = value.BarcodeMultipleDocuments; printer.Text = value.PersonPrinter;
        news.IsChecked = value.ShowNews;
    }
    private void Changed(object? sender, PropertyChangedEventArgs args) => Update();
    private bool ValidMinutes(out byte value) => byte.TryParse(minutes.Text, NumberStyles.Integer, culture, out value) && value > 0;
    private void Update()
    {
        bool ready = model.Current is not null && !model.IsBusy && !model.RequiresReload;
        refresh.IsEnabled = personal.IsEnabled = barcode.IsEnabled = news.IsEnabled = printer.IsEnabled = defaults.IsEnabled = ready;
        minutes.IsEnabled = ready && refresh.IsChecked == true; cancel.IsEnabled = !model.IsBusy;
        apply.IsEnabled = ready && (refresh.IsChecked != true || ValidMinutes(out _)) && !printer.Text.Any(char.IsControl);
        DesktopLanguagePresentation.SetStatic(status, TextBlock.TextProperty, model.RequiresReload ? "Настройки оператора недоступны. Закройте и откройте окно для повторного чтения." : "");
    }
    private async Task SaveAsync()
    {
        if (model.Current is not { } current || refresh.IsChecked == true && !ValidMinutes(out _) || printer.Text.Any(char.IsControl)) return;
        byte? cadence = refresh.IsChecked == true ? byte.Parse(minutes.Text, culture) : current.FolderRefreshMinutes is > 0 ? (byte)0 : current.FolderRefreshMinutes;
        if (await model.SaveAsync(current with { FolderRefreshMinutes = cadence, PersonalMailingListsFirst = personal.IsChecked == true, BarcodeMultipleDocuments = barcode.IsChecked == true, ShowNews = news.IsChecked == true, PersonPrinter = printer.Text }))
        { saving = null; Close(); }
    }
}
