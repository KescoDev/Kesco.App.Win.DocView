using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DocView.Application;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Исходный черновик факсов; представление допускается только после подключения фактических потребителей фильтров факсов.</summary>
internal sealed class FaxSettingsWindow : Window
{
    internal async Task CloseOwnedAsync() { if (saving is not null) await saving; Close(); }
    private readonly FaxSettingsViewModel model;
    private readonly CheckBox incoming, outgoing;
    private readonly Button apply, cancel, defaults;
    private readonly TextBlock status;
    private Task? saving;
    internal FaxSettingsWindow(FaxSettingsViewModel model)
    {
        this.model = model; LegacyParityVisuals.Dialog(this); Title = "Отображение факсов";
        Width = 530; Height = 260; MinWidth = 450; MinHeight = 240; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        AutomationProperties.SetAutomationId(this, "Settings.Faxes.Window"); DesktopLanguagePresentation.Mark(this, TitleProperty);
        var root = new DockPanel { Margin = new(10) }; Content = root;
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
        Button Action(string caption, string id)
        {
            var button = new Button { Content = caption, MinWidth = 80, Margin = new(3) };
            AutomationProperties.SetAutomationId(button, "Settings.Faxes." + id); DesktopLanguagePresentation.Mark(button, ContentControl.ContentProperty);
            footer.Children.Add(button); return button;
        }
        defaults = Action("По умолчанию", "Defaults"); apply = Action("OK", "Apply"); apply.IsDefault = true;
        cancel = Action("Отмена", "Cancel"); cancel.IsCancel = true; cancel.Click += (_, _) => Close();
        status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new(0, 8, 0, 5) }; AutomationProperties.SetAutomationId(status, "Settings.Faxes.Status");
        DockPanel.SetDock(status, Dock.Bottom); root.Children.Add(status);
        var body = new StackPanel(); root.Children.Add(body);
        CheckBox Check(string caption, string id, bool value)
        {
            var check = new CheckBox { Content = caption, IsChecked = value, Margin = new(0, 8, 0, 8) };
            AutomationProperties.SetAutomationId(check, "Settings.Faxes." + id); DesktopLanguagePresentation.Mark(check, ContentControl.ContentProperty);
            body.Children.Add(check); return check;
        }
        incoming = Check("Входящие: только несохранённые факсы", "Incoming", model.Current?.IncomingUnsavedOnly ?? true);
        outgoing = Check("Исходящие: только несохранённые факсы", "Outgoing", model.Current?.OutgoingUnsavedOnly ?? false);
        defaults.Click += (_, _) => { incoming.IsChecked = true; outgoing.IsChecked = false; };
        apply.Click += async (_, _) => { saving = SaveAsync(); await saving; };
        model.PropertyChanged += Changed; Loaded += (_, _) => { Update(); incoming.Focus(); };
        Closing += (_, e) => { if (saving is { IsCompleted: false }) e.Cancel = true; };
        Closed += (_, _) => { model.PropertyChanged -= Changed; Owner?.Activate(); };
    }
    private void Changed(object? sender, PropertyChangedEventArgs args) => Update();
    private void Update()
    {
        bool ready = !model.IsBusy && !model.RequiresReload && model.Current is not null;
        incoming.IsEnabled = outgoing.IsEnabled = defaults.IsEnabled = apply.IsEnabled = ready; cancel.IsEnabled = !model.IsBusy;
        DesktopLanguagePresentation.SetStatic(status, TextBlock.TextProperty, model.Issue switch
        { "Preferences.ReadFailed" or "Preferences.MappingUnavailable" => "Настройки оператора недоступны. Закройте и откройте окно для повторного чтения.",
            "Preferences.SaveOutcomeUnconfirmed" => "Сохранение не подтверждено. Закройте и откройте окно для повторного чтения.", _ => "" });
    }
    private async Task SaveAsync()
    {
        if (incoming.IsChecked is not bool input || outgoing.IsChecked is not bool output) return;
        if (await model.SaveAsync(new(input, output))) { saving = null; Close(); }
    }
}
